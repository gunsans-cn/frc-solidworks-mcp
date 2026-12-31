"""Assemble one new local review folder after a native sw_frc_drawing_plan build."""
import argparse,hashlib,json,runpy,shutil,zipfile,re
from pathlib import Path

def run(name,entry,*args):
    return runpy.run_path(str(Path(__file__).with_name(name+'.py')))[entry](*args)

def sha(file):return hashlib.sha256(file.read_bytes()).hexdigest()

def readme(folder,rev):
    read=lambda n:json.loads((folder/n).read_text(encoding='utf8'))
    webs=read('PanelReview/webs.json')['minimum']
    evidence=read('sweep-check.json')
    report=read('guard.json')
    spec=read('inspection.json')['spec']
    r=spec['guard']['inner_radius_mm']
    mid=evidence['control'][1]['hits'][0]['overlap_mm3']
    text=f"""# FRC 双滚筒与转台整车 · {rev}

## 打开模型

完整解压到空目录，保留文件的相对位置。关闭其他同名零件，打开 FRC_VehicleSweep.SLDASM。核对引用都在本目录后再另存副本修改。28 种零件和 4 个装配文件构成 53 个零件实例。打开[离线整车预览](Vehicle.html)查看转台、立柱与双滚筒。

## 原生 A3 评审图

| 零件 | SOLIDWORKS 工程图 | PDF | 数量 |
| --- | --- | --- | --- |
| 槽面侧板 | [G_Panel](G_Panel-{rev}.SLDDRW) | [侧板图](G_Panel-{rev}.pdf) | 2 |
| 转台安装板 | [V_Pad](V_Pad-{rev}.SLDDRW) | [安装板图](V_Pad-{rev}.pdf) | 1 |
| 曲面导向罩 | [G_Hood](G_Hood-{rev}.SLDDRW) | [导向罩图](G_Hood-{rev}.pdf) | 1 |

打开原生图时保持同名 SLDPRT 可用。检查[原生图记录](drawings.json)中的指纹和模型版本。三张图共 8 个视图，22 个长度类标注和 1 个角度标注。每张图重开后分别临时改值并恢复。标题栏、材料、槽宽、槽深、罩厚等文字不自动跟随模型，改版后须复核并重新生成图纸及清单。

## 加工与采购复查

- [侧板间距图](PanelReview/Webs.html)可切换 36 对轮廓并查看最近点。每块板独立检查。贯穿轮廓之间最近 {webs['through']['mm']:.3f} mm，涉及盲槽的轮廓间距最小 {webs['groove']['mm']:.3f} mm。坐标以槽面毛坯左下角为原点。不同轮廓的间距无法覆盖同一轮廓内的局部细颈。
- [侧板剖面与孔表](GuideReview/G_Panel-{rev}.pdf)和[分层 DXF](GuideReview/G_Panel-{rev}.dxf)。POCKET_2MM 对应 2 mm 盲槽，剩余 4.35 mm，禁止将该层一起贯穿切割。相同材料下三处开窗使单板减重 {report['reduction_percent']:.2f}%。基准已包含孔和槽。
- [安装板 DXF](Review/V_Pad-{rev}.dxf)和[独立复测](sweep-check.json)。罩板内半径 {r:g} mm，厚 3.175 mm，角度 86°。展开、中性层和回弹尚未实测。
- [实例清单](Review/BOM.csv)和[采购候选](GuideReview/Purchase-review.csv)。四个简化轴承安装位以实际 REV-21-1916 STEP 在静止位复核，一包四件。原生几何仍为安装包络，未附厂商模型。其他零件不能据此直接下单。

## 运动边界

[运动记录](inspection.json)保留了立柱与摆臂在 45° / 7.5° 的碰撞。STEP 复算相交体积 {mid:.2f} mm³。立柱 Y 从 58 mm 改为 {spec['mast_y_mm']:g} mm 后，21 个不同的离散姿态未检出实体重叠。俯仰组件相对底盘的竖向间隙下界 {evidence['pitch_to_chassis_vertical_bound_mm']:.3f} mm，相对立柱的径向间隙下界 {evidence['pitch_to_mast_radial_bound_mm']:.3f} mm。滚筒与双轴转台分开复测，未证明所有组件在任意联动下连续无碰撞。

本包只供工程评审。需另行核对材料、公差、装拆空间、线束、紧固件、结构载荷、实物性能和当季规则。
"""
    if spec.get('transmission'):
        d=read('Transmission/integrated.json')
        shaft=d['shafts'][0]
        static=d['static']
        motion=d['motion']['closest']
        length=shaft['length_mm']
        margin=shaft['margin_mm']
        travel=d['service']['travel_y_mm']
        text=text.replace('28 种零件和 4 个装配文件构成 53 个零件实例','31 种零件和 4 个装配文件构成 60 个零件实例')
        text=text.replace('滚筒与双轴转台分开复测，未证明所有组件在任意联动下连续无碰撞。','SOLIDWORKS 分开复测滚筒与转台姿态。另用 STEP 做名义刚体行程分析，假设底盘系固定、轮轴同心、带体外形固定。不涵盖实际带齿、线缆、工具、公差和弹性变形。')
        text=text.replace('三张图共 8 个视图，22 个长度类标注','四张图共 10 个视图，25 个长度类标注')
        text=text.replace('\n\n打开原生图',f'\n| 滚筒轴 | [D_Shaft](D_Shaft-{rev}.SLDDRW) | [轴图](D_Shaft-{rev}.pdf) | 2 |\n\n打开原生图')
        text=text.replace('## 运动边界',f'''## 传动与采购

打开 [传动拆装预览](Transmission/Drive.html) 观察带轮轴向抽出。原生整车中的 V_Chassis 是刚性子装配。打开 V_Chassis.SLDASM 后可拖动轴检查同步转动。37 个底盘实例有 37 个配合。只驱动一根轴，五个测试姿态下十个运动件同相。带体固定，齿形、张紧、驱动电机和轴端锁紧件尚未建模。

- [整车采购候选](Transmission/Purchase.csv)合并三个厂商料号。四片挡边已经包含在两只带轮中。GuideReview 内的轴承表是同一批轴承的验证依据，不重复计购。
- [轴端轮廓 DXF](Transmission/D_Shaft-{rev}.dxf)用六条直线和六段原圆弧表示端面，原点在轴心。仅表示截面，未包含加工路径、端部锁紧或公差。
- [轴下料复核](Transmission/Shaft-cut.csv)给出两根成品长 {length:.3f} mm 的轴。按间隔 0.5 mm 和锁紧预留 3 mm 算，余量为 {margin:.4f} mm。轴与孔名义对边均为 12.7 mm，尚未确定配合公差。
- [整车检查](Transmission/integrated.json)在零位检查全部 {static['total_pairs']} 对刚体，包围盒排除 {static['excluded_by_bounds']} 对，其余计算实体交叠。其中 117 对传动与回转、俯仰件在指定行程内的竖向间距下界，最小下界约 {motion['vertical_lower_mm']:.3f} mm。
- [全行程逐对记录](Transmission/Motion-pairs.csv)按刚体相对位置、回转对称、包络和机械限位分别计算。回转 ±60°，俯仰 −15° 至 +30°。允许名义接触，空白间距表示未量化。[六组限位局部预览](Transmission/Stops.html)可查看各限位前、接触和越界的区别。各向外多转 1° 后均检出交叠。
- 假设外侧固定件已移除，带与轮组沿 +Y 移动 {travel:.4f} mm，整个抽出包络距最近障碍物 0.5 mm。人为内移 1 mm 后出现两处轴承重叠。没有验证工具空间或线束。

## 运动边界''')
    if any(not (folder/link).is_file() for link in re.findall(r'\]\(([^)]+)\)',text)):
        raise ValueError('Dangling file link')
    (folder/'说明.md').write_text(text,encoding='utf8')

