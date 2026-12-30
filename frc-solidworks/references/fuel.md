# FRC FUEL 分层装配与送球交接

适用范围为 2026 FRC 比赛泡沫球的固定式两级对轮概念样机。测得的装配状态与推测的机构行为分开记录。未覆盖可调罩、转台、整车碰撞或其他赛季的比赛要求。

## 从实物观察到装配拆分

[3847 队公开测试记录](https://www.chiefdelphi.com/t/spectrum-3847-build-blog-2026/509971?page=8)展示不同位置的测试。抽看[第一段](https://photos.smugmug.com/2026-FRC/Robot-Building-2026/Week-3-2026/i-tgHVXrw/0/MtMhdxN57L8SspVZqt2b4FkkMwggQZjDGZMWRbgKG/1280/IMG_5104-1280.mp4)约 4 秒能看到黄球和目标位置。[第二段](https://photos.smugmug.com/2026-FRC/Robot-Building-2026/Week-3-2026/i-xgJZMDk/0/MNQcvz9QbfH4mKK52nF69rtTv27CQnhSqk5tb9QF3/1280/IMG_5105-1280.mp4)约 7 至 12 秒能看到外侧传动、侧板和下方的送球动作。约 37 秒黄球出现在机构上方。抽样画面不足以反推出轮径、压缩量、齿数或稳定性。

[4328 队设计记录](https://www.chiefdelphi.com/t/frc-4328-furious-falcons-2026-build-thread-open-alliance/509929)可用于对照转台、上轮、可调罩及送球模块的空间接口。对照时分别标出入口球心、交接区、上轮接触区、出口和检修空间。当前样机独立选用固定对轮，轴线沿 Z，球心沿 +Y，原点在左上轴的前侧板外表面。

## 生成与核对

1. 先用 `sw_frc_fuel_plan`。示例输入 `{"inside_width_mm":184,"compression_mm":6}`。可选范围分别为 178 至 220 mm、4 至 10 mm。改动后重新规划并新建版本，原装配没有跨文件自动联动。默认参数做过实机验证，其他参数仍需重建验证。
2. [AndyMark 名义球径](https://andymark.com/products/official-rebuilt-fuel)为 5.91 in，即 D = 150.114 mm。以轮外径 101.6 和 98 mm、同排轴心距 P = D + 101.6 − 上级压缩量计算。上、下级轮隙分别为 P − 101.6 和 P − 98。导向净宽为侧板内宽减 16 mm。名义压缩量仅代表直径差。
3. 居中、未变形的球与某级中间轮接触时，球心在该级轴线高度上下的范围为 h = √((D + 轮径)² − P²) / 2。两级无轮面接触的长度为 max(0, 150 − h上 − h下)。默认从 Y = −132.787 至 −27.316 mm，约 105.47 mm。读取 `uncontacted_travel_mm` 并报告交接风险。不能从空载转动推断连续供球。下一步用实际入口输送机构检查全程控制，复核侧偏球、磨损球和相邻球的情况。
4. 在明确要求新建的任务中，将同一进程的最新一次性 token 于 5 分钟内交给 `sw_frc_build`。检查 F_Cage、F_Drive 各 1 个，F_FeedRotor、F_LaunchRotor 各 2 个，加上 8 个顶层轴承，合计 14 个顶层组件。递归统计为 106 个零件实例，17 种零件。螺钉头和杆分开计数。分发时保持全部 22 个原生文件同目录。
5. 用轴承内孔与子装配轴的圆柱面设置同心，用端面距离限定轴向。[GetCorresponding](https://help.solidworks.com/2024/English/api/sldworksapi/SolidWorks.Interop.sldworks~SolidWorks.Interop.sldworks.IComponent2~GetCorresponding.html)用于将零件面转换到装配上下文。每种转子定义有 9 个轮毂配合。顶层 8 个配合保留四组转动。机架、传动及部分转子零件为固定定位。重开后检查所有引用、轴心、子零件跟转、正负转角和零位干涉。接触面不计干涉。
6. 电机、带轮、皮带、轴承和紧固件含简化几何。左右转角由程序分别指定，皮带没有传动约束。更换实际件时复核输出轴接口、轴向定位、导轨安装孔、调张空间和装拆路径。STEP 只传几何。没有实测数据时不要判断转矩、形变、出球稳定性或合规性。
