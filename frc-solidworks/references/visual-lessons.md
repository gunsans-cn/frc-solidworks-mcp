# FRCDesign 短片画面核对与 CAD 复算

来源为 [FRCDesign 公开课程固定版本](https://github.com/frcdesign/FRCDesign.org/tree/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956)。按文件目录核对 7 个文件的字节数，下载后由本机 FFmpeg 在下述时间点稀疏解码，仅分析画面。未分析音频。课程使用 Onshape，以下 SOLIDWORKS 步骤是迁移建议。此前 Orbit 和其他 YouTube 长片的证据等级保持不变。

## 从节圆到能买到的带

- [belt-cad-1](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage1/img/1b/belt/belt-cad-1.webm) 的 3、19、37、54 秒先后可见单圆、大小两圆、上侧连线和完整构造线。圆心距标为 5。末帧有上下两条外侧线和两条圆周，不能把两个整圆周都计入皮带长度。
- [belt-cad-2](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage1/img/1b/belt/belt-cad-2.webm) 的 3、16、27.8 秒可见 Belt & Chain Gen 工具、参考位置和带内侧齿。末段可辨 HTD 5 mm，宽度 0.3543 in，特征名显示 79T 和约 390.62 mm。画面上方节线长度约 390.617 mm。按 5 mm 节距算约 78.123 齿，未形成整数齿闭合。禁止凭特征名反推长度或直接下单。
- [belt-cad-4](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage1/img/1b/belt/belt-cad-4.webm) 的 2 秒在编辑轴距，12.8 秒读到 5.1859，直径为 1.1279 与 2.2557，旁边有表达式符号。按英寸解释与 5 mm 节距、18/36 齿两个节圆吻合。表达式原文没有从这一帧确认。

在 SOLIDWORKS 中先建可驱动的两个轴心和构造节圆。上下各画一条与两圆相切的外公切线。粗查节线后以可用带长反算轴距，检查实体挡边、带宽、轴位置公差和装拆调节量。保留一种驱动选择，轴距和总带长不能同时硬锁。

用 [belt.py](../scripts/belt.py) 代入 18/36 齿、节距 5、初始轴距 127 mm，所得节线长 390.61727 mm，与第一段带生成画面一致。78、79、80 齿候选对应轴距 126.6894、129.2052、131.7204 mm，后者与 5.1859 in 的差约 0.002 mm。这里只能证明数值接近，无法证明作者购买或实际装了哪一条皮带。这个案例含不同齿数，不能交给仅适用于等径轮的 sw_frc_compare。

## 从界面操作迁移到设计验证

| 片段和抽查秒数 | 画面所见 | SOLIDWORKS 迁移建议 |
|---|---|---|
| [1a-fasten](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage1/img/1a/1a-fasten.mp4) 1、7、12 | 三角角码与绿色多孔管架，分离后侧视出现 Fastened 配合面板，最后角码贴回管架 | 先验证面朝向、孔距与孔列偏移，再用安装面重合、孔轴同心和最后的防转约束。拖动并查另一排孔，禁止只看一面贴合 |
| [driven-dims](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage1/img/1c/direction-swap/driven-dims.webm) 2、12、24 | 水平带和倾斜带共用一组布局，末段可见水平、斜向、竖向标注和选中的竖向尺寸 | 把轴心定位量与检查量分开。选择一种足够约束位置的驱动尺寸组，剩余用参考尺寸。是否从动要查属性，不凭颜色判定 |
| [minimizePrimitives](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/best-practices/img/minimizePrimitives.webm) 0.5、5.9 | 左右两个复杂程度不同的配电模块，后段仅剩简化件可见 | 创建轻量配置保留孔系、端子方向和插拔包络。隐藏的小细节仍需计入检修空间。未从片段测得性能提升 |
| [bounceout](https://github.com/frcdesign/FRCDesign.org/blob/2e9fc087cfbfeba086c6b0fdfc36e2ebed89b956/src/content/docs/learning-course/stage2/img/2a/bounceout.webm) 0.4、1.8、3.2、4.8、5.7 | 画面有红蓝球、练习目标和车体。红球在目标附近及地面均可见 | 对目标入口、篮沿与回弹区分别标注。多球同时出现，稀疏采样不足以判定同一颗球首次接触位置、反弹速度或失败原因 |