def bundle(source,bearing,folder,exe=None):
    if folder.exists():raise FileExistsError(folder)
    run('check-drawings','check',source)
    native=json.loads((source/'drawings.json').read_text(encoding='utf8'))
    powered='D_Shaft.SLDPRT' in native['inputs']
    if powered and not (exe and exe.is_file()):raise ValueError('Pass --exe for integrated selection')
    folder.mkdir()
    names=list(native['inputs'])+list(native['files'])+['guard.json','inspection.json','geometry.json','build.log','drawings.json']
    if powered:names.append('chassis.json')
    for n in names:
        if Path(n).name!=n or (source/n).resolve().parent!=source.resolve():raise ValueError('Unexpected path')
        shutil.copyfile(source/n,folder/n)
    run('check-drawings','check',folder)
    audit=run('check-vehicle','check',folder)
    (folder/'sweep-check.json').write_text(json.dumps(audit,indent=2),encoding='utf8')
    run('check-guard','check',folder,bearing,folder/'GuideReview')
    run('vehicle-sheet','make',folder,folder/'Review')
    run('check-vehicle-sheet','check',folder,folder/'Review')
    run('check-panel-webs','check',folder,folder/'PanelReview')
    if powered:run('check-integrated','check',folder,exe,folder/'Transmission')
    (folder/'Vehicle.html').write_text(run('vehicle-view','generate',folder),encoding='utf8')
    run('check-drawings','check',folder)
    readme(folder,native['revision'])
    index={f.relative_to(folder).as_posix():sha(f) for f in sorted(folder.rglob('*')) if f.is_file()}
    (folder/'checksums.json').write_text(json.dumps(index,indent=2),encoding='utf8')
    return index

def archive(folder,path):
    index=json.loads((folder/'checksums.json').read_text(encoding='utf8'))
    if any(Path(n).is_absolute() or '..' in Path(n).parts or sha(folder/n)!=h for n,h in index.items()):
        raise ValueError('Changed after review')
    with zipfile.ZipFile(path,'x',compression=zipfile.ZIP_DEFLATED) as z:
        for name in list(index)+['checksums.json']:z.write(folder/name,folder.name+'/'+name)
    with zipfile.ZipFile(path) as z:
        if z.testzip() is not None or any(hashlib.sha256(z.read(folder.name+'/'+n)).hexdigest()!=h for n,h in index.items()):
            raise ValueError('ZIP verification failed')
    print('Reviewed archive',path,len(index)+1,'files')

if __name__=='__main__':
    ap=argparse.ArgumentParser()
    for key in ('build','bearing','folder'):ap.add_argument(key,type=Path)
    ap.add_argument('--zip',type=Path)
    ap.add_argument('--exe',type=Path)
    a=ap.parse_args()
    if a.zip and a.zip.exists():raise FileExistsError(a.zip)
    bundle(a.build,a.bearing,a.folder,a.exe)
    if a.zip:archive(a.folder,a.zip)
