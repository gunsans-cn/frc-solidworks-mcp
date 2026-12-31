"""Audit an exported default drive review, including isolated native components."""
import csv,hashlib,json,math,sys
from pathlib import Path

def check(root):
    def need(ok,msg):
        if not ok:raise ValueError(msg)
    def read(path):
        return json.loads((root/path).read_text(encoding='utf-8-sig'))
    def verify(path,digest):
        need(hashlib.sha256((root/path).read_bytes()).hexdigest()==digest,'Changed '+path)
    joined=read('Integrated/integration.json')
    verify('Integrated/Vehicle-drive-review.STEP',joined['integrated_sha256'])
    verify('Integrated/Drive.html',joined['view_sha256'])
    verify('FRC_RollerDrive.STEP',joined['module_sha256'])
    verify('Review/drive.json',joined['review_sha256'])
    verify('transmission.json',joined['transmission_sha256'])
    files=joined['native_sha256']
    need(set(files)=={f.name for f in root.iterdir() if f.suffix.upper() in ('.SLDASM','.SLDPRT')} and len(files)==10,'Native components')
    for name,h in files.items():verify(name,h)
    d=read('Review/drive.json')
    for name in ('Drive-review.STEP','Service-envelope.STEP'):verify('Review/'+name,d['files'][name])
    need(d['revision']==joined['revision']==joined['vehicle_sha256'][:12].upper() and
         d['step_sha256']==joined['vehicle_sha256'] and d['order_ready'] is False,'Source')
    with (root/'Review/Candidates.csv').open(encoding='utf-8-sig',newline='') as f:
        rows=list(csv.reader(f))[1:]
    need(len(rows)==2 and {tuple(r[:4]) for r in rows}=={(d['revision'],'AndyMark','am-4625','2'),
        (d['revision'],'SWYFT','350-5M-9','1')},'Candidate list')
    native=read('transmission.json')
    need(native['step_sha256']==joined['module_sha256'] and native['parts']==20 and native['mates']==29,'Station')
    need(len(native['samples'])==5,'Motion samples')
    for p,a in zip(native['samples'],[.35,1.1,.25,-.65,0]):
        need(len(p['members'])==10 and p['angle_rad']==a and not p['clashes'] and
             all(abs(i['angle_rad']-a)<1e-5 for i in p['members']),'Station motion')
    need(len(d['checked_obstacles'])==51 and math.isclose(d['closest']['gap_mm'],.5)
         and math.isclose(d['travel_y_mm'],18.5625) and math.isclose(d['candidate_margin_mm'],.8625)
         and math.isclose(d['axial_margin_mm'],-9.1375),'Axial budget')
    hits=d['negative_control_hits']
    need(len(hits)==2 and all('G_REV1916' in r['component'] and r['common_mm3']>.00001 for r in hits),'Control')
    near=joined['exact_pairs_mm3']
    need(joined['valid_solids']==60 and joined['total_pairs_changed']==495==joined['excluded_by_bounds']+len(near)
         and joined['exact_boolean_pairs']==len(near) and not joined['hits'] and
         all(abs(v)<=.0001 for a,b,v in near),'Static interference')
    m=joined['motion']
    need(len(m['drive_top_mm'])==9 and len(m['moving_floor_mm'])==13 and m['pitch_deg']==[-15,30],'Motion axes')
    pairs={(a,b):z-t for a,t in m['drive_top_mm'].items() for b,z in m['moving_floor_mm'].items()}
    need(m['closest']['vertical_lower_mm']==min(pairs.values())>0 and len(m['lower_bounds'])==117,'Motion bound')
    for r in m['lower_bounds']:
        need(pairs.pop((r['drive'],r['moving']))==r['vertical_lower_mm'],'Pair disagreement')
    need(not pairs,'Missing pair')
    print('Verified',d['revision'],'native station, 495 static pairs, 117 vertical bounds, 51 obstacles and two control hits')

if __name__=='__main__':check(Path(sys.argv[1]))
