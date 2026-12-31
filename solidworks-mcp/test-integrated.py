"""Audit the packaged native vehicle and exercise failure cases on throwaway copies."""
import sys,hashlib,json,runpy,shutil,tempfile,csv
from pathlib import Path

def verify(root):
    read=lambda path:json.loads((root/path).read_text(encoding='utf8'))
    digest=lambda path:hashlib.sha256((root/path).read_bytes()).hexdigest()
    check=runpy.run_path(str(Path(__file__).with_name('check-drawings.py')))['check']
    check(root)
    files=read('checksums.json')
    assert set(files)=={f.relative_to(root).as_posix() for f in root.rglob('*') if f.is_file() and f.name!='checksums.json'}
    assert all(digest(n)==h for n,h in files.items())
    assert len(list(root.glob('*.SLDASM')))==4 and len(list(root.glob('*.SLDPRT')))==31
    assert len(list(root.glob('*.SLDDRW')))==4 and len(list(root.rglob('*.dxf')))==3
    assert (root/'Transmission/Drive.html').is_file() and (root/'Vehicle.html').is_file()
    assert (root/'FRC_VehicleSweep.SLDASM').stat().st_size>10000
    samples=read('inspection.json')['samples']
    assert len(samples)==25 and [len(q['interferences']) for q in samples]==[0,1,0]+[0]*22
    assert len({(s['yaw_deg'],s['pitch_deg']) for s in samples[3:]})==21
    assert set(samples[1]['interferences'][0]['components'])=={next(k for k in samples[1]['interferences'][0]['components'] if 'P_Arm-' in k),'V_Mast-1'}
    service=read('Transmission/integrated.json')
    rev=service['revision']
    assert service['shaft_section']['flats']==service['shaft_section']['arcs']==6
    with tempfile.TemporaryDirectory() as t:
        tmp=Path(t)/'case'
        shutil.copytree(root,tmp)
        for test in ('shaft length','shaft restored','wrong table','extra flanges','wrong count','lost motion','duplicate pair','wrong reference','bad status','stale cut'):
            def patch(name,change):
                obj=read(name)
                change(obj)
                (tmp/name).write_text(json.dumps(obj),encoding='utf8')
            def patch_stage(index):
                def change(d):
                    a=d['sheets'][3]['stages'][index]['dimensions_mm']
                    a[-1]+=1
                return change
            relative='Transmission/integrated.json'
            if test=='shaft length':patch('drawings.json',patch_stage(1))
            if test=='shaft restored':patch('drawings.json',patch_stage(2))
            if test=='wrong reference':patch('drawings.json',lambda d:d['sheets'][3].update(key='D1@Pad'))
            if test=='lost motion':patch('chassis.json',lambda d:d['samples'][2]['members'][0].update(angle_rad=0))
            if test=='duplicate pair':patch(relative,lambda d:d['motion']['lower_bounds'].__setitem__(0,d['motion']['lower_bounds'][1]))
            if test=='bad status':patch(relative,lambda d:d.update(order_ready=True))
            if test in ('wrong table','extra flanges','wrong count','stale cut'):
                f='Shaft-cut.csv' if test=='stale cut' else 'Purchase.csv'
                file=tmp/'Transmission'/f
                with file.open(encoding='utf-8-sig',newline='') as data:rows=list(csv.reader(data))
                if test=='wrong table':rows[1][0]='STALE'
                if test=='extra flanges':rows.append(rows[1])
                if test=='wrong count':rows[1][3]='6'
                if test=='stale cut':rows[1][4]='480'
                with file.open('w',encoding='utf-8-sig',newline='') as data:csv.writer(data).writerows(rows)
                patch(relative,lambda d:d['files'].update({f:hashlib.sha256(file.read_bytes()).hexdigest()}))
            try:check(tmp)
            except ValueError as err:print('Rejected',test,err)
            else:raise AssertionError(test)
            for name in ('drawings.json','chassis.json',relative,'Transmission/Purchase.csv','Transmission/Shaft-cut.csv'):
                shutil.copyfile(root/name,tmp/name)
        check(tmp)
    print('PASS',rev,len(files),'linked outputs and 10 rejection cases')

if __name__=='__main__':verify(Path(sys.argv[1]))
