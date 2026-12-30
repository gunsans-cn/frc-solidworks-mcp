# 轴承选型与采购复核

用 `sw_frc_bearing_select` 对照现有接口。工具离线读取 8 个料号。数据依据 [REV 产品页与五个 STEP](https://www.revrobotics.com/rev-21-1916-pk4/)、[REV 轴承适配说明](https://docs.revrobotics.com/ion-build/motion/bearings-bearing-blocks) 和 [WCP 零件表](https://docs.wcproducts.com/welcome/gearboxes/wcp-ss-flipped-gearbox-single-speed-2-stages/general-info/individual-components)。REV 宽度和最大外径取自 CAD，WCP 宽度按表中英寸换算。模型数字精度不表示制造公差。

```json
{"shaft_profile":"hex","shaft_nominal_mm":12.7,"seat_od_mm":28.575,"axial_space_mm":8,"outer_space_mm":32,"quantity":9}
```

- 轴型用 round 圆轴、hex 普通六角、rounded_hex 圆角六角、dead_axle_needle 固定轴滚针或 number10_clearance 美制 10 号螺钉间隙。轴径或六角对边用 mm。半英寸圆角六角填 12.7，轴承圆孔的 13.75 不等同对边。[10 号螺钉](https://www.fastenal.com/content/product_specifications/MS.PPH.BZ.00.pdf)公称直径按 0.190 in 换算为 4.826 mm。
- seat_od_mm 填轴承公称座位外径。axial_space_mm 填可用总宽度，不能把板厚当作总宽度。outer_space_mm 填法兰所在区域可容纳的最大直径。缺少后两项就省略。根据实际布局检查法兰朝向、轴肩、隔套、挡圈、扳手和拆装路径。
- matches 为公称几何匹配。示例中 REV-21-1915-PK4 需 3 包，余 3 个。review 为待查，rejected 包含不符合的尺寸或轴型。未核实的包装量留空。所有结果仍需复核公差、载荷、转速、润滑、库存和供应商版本，不能自动下单。

| 料号 | 座位外径 mm | 总宽 mm | 最大外径 mm |
|---|---:|---:|---:|
| [REV-21-1915-PK4](https://revrobotics.com/content/cad/REV-21-1915.STEP) | 28.575 | 7.95 | 31.115 |
| [REV-21-1916-PK4](https://revrobotics.com/content/cad/REV-21-1916.STEP) | 28.575 | 7.9375 | 31.115 |
| [REV-21-3197-PK4](https://revrobotics.com/content/cad/REV-21-3197.STEP) | 25.4 | 7.14248 | 26.9875 |
| [REV-21-3199-PK4](https://revrobotics.com/content/cad/REV-21-3199.STEP) | 22.225 | 7.14248 | 24.6 |
| [REV-21-2386](https://revrobotics.com/content/cad/REV-21-2386.STEP) | 25.4 | 12.7 | 25.4 |
| WCP-0781 | 28.575 | 7.9502 | 待查 |
| WCP-0785 | 28.575 | 7.9502 | 待查 |
| WCP-0779 | 22.225 | 7.112 | 待查 |

## FUEL 样件的复核

8 个 F_Bearing 占位件对应 12.7 mm 圆轴，座位 28.575 mm，建模宽度 6.35 mm。若严格限制在原占位宽度，WCP-0781 超出 1.6002 mm。实际轴向空间须测量两侧邻件，未知时该型号应待查。REV-21-1915 的 12.7 mm 是六角对边，不能直接替换圆轴承。保留原模型直到确认安装空间与法兰尺寸。
