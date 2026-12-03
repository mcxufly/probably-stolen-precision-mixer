## 精密配比机 v0.2.7

相对上一公开版 v0.2.2：

- 自动配比不再限于 0.1%。装 2–3 个化学模组时目标可调到 0.01%，装 4 个时可调到 0.001%。这是输入分辨率；实际结果以用量预览为准。
- 新增「成分补足」：直接填写接收瓶内某成分的最终 mL 数，由机器计算需要加入的混合原料。原料各成分一起转移；无法精确补足时不耗料。与自动配比一样，需要持有完整化学检测仪。
- 定量加液现在正确应用小于 1 mL 的输入。三个模式改由下拉框选择，各操作按钮标明用途。修复反复切换模式或在两个瓶槽反复装卸大桶导致窗口持续变大的问题。

升级前建议备份存档；旧目标比例和瓶槽顺序保留。工坊订阅者更新后重启游戏。手动安装请展开 **PrecisionMixer-0.2.7.zip**，将其中的 `PrecisionMixer` 文件夹放入游戏 `Mods` 目录。

## Precision Mixer v0.2.7

Since v0.2.2: finer percentage targets (0.01% with two or three chemical modules, 0.001% with four), exact component-volume top-up, and a fix for applying sub-mL manual doses. Choose the mode directly from the compact dropdown. Repeated mode changes and inserting or removing a large bottle no longer cause cumulative window growth.

Built for Probably Stolen 0.46D (Rev13). Real-game fluid allocation and native mod scanner checks passed. In a live test save, ten 4×4 barrel insertion/removal cycles in each slot produced zero cumulative drift in fixed-dose mode. These checks do not imply exhaustive save or display coverage.

Restart after updating. Back up your save first. The **source** archive contains corresponding GPL-3.0-only sources and build instructions; use the archive without `-source` to install.
