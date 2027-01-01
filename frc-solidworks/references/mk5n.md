# MK5n 舵轮车架与接口复核

## 建模前

1. 从 [SDS MK5n 产品页](https://www.swervedrivespecialties.com/products/mk5n-swerve-module) 获取 Layout A/B 的 Parasolid 文件。分别保存为 `SDS/MK5n-A.x_t` 和 `SDS/MK5n-B.x_t`。库根目录默认在 Windows 文档目录下的 `Codex/FRC-Library`，可设置环境变量 `FRC_CAD_LIBRARY`。仅从厂商取得原件，代码库不附带模型。
2. 检查 [布局图 REV1](https://cdn.shopify.com/s/files/1/0065/4308/1590/files/MK5n_Layout_Drawing_REV1.pdf?v=1746412936) 和 [装配指南 v20260103](https://drive.google.com/file/d/1HrGhYYqV-DWU3-wY8nRKBT3rN_yXlrO0/view) 第 30、32、34 页。替换旧轮组时重新建立轴线、座面、避让和孔位。保留旧车架作对照。
3. 调用 `sw_frc_mk5n_plan`，例如 `{"length_mm":736.6,"width_mm":685.8}`。两项均为外框尺寸，范围 560 至 840 mm，仅为模板范围。核对返回的轴距、梁长、两份源文件的 SHA-256 和状态。两项均为 verified 后用同一会话的 token 调用 `sw_frc_build`。缺件或版本不符时先复核新图，勿用旧版孔位强制建模。

## 几何与验收

- 以外框角点为原点，沿 +X 再沿 +Y 绕行，依次 A、B、A、B。轴心到两侧边各 66.675 mm。两轴跨度为对应外尺寸减 133.35 mm。四根外梁的净长分别为对应外尺寸减 215.9 mm。
- 模板使用 25.4 × 50.8 mm 矩形管，假定壁厚 2.032 mm。每端两孔距端面 6.35 和 44.45 mm，横向居中，直径 4.9784 mm。内侧端角各切去 4.7625 × 4.7625 mm。加工前需按实物、公差、工艺重新确认。
- 生成的车架有 11 个组件实例，含两个 A、两个 B，每个模块为厂商简化的 10 实体零件。四个安装位置各有一组贴合及锁转同心配合。按固定的安装姿态检查，转向运动需要单独建立关节。
- 查看 `mk5n.json` 和 `mk5n-poses.json`。在有 cadquery-ocp-novtk 的 Python 环境运行 `python check-mk5n.py <生成目录> --write`，复核文件摘要、47 个实体、16 组上下壁通孔与底板和螺钉轴线、8 个内角。输出 `mk5n-holes.csv` 和 `mk5n-check.json`。孔表使用整车坐标，不能直接当作单根梁加工程序。
- 在导出的轮胎滚转姿态下，对每个轮胎及轮叉求 48 个水平支撑方向的极值，以最大值加数值余量再除以 cos(π/48)，得到整周偏航半径上界。用轴线至内倒角延长线的垂距减去上界。仅覆盖这两类实体与外梁，无制造公差、挠曲、走线、其他机构和动态载荷。该检查不评定赛季合规。

## 电机与传感器

[Kraken X60](https://store.ctr-electronics.com/products/kraken-x60) 驱动、[Kraken X44](https://store.ctr-electronics.com/products/kraken-x44) 转向及 [CANcoder](https://store.ctr-electronics.com/products/cancoder/) 是可供复核的组合。车架生成器不装入这些部件。试装前先确认电机轴伸、止口、端口螺钉及线束方向。指南第 30 页特别涉及 X60 靠轴的冷却口螺钉。在独立副本标明任何几何简化，保留原始件。转向传感器还需核对安装套件、磁铁方向与间隙，不能把简化盖板与传感器外壳叠放。

对电机接触分别核查紧固件螺纹、轴端、端口台肩与壳体相切区，保留全部干涉记录。静态无碰撞也不能代替装配顺序、工具空间、抗冲击、整车行程和当季规则检查。
