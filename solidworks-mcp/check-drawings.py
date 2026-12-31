"""Verify native drawing output and BOM linkage against the supplied vehicle. No SOLIDWORKS session."""
from pathlib import Path
import csv,hashlib,json,sys
from collections import Counter

def need(condition,message):
    if not condition:raise ValueError(message)

def check(root):
    def read(name):return json.loads((root/name).read_text(encoding='utf8'))
    def digest(name):return hashlib.sha256((root/name).read_bytes()).hexdigest()
    manifest=read('drawings.json')
    model=read('inspection.json')
    step=digest('FRC_VehicleSweep.STEP')
    rev=step[:12].upper()
    drive=model['spec'].get('transmission')
    names=['G_Panel','V_Pad','G_Hood']
    length=0
    if drive:
        names.append('D_Shaft')
        length=drive['shaft_length_mm']
        need(490<=length<=500 and abs(length-480-drive['extension_mm'])<1e-7,'Shaft length')
        frame=read('chassis.json')
        need(frame['parameters']==drive and frame['parts']==frame['mates']==37 and len(frame['samples'])==5,'Chassis mismatch')
        for row,angle in zip(frame['samples'],(.35,1.1,.25,-.65,0)):
            members=row['members']
            need(row['clashes']==0 and angle==row['angle_rad'] and len(members)==10 and
                 len(set(i['name'] for i in members))==10 and all(abs(i['angle_rad']-angle)<1e-5 for i in members),'Drive solve')
    total,types=(60,31) if drive else (53,28)
    need(manifest['step_sha256']==step and manifest['revision']==rev and not manifest['fabrication_ready'],'Revision')
    need(model['spec']['native_sheets']==names and model['part_count']==total and model['types']==types,'Wrong vehicle')
    need((root/'build.log').read_text().strip().endswith('Verified'),'Incomplete vehicle')
    inputs={p.name for p in root.iterdir() if p.suffix.upper() in ('.SLDPRT','.SLDASM','.STEP')}
    outputs={n+'-'+rev+ext for n in names for ext in ('.SLDDRW','.pdf')}
    need(len(inputs)==types+5 and set(manifest['inputs'])==inputs and set(manifest['files'])==outputs,'Inventory')
    for files in ('inputs','files'):
        for key,h in manifest[files].items():
            need(digest(key)==h,'Changed '+key)
    for n in names:
        native=(root/(n+'-'+rev+'.SLDDRW')).read_bytes()
        pdf=(root/(n+'-'+rev+'.pdf')).read_bytes()
        need(len(native)>8192 and not native.startswith(b'%PDF-') and pdf.startswith(b'%PDF-') and b'%%EOF' in pdf[-1024:],'File type '+n)
    r=model['spec']['guard']['inner_radius_mm']
    need([item['name'] for item in manifest['sheets']]==names,'Sheet inventory')
    for item in manifest['sheets']:
        name=item['name']
        if name=='D_Shaft':need(item['key']=='D1@Shaft','Shaft driving dimension')
        need([stage['state'] for stage in item['stages']]==['reopened','changed','restored'],'Missing edit test')
        for stage in item['stages']:
            edit=stage['state']=='changed'
            dr=(-1 if r>=113 else 1) if edit else 0
            expected={'G_Panel':[183,132,6.35,115,100,30,117,28.575,5.5,r-.25+dr],
                      'V_Pad':[160,160,6.35+(.5 if edit else 0),120,120,20,20,6.6,10],
                      'D_Shaft':[12.7,6.85,length+(.5 if edit else 0)],
                      'G_Hood':[r+dr,r+dr+3.175,453.5]}[name]
            values=stage['dimensions_mm']
            need(len(values)==len(expected) and all(abs(a-b)<1e-5 for a,b in zip(sorted(values),sorted(expected))),'Dimension mismatch '+name)
            angles=stage['angles_deg']
            need((len(angles)==1 and abs(angles[0]-86)<1e-6) if name=='G_Hood' else not angles,'Opening angle')
            views=stage['views']
            scales=sorted([5,.5] if name=='D_Shaft' else [1,.5] if name=='G_Hood' else [1,1,.32])
            need(len(views)==len(scales) and all(abs(a-b)<1e-6 for a,b in zip(sorted(v['scale'] for v in views),scales)),'View scales '+name)
            for v in views:
                x,y,u,w=v['extent_m']
                need(0<x<u<.42 and 0<y<w<.297 and v['orientation'],'View bounds')
    for folder,f in [('Review','revision.json'),('GuideReview','guard-check.json')]:
        if not (root/folder).exists():continue
        audit=read(folder+'/'+f)
        need(audit['revision']==rev,'Stale output '+f)
        for k,h in audit['files'].items():
            need(Path(k).name==k and digest(folder+'/'+k)==h,'Stale '+k)
        if folder=='Review':
            need(audit['step_sha256']==step,'Review STEP changed')
            with (root/folder/'BOM.csv').open(encoding='utf-8-sig',newline='') as data:
                rows=list(csv.reader(data))[1:]
            count=Counter(i['key'] for i in read('geometry.json')['poses'])
            need(len(rows)==len(count)==types and sum(count.values())==total,'BOM totals')
            need({n:count[n] for n in names}==dict({'G_Panel':2,'G_Hood':1,'V_Pad':1},**({'D_Shaft':2} if drive else {})),'Sheet quantity')
            for row in rows:
                need(row[0]==rev and manifest['inputs'].get(row[1])==row[-1] and
                     count.pop(Path(row[1]).stem,0)==int(row[2])>0,'Incorrect BOM row '+row[1])
        else:
            need(all(audit['source_hashes'][k]==v for k,v in manifest['inputs'].items()),'Supplier check from a different build')
            with (root/folder/'Purchase-review.csv').open(encoding='utf-8-sig',newline='') as data:
                head,row=list(csv.reader(data))
            seats=sorted(i['instance'] for i in read('geometry.json')['poses'] if i['key']=='G_REV1916')
            need(row[:6]==[rev,'REV','REV-21-1916-PK4','4','4','1'] and row[6].split(' | ')==seats and
                 row[8]==audit['sku']['sha256'] and not audit['order_ready'],'Unexpected purchasing data')
    if (root/'PanelReview').exists():
        webs=read('PanelReview/webs.json')
        need(webs['revision']==rev and webs['step_sha256']==step and
             webs['dxf_sha256']==digest('GuideReview/G_Panel-'+rev+'.dxf') and
             webs['checked_panels']==2 and len(webs['pairs'])==36,'Stale panel review')
    if (root/'Transmission').exists():
        info=read('Transmission/integrated.json')
        need(drive and info['revision']==rev and info['step_sha256']==step and
             info['order_ready'] is False and info['fabrication_ready'] is False,'Integrated status')
        need(set(info['inputs'])=={'geometry.json','inspection.json','guard.json','drawings.json','chassis.json',
             'Review/BOM.csv','GuideReview/guard-check.json','sweep-check.json'},'Integrated inputs')
        need(set(info['files'])=={'Drive.html','Service-envelope.STEP','Purchase.csv','Motion-pairs.csv','Stops.html','Shaft-cut.csv','D_Shaft-'+rev+'.dxf'},'Integrated outputs')
        for prefix,lst in [('',info['inputs']),('Transmission/',info['files'])]:
            for file,h in lst.items():need(digest(prefix+file)==h,'Changed '+file)
        poses=read('geometry.json')['poses']
        labels={p['instance']:p['key'] for p in poses}
        need(len(labels)==len(poses)==60,'Duplicate component')
        def instances(k):return sorted(n for n,v in labels.items() if k==v)
        def table(name):
            with (root/'Transmission'/name).open(encoding='utf-8-sig',newline='') as f:return list(csv.reader(f))[1:]
        continuous=info['continuous']
        coverage=table('Motion-pairs.csv')
        need(continuous['pairs']==len(coverage)==1770 and continuous['yaw_deg']==[-60,60] and
             continuous['pitch_deg']==[-15,30] and len({frozenset(row[1:3]) for row in coverage})==1770 and
             all(r[0]==rev and r[1]!=r[2] and r[1] in labels and r[2] in labels and (not r[6] or float(r[6])>=0)
                 for r in coverage) and Counter(r[5] for r in coverage)==continuous['methods'],'Motion table coverage')
        controls=continuous['stop_controls']
        need(len(controls)==6 and sorted(q['probe_deg'] for q in controls)==[-61,-16,-16,31,31,61] and
             {frozenset((q['moving'],q['pin'])) for q in controls}=={frozenset(r[1:3]) for r in coverage if '机械限位' in r[5]} and
             all(abs(q['limit_deg']-q['probe_deg'])==1 and q['limit_mm3']<.0001<q['probe_mm3'] for q in controls),'Stop controls')
        buy=table('Purchase.csv')
        needed={'G_REV1916':['REV','REV-21-1916-PK4','4','4','1'],'D_Pulley':['AndyMark','am-4625','2','待确认','待确认'],
                'D_Belt':['SWYFT','350-5M-9','1','待确认','待确认']}
        need(len(buy)==3,'Extra purchase group')
        for k,fields in needed.items():
            need(any(row[:6]==[rev]+fields and row[6].split(' | ')==instances(k) and row[7].startswith('https://')
                     and len(instances(k))==int(fields[2]) for row in buy),'Procurement mismatch '+k)
        cuts=table('Shaft-cut.csv')
        need(len(cuts)==1 and cuts[0][:4]==[rev,'D_Shaft.SLDPRT',' | '.join(instances('D_Shaft')),'2'] and
             abs(float(cuts[0][4])-length)<1e-5 and cuts[0][5:7]==['13.7','12.7'],'Cut list')
        static=info['static']
        hits=static['exact_pairs_mm3']
        need(static['total_pairs']==1770==len(hits)+static['excluded_by_bounds'] and
             len({frozenset((n,k)) for n,k,v in hits})==len(hits)>0 and
             all(n in labels and k in labels and n!=k and abs(v)<.0001 for n,k,v in hits),'Static coverage')
        m=info['motion']
        group={n for n,k in labels.items() if k.startswith('D_')}
        moving={n for n in labels if 'P_Yaw-' in n or 'P_Pitch-' in n}
        need(len(group)==9 and len(moving)==13 and set(m['drive_top_mm'])==group and
             set(m['moving_floor_mm'])==moving and m['pitch_deg']==[-15,30],'Motion groups')
        expected={(n,k):m['moving_floor_mm'][k]-m['drive_top_mm'][n] for n in group for k in moving}
        need(m['closest']['vertical_lower_mm']==min(expected.values())>0 and len(m['lower_bounds'])==117,'Gap bound')
        for p in m['lower_bounds']:
            need(expected.pop((p['drive'],p['moving']),None)==p['vertical_lower_mm'],'Pair coverage')
        service=info['service']
        need(abs(service['travel_y_mm']-drive['extension_mm']-8.5625)<1e-5 and abs(service['closest']['gap_mm']-.5)<1e-5 and
             len(service['checked_obstacles'])==51 and {q['component'] for q in service['checked_obstacles']}==set(labels)-group and
             len(service['negative_control_hits'])==2 and all(labels[q['component']]=='G_REV1916' and q['common_mm3']>1e-5
             for q in service['negative_control_hits']),'Removal path')
    print('Verified',rev,len(names),'drawings',10 if drive else 8,'views',25 if drive else 22,'lengths and one opening angle in each of three states.')
if __name__=='__main__':check(Path(sys.argv[1]))
