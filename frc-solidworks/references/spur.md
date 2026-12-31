# 直齿减速级与绞盘接口

## 按轴距和总速比筛选

调用 `sw_frc_spur_select`。当前库取自 [VEXpro 半英寸六角齿轮图 Rev4 的存档，第 67 页](https://www.chiefdelphi.com/uploads/short-url/8TbLiQjKTjIkXZtbHZ5HKyDmVYJ.pdf#page=67)。包含 40 个历史料号，按同系列 20 DP 外啮合齿轮筛选。采购前另查供货、压力角、变位、背隙、强度、孔型公差与固定方式。不要把材料或静态轴距当作额定载荷依据。

例子使用两个相同减速级，要求总速比 4，输入为普通 1/2 英寸六角轴，小轮用钢。给定的公差和齿宽下限仅为示例筛选条件。

```json
{"stage_count":2,"target_ratio":4,"ratio_error_pct":0,"driver_material":"steel","center_mm":45.72,"center_tolerance_mm":0.01,"max_od_mm":64,"min_overlap_mm":9,"face_offset_mm":0,"shaft_profile":"hex","shaft_nominal_mm":12.7}
```

得到每级 24T 钢轮 217-5464 和 48T 铝轮 217-3218，各两件。轴距为 (24+48) × 25.4 / (2 × 20) mm。每级旋向反转，两级总成同向。筛选结果只返回前 12 组，按总速比误差、轴距误差和料号排序。拒绝统计只记每组第一个不满足的条件。未知轴型、圆角六角或缺少公称值必须单独核实。

## 输入为 Falcon 花键时

不能用六角公称对边值代替花键接口。指定 `shaft_profile` 为 `falcon_spline`，省略 `shaft_nominal_mm`，补充 `adapter_stack_mm` 和 `adapter_window_mm`。前者是需要由六角段承载的轴向堆叠，后者是扣除止动和装拆余量后可容纳的总长。只有首轴可按此方式筛查，其余轴假定为普通半英寸六角。

[AndyMark 转接件系列](https://andymark.com/products/falcon-500-spline-to-1-2-in-hex-shaft-adapter)提供两种长度。[长款图纸](https://documents.andymark.com/568298fd27a59c649ffbd00d04772a7467cc38cc6a64a9a66aeae2d5cc46dbce/am-4187%20Falcon%20500%20Spline%20to%20500%20Hex%20Adapter%20WEBPRINT.PDF)和[长款 STEP](https://documents.andymark.com/bc97ca4316fd999ef9b371b41cc01c2db82b85ff7bddcf6d74176b4456877180/am-4187%20Spline%20to%20500%20Hex.STEP)只用于 am-4187。用 `python check-spur-adapter.py 文件路径` 核对文件摘要、实体、长度和六个外平面，需 cadquery-ocp-novtk。长款 CAD 的名义长度 25.4 mm，对边 12.7 mm。短款 am-4187_short 只据产品页标称 12.7 mm 长度。两款都要复核有效花键、台阶、垫圈、螺钉和轴向固定。

## 检查现有多级排布

先读取实际配合和装配变换。确认轴线平行后，将所有轴心投到同一横截面 U、V。沿公共轴线以同一基准输入齿宽中面位置，不要用零件原点或包围盒中心代替。每一对齿轮按主动、从动顺序排列，再接下一对。输入轴中心应取独立电机轴、轴承或侧板轴孔。示例调用 `sw_frc_spur_audit`。

```json
{"input_u_mm":0,"input_v_mm":0,"coax_tolerance_mm":0.02,"center_tolerance_mm":0.02,"min_overlap_mm":8,"placements":[{"sku":"217-5464","u_mm":0,"v_mm":0,"axial_mm":0},{"sku":"217-3218","u_mm":45.72,"v_mm":0,"axial_mm":0},{"sku":"217-5464","u_mm":45.72,"v_mm":0,"axial_mm":15},{"sku":"217-3218","u_mm":91.44,"v_mm":0,"axial_mm":15}]}
```

- 轴距不小于两齿顶半径之和时没有径向啮合余量。反过来，两齿顶圆相交并不能证明齿面正确接触。
- 复合轴上，前级从动轮应与下一级主动轮同轴。检查两齿轮的轴向实体间距。默认按参考总宽估算，两轮都给出实测 `body_width_mm` 时改用实测值。仅适用于齿宽中面两侧对称的实体。偏置轮毂、垫片与台阶另查。接触不等于有预留间隙。
- 即使配合重建没有报错，也要查小轮是否只有轴向重合而缺少定心。若要验证改位，在隔离副本上比较原始、对中和调整相位三种姿态，每次重建读回轴心并记录零件对和重叠体积。六角孔只能在给定轴的安装方向上按 60° 换位，同一根轴的两只轮不能随意独立旋转。
- 实际齿形、齿相、轴孔抗转与连续转动未由该工具求解。至少覆盖一整齿距并检查后续复合轴的相位传播。只有传力路径已验证，才能将名义速比用于机构分析。
