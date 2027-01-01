# CaptureSMX 0.1.0 实测结果

测试日期：2026-12-31（Asia/Shanghai）  
主测试机：SMX-家用（当前环境）

## 1. 测试环境

| 项目 | 结果 |
| --- | --- |
| 系统标识 | Windows 10 Pro，DisplayVersion 26H1，Build 28000.1719（精简版系统） |
| Store 截图 / Game Bar | `Get-AppxPackage` 未找到 ScreenSketch / SnippingTool / XboxGamingOverlay；`C:\Windows\System32\SnippingTool.exe`、`GameBar.exe` 均不存在 |
| 显示器 | 单显示器，3840 × 2400，Windows 缩放 200%（应用日志 `windowDip=1920.0x1200.0 dpiScale=2.00`） |
| 显卡 | NVIDIA GeForce RTX A400、Intel Graphics（另有虚拟显示适配器） |
| 构建工具 | .NET SDK 8.0.428（`E:\Program Files\dotnet-sdk-8\dotnet.exe`） |
| 运行环境 | .NET 8 Desktop Runtime x64 |
| 部署路径 | `E:\Program Files\CaptureSMX\CaptureSMX.exe` |
| PE 子系统 | `2 = WINDOWS_GUI`，x64（无控制台窗口） |
| 配置 | `C:\Users\SunmanXU\AppData\Local\CaptureSMX\settings.json`（最终恢复为默认值） |
| 日志 | `C:\Users\SunmanXU\AppData\Local\CaptureSMX\logs\capture-20261231.log` |

验证用工具：系统自带 `CopyFromScreen` 截图、PowerShell UI Automation、Win32 `mouse_event` / `keybd_event` 输入脚本（[tests/UiInput.ps1](../tests/UiInput.ps1)）、本机已安装的 `ffprobe` / `ffmpeg`（仅用于检查成片，未捆绑进 CaptureSMX）。

## 2. 验收项逐项结果

### 2.1 托盘常驻、单实例、无控制台、开机自启

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 启动 `CaptureSMX.exe` | 进程存活，无主窗口 / 无控制台，日志写入 `Hotkey registered: screenshot = Alt+Shift+S`、`record = Alt+Shift+R` | 通过 |
| PE 子系统检查 | `Subsystem = 2 (WINDOWS_GUI)`，Machine `0x8664` | 通过 |
| 再次启动 `--settings` | 进程数仍为 1，设置窗口打开；命令行通过命名管道转发给现有实例 | 通过 |
| `--record` / `--stop` 转发 | `--record` 进入区域录屏、`--stop` 让已在运行的实例停止并保存 MP4 | 通过 |
| 开机自启默认关闭 | 设置 JSON `AutoStart=false`；注册表 `HKCU\...\Run\CaptureSMX` 不存在 | 通过 |
| 设置中开启开机自启 | 通过设置窗口切换并保存后，注册表值为 `"E:\Program Files\CaptureSMX\CaptureSMX.exe"` | 通过 |
| 设置中关闭开机自启 | 再切回关闭并保存后，注册表值被删除，`settings.json` 中 `AutoStart=false` | 通过 |

### 2.2 设置窗口

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 窗口外观 | 自绘顶栏（置顶 / 最小化 / 最大化还原 / 关闭）、深蓝黑底、圆角卡片、蓝色强调色，无原生标题栏；截图见 [settings-window.png](evidence/settings-window.png) | 通过 |
| 置顶按钮 | 鼠标点击置顶：`settings.json` 的 `TopMost` 变为 `true`；再点变回 `false` | 通过 |
| 最大化 / 还原 | UIA 触发最大化：窗口状态 `Maximized`，按钮图标从 `E922` 切到 `E923`；还原后 `Normal`，图标回到 `E922` | 通过 |
| 保存设置 | UI 实际修改 30 → 15 → 30 FPS、麦克风选择、指针开关、系统声音开关、开机自启；`settings.json` 与注册表同步变化 | 通过 |
| 修改快捷键 | 点击截图快捷键输入框，按下 `Alt+Shift+X` → 保存 → `ScreenshotHotkey=Alt+Shift+X`，日志显示注册成功；按 `Alt+Shift+X` 成功弹出截图覆盖层；随后改回 `Alt+Shift+S` 并复测生效 | 通过 |
| 快捷键占用回滚 | 实现为：注册失败时恢复旧快捷键并在窗口底部显示错误、不关闭窗口（代码路径）；本机默认键未被占用 | 代码已实现，未人为占用按键做实测 |
| 取消 / 关闭 | 关闭后进程仍在托盘运行，主窗口标题为空 | 通过 |

### 2.3 截图：区域选择、重新调整、标注、撤销重做、保存与剪贴板

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 默认快捷键 `Alt+Shift+S` 打开覆盖层 | 日志：`Capture overlay ready: mode=Screenshot virtual=(0,0,3840,2400) windowDip=1920.0x1200.0 dpiScale=2.00` | 通过 |
| 冻结屏幕 + 选区 + 尺寸 | 截图覆盖层冻结桌面、显示遮罩和实时像素尺寸；物理拖动 `(600,500) → (1600,1100)` 显示 `1000 × 600`；见 [overlay-selection.png](evidence/overlay-selection.png) | 通过 |
| 重新调整选区 | 拖动右下角手柄 `(1600,1100) → (1700,1200)`，尺寸标签变成 `1100 × 700` | 通过 |
| 标注工具 | 实际在覆盖层中画出矩形、椭圆、箭头、画笔、马赛克、中文文字 `测试文字 SMX`；工具栏切换与字母快捷键均生效；见 [overlay-annotated.png](evidence/overlay-annotated.png) | 通过 |
| 文字输入 | 文字工具点击后出现编辑框；用剪贴板粘贴中文文本并按 `Enter` 提交；导出 PNG 中文字渲染正确 | 通过 |
| 撤销 / 重做 | 在 6 个标注状态按 `Ctrl+Z` 后文字区域红色像素 `4371 → 0`，按 `Ctrl+Y` 后 `0 → 4371`（PIL 统计） | 通过 |
| `Enter` 确认 / `Esc` 取消 | `Enter` 保存并关闭；`Esc` 覆盖层关闭，日志 `Screenshot cancelled` | 通过 |
| PNG 导出尺寸与位置 | 选区 `(500,500,800,500)` 导出 PNG 为 `800 × 500`；在 `(600,600)-(900,800)` 画的矩形在 PNG 中准确位于局部 `(100,100)-(400,300)`，4K 200% 下无偏移；见 [screenshot-region-800x500.png](evidence/screenshot-region-800x500.png) | 通过 |
| 综合 PNG 样例 | 1000 × 600 PNG 包含全部 6 种标注，文件 79,261 字节；见 [screenshot-annotated-1000x600.png](evidence/screenshot-annotated-1000x600.png) | 通过 |
| 自动复制到剪贴板 | WPF `Clipboard` 读取：图片 `800 × 500`，文件列表包含同一 PNG 路径；日志 `Screenshot clipboard copy OK` | 通过 |
| 全屏截图（鼠标所在屏幕） | `--screenshot-full`：保存 3840 × 2400 PNG（1,505,822 字节），剪贴板图片 3840 × 2400 + 文件路径，日志 `Fullscreen screenshot ... clipboard=True`；见 [screenshot-fullscreen-3840x2400.png](evidence/screenshot-fullscreen-3840x2400.png) | 通过 |
| 4K 200% 坐标 | 覆盖层按物理像素铺满 3840 × 2400，尺寸标签、选区、标注、导出 PNG 坐标一致，无 2x 偏移 | 通过 |

> 说明：截图覆盖层默认隐藏 IME，避免中文输入法把 `R/E/A/P/T/M` 工具快捷键吞成候选词；进入文字编辑时恢复 IME，提交 / 取消后再次关闭。该问题在实测中发现并已修复，修复后快捷键与中文文字输入均通过。

### 2.4 录屏：区域 / 全屏、倒计时、控制条、编码、音频、指针

测试素材：`tests/tone.wav`（440 Hz、-8.7 dBFS 左右、48 kHz 立体声）；录屏时用本机默认播放设备播放，经 WASAPI loopback 捕获。`ffprobe` / `ffmpeg volumedetect` 仅用于验证成片。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 区域录屏 `1280×720@30` + 系统声音，`--stop` 停止 | `Recording_20261231_170647_402.mp4`，429,793 字节；H.264 `1280×720`、30/1 fps、199 帧、视频 6.73 s；AAC 48 kHz 立体声、272 帧；格式时长 6.73 s；音频 mean `-11.8 dB`、max `-8.7 dB`；剪贴板文本等于文件完整路径；见 [recording-1280x720-30fps-sysaudio.mp4](evidence/recording-1280x720-30fps-sysaudio.mp4) | 通过 |
| 快捷键第二次按下停止 | 区域录屏与全屏录屏中按 `Alt+Shift+R` 均停止并保存；进程保持存活 | 通过 |
| 3 秒倒计时 | 日志 `Countdown started` 到 `Starting recording` 间隔约 3.1 s；倒计时窗口带 `WDA_EXCLUDEFROMCAPTURE`（GDI 截图不可见属预期） | 通过 |
| 录制控制条 | 录制中枚举到可见窗口：`CaptureSMX 录制中`，物理矩形 `(1572,52)-(2268,176)`（顶部居中）；日志 `RecordingBar shown; excluded from capture` | 通过 |
| 控制条 / 选区不进入画面 | 3840×2400 全屏录制第 6 秒抽帧，顶部中心区域显示正常桌面窗口（无深色控制条）；见 [recording-bar-excluded-topcrop.png](evidence/recording-bar-excluded-topcrop.png) | 通过 |
| 全屏 `3840×2400`，设置 30 FPS，软件编码自动降帧 | 自动改为 15 FPS 并在日志/托盘提示说明；`Recording_20261231_171311_477.mp4`，5,543,822 字节；H.264 3840×2400、15/1 fps、109 帧、7.27 s；格式时长 7.38 s，对应实际录制 7.3 s，时长完整；见 [recording-3840x2400-15fps-auto-downshift.mp4](evidence/recording-3840x2400-15fps-auto-downshift.mp4) | 通过（自动降帧） |
| 全屏 `3840×2400`，显式 15 FPS | `Recording_20261231_171122_859.mp4`，7,032,266 字节；H.264 3840×2400、15/1 fps、142 帧、视频 9.47 s；格式时长 9.58 s，对应实际录制 9.4 s；音频 mean `-11.8 dB`、max `-8.6 dB` | 通过 |
| 区域 `1280×720@60` + 系统声音 + 指针 | `Recording_20261231_171610_836.mp4`，402,081 字节；H.264 1280×720、60/1 fps、avg 60/1、344 帧、5.73 s；AAC 5.76 s；格式时长 5.80 s，对应实际录制 5.7 s；剪贴板路径复制成功；见 [recording-1280x720-60fps-cursor-on.mp4](evidence/recording-1280x720-60fps-cursor-on.mp4) | 通过 |
| 录制鼠标指针 = 开 | 录制中鼠标移动到物理 `(950,700)`；抽帧在选区局部 `(750,500)` 处可见白色箭头指针；见 [recording-frame-cursor-on.png](evidence/recording-frame-cursor-on.png) | 通过 |
| 鼠标指针 = 关 | 在设置窗口关闭「录制鼠标指针」并保存；同样录制并移动鼠标到 `(950,700)`；抽帧该位置无指针；见 [recording-frame-cursor-off.png](evidence/recording-frame-cursor-off.png) | 通过 |
| 系统声音 = 关 | 在设置窗口关闭「录制系统声音」并保存；输出仅 1 条 H.264 视频流，无 AAC 音轨（`Recording_20261231_171847_655.mp4`，5.17 s） | 通过 |
| 麦克风选择与混音 | 设置窗口选择 `Microphone (2- Razer Seiren V3 Mini)`；日志 `Audio capture started: system=True, microphone=Microphone (2- Razer Seiren V3 Mini)`，`Audio chunk=100 ... sysFrames=96479 micFrames=138239`；输出 AAC 48 kHz 立体声，视频 5.60 s / 音频 5.67 s；mean `-12.6 dB`、max `-7.9 dB`（系统声音 + 麦克风混音）；见日志 17:14:46–17:14:52 | 通过 |
| 录制完成剪贴板与托盘 | 日志 `Recording saved UI: ... clipboard=True` 紧接 `TrayTip shown [Info]: 录屏已保存，文件路径已复制到剪贴板 ...`；剪贴板文本与文件路径一致 | 通过 |
| 15/30/60 FPS 设置 | 设置窗口可保存 15 / 30 / 60；实际成片 `15/1`、`30/1`、`60/1` 均得到验证 | 通过 |

### 2.5 录屏编码器信息与回退

在 SMX-家用（RTX A400 + Intel Graphics 混合显卡）上实际日志（硬件编码准备失败、软件回退成功）：

```text
Recorder ready: monitor=\\.\DISPLAY1 item=3840x2400 region=(200,200,1280,720) fps=30 cursor=True bitrate=4000000 audio=True sys=True mic=off
MediaStreamSource closed: Done
[ERROR] MediaTranscoder prepare exception (hardware=True) | COMException:  | HRESULT=0xC00D6D60
[WARN] H.264 硬件编码不可用，回退到 Windows 自带 Media Foundation 软件 H.264 编码器。硬件 HRESULT=0xC00D6D60
[INFO] MediaTranscoder prepared: hardware=False, fallback=True, video=H264 1280x720@30 4000000bps, audio=AAC 48kHz stereo 192k
```

- 硬件加速尝试：`HardwareAccelerationEnabled = true` 时 `PrepareMediaStreamSourceTranscodeAsync` 抛出 `COMException`，真实 HRESULT = **`0xC00D6D60`**；即使保持同样输入格式，软件路径可正常准备。
- 软件回退：`HardwareAccelerationEnabled = false`，仍为 Windows 自带 Media Foundation H.264 编码器 + AAC 编码器，输出 MP4 经 `ffprobe` 确认为 `h264 (avc1) + aac`，可正常解码抽帧。
- 后续录制在同一进程内会记住硬件不可用并直接走软件回退，日志仍保留原始 HRESULT。
- 在 WFHZY08（公司机）上同版本 0.1.0 构建包、同一编码参数准备结果为 `hardware=True, fallback=False`，`1280×720@30` 与 `2560×1440@30` 均实际走硬件编码并成功保存（之后构建仅把前台抢占改为后台线程、修正异常对象 HResult 赋值，编码配置与流程未变），说明硬件路径本身可用，家用机是环境相关的硬件编码不可用。
- 失败路径实测：开发中曾因复用 `MediaStreamDescriptor` 触发软件回退 `0xC00D4650`；当时 CaptureSMX 弹出带原因和 HRESULT 的错误框、托盘错误提示，并把完整异常写入日志，没有静默失败。随后改为每次尝试新建 Descriptor，该问题已修复。

### 2.6 4K 200% 截图 / 录屏对齐专项

| 测试 | 结果 |
| --- | --- |
| 覆盖层 DPI | 日志 `dpiScale=2.00`，WPF 窗口 `1920×1200 DIP` 对应物理 `3840×2400` |
| 选区尺寸 | 物理鼠标 `(600,500)→(1600,1100)` → 标签 `1000 × 600`；调整手柄后 `1100 × 700` |
| 标注坐标 | 物理 `(700,600)→(1000,800)` 的矩形在 1000×600 导出 PNG 中位于局部 `(100,100)-(300,300)` |
| 录屏裁剪 | 选区 `(200,200)-(1480,920)` 输出 MP4 为 `1280×720`，抽帧内容与桌面该区域一致 |
| 全屏录屏 | 输出 `3840×2400`（自动降帧后 15 FPS），抽帧与桌面布局一致 |

### 2.7 公司机 WFHZY08（2K 2560×1440、100% 缩放）补充验证

补充测试机：WFHZY08（公司机，Windows 10 IoT Enterprise LTSC 2024 24H2，Build 26100.8037，.NET Desktop Runtime 8.0.0）。桌面环境：主显示器 `2560×1440 @ (0,0)`、DPI 96（100%），另有两块虚拟显示器 `3840×2160` 位于负坐标 / 正坐标，虚拟桌面 `(0,-715,6400,4320)`。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 截图快捷键冲突处理 | `Alt+Shift+S` 在 WFHZY08 已被其他程序占用：`RegisterHotKey` 返回 Win32 错误 `1409`；CaptureSMX 弹出托盘警告「截图快捷键 Alt+Shift+S 注册失败…」，不崩溃，另一个快捷键 `Alt+Shift+R` 仍正常注册 | 通过（冲突降级） |
| 2K 全屏截图 | 命令行 `--screenshot-full`（鼠标位于主显示器）：保存 PNG `2560×1440`、4,035,006 字节；日志 `monitor=显示器 1（2560×1440，主显示器）`、`clipboard=True`；剪贴板图片 `2560×1440` | 通过 |
| 2K 100% 区域截图 + 标注 | `--screenshot`：日志 `Capture overlay ready: ... virtual=(0,-715,6400,4320) windowDip=6400.0x4320.0 dpiScale=1.00`；物理拖动 `(300,300)→(1300,900)` 得到全局选区 `(300,1015,1000,600)`（虚拟桌面顶部 y=-715）；导出 PNG `1000×600`、974,701 字节；在 `(400,400)-(700,600)` 画的矩形在 PNG 中位于局部 `(100,100)-(400,300)`；剪贴板写入成功；见 [company-wfhzy08-2k-region.png](evidence/company-wfhzy08-2k-region.png) | 通过 |
| 2K 区域录屏 `1280×720@30` + 系统声音 | **硬件编码成功**：日志 `MediaTranscoder prepared: hardware=True, fallback=False, video=H264 1280x720@30 4000000bps`；输出 `Recording_20261231_172910_311.mp4`，3,052,846 字节；H.264 1280×720、30/1 fps、163 帧、5.43 s；AAC 48 kHz 立体声、257 帧、5.48 s；格式 5.49 s；日志 `clipboard=True`、`TrayTip shown [Info]` | 通过 |
| 2K 全屏录屏 `2560×1440@30` + 系统声音，硬件编码 | `Recording_20261231_172955_451.mp4`，47,645,520 字节；H.264 2560×1440、30/1 fps、1010 帧、33.67 s；AAC 48 kHz 立体声、1577 帧、33.64 s；格式 33.69 s；日志 `hardware=True, fallback=False`、`clipboard=True` | 通过 |
| 倒计时延迟问题 | WFHZY08 该次全屏录屏测试中，倒计时从日志开始到实际录制耗时约 14.4 s（主因定位为 `ForegroundWindow` 跨进程前台抢占调用在 UI 线程阻塞）。已将 `WindowPlacement.ForceForeground` 改为线程池后台执行，WPF 计时器不再被阻塞；修复后家用机复测倒计时仍约 3 s、无点击直接 `Esc` 取消正常；WFHZY08 统一框选版复测：`Countdown started 18:40:41.881` → `Starting recording 18:40:44.953`，耗时 3.07 s | 已修复（WFHZY08 复测通过） |

> WFHZY08 早期补充测试曾从临时包 `E:\Temp\CaptureSMX-test` 运行并在测试后清理；本轮（2026-12-31 晚）已在 WFHZY08 同步工程源码 `E:\Projects\capture-smx`，本机 .NET 8 构建并永久安装到 `E:\Program Files\CaptureSMX\CaptureSMX.exe`，统一框选版复测通过，详见 2.9。未改动 `E:\Projects\hub-smx`。

### 2.8 统一框选界面 + QQ 风格标注（2026-12-31 迭代复测）

迭代内容：截图与录屏入口统一为一个框选覆盖层，框选后下方保留截图和录屏按钮；标注新增直线、高亮笔、自动序号、多行文字、8 色、三档大小，文字可粘贴中文，移动选区时标注跟随。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 统一框选界面（截图入口） | `--screenshot` 打开覆盖层，物理拖动 `(500,400)→(1500,1000)` 显示 `1000 × 600`，下方双行工具栏含 10 种标注工具、8 色、细/中/粗、取消、`完成 Enter`（主按钮）、`● 录屏`（次按钮）；见 [overlay-unified-screenshot-mode.png](evidence/overlay-unified-screenshot-mode.png) | 通过 |
| 统一框选界面（录屏入口） | `--record` 打开同一覆盖层，物理拖动 `(600,400)→(1400,900)` 显示 `800 × 500`，工具栏主按钮为 `● 开始录屏 Enter`、次按钮为 `截图`；见 [overlay-unified-record-mode.png](evidence/overlay-unified-record-mode.png) | 通过 |
| 4K 200% 坐标 | 新覆盖层在 3840×2400、200% 下选区、尺寸标签、工具栏、标注笔迹与导出 PNG 局部坐标一致；物理像素坐标无 2 倍偏移 | 通过 |
| QQ 风格标注 | 快捷键 `R/A/H/N/T` 分别画矩形、箭头、高亮笔、序号 1/2、文字；黄色（点击第 3 个色块）应用到箭头、序号、文字和高亮笔；见 [overlay-unified-annotations.png](evidence/overlay-unified-annotations.png) | 通过 |
| 撤销 / 重做 | 提交后按 `Ctrl+Z` 移除文字标注（撤销按钮置灰 / 重做可用），按 `Ctrl+Y` 恢复；见 [overlay-unified-undo.png](evidence/overlay-unified-undo.png)、[overlay-unified-redo.png](evidence/overlay-unified-redo.png) | 通过 |
| 截图保存与剪贴板 | `Enter` 确认：日志 `Screenshot composed: selection=(400,400,1000,600) annotations=6`，保存 `Screenshot_20261231_180956_381.png`（58,891 字节，1000×600）；剪贴板图片 1000×600 + 文件列表；导出 PNG 中矩形、序号、箭头、文字、高亮笔均清晰且无偏移；见 [screenshot-unified-1000x600.png](evidence/screenshot-unified-1000x600.png) | 通过 |
| 多行中文文字 | 文字工具点击后 `Ctrl+V` 粘贴「中文标注 第一行」，`Shift+Enter` 换行再粘贴 `Second line 123`，`Enter` 提交；覆盖层与导出 PNG 中两行中文 / 英文渲染正确；见 [overlay-unified-text-multiline.png](evidence/overlay-unified-text-multiline.png) | 通过 |
| 移动选区与标注 | 切换选择工具后拖拽选区内空白处 `(1200,900)→(1300,950)`，选区从 `(500,400)` 移到 `(600,450)`，文字标注同步跟随；日志 `Screenshot composed: selection=(600,450,1000,600) annotations=1`，导出 PNG 中文字位于新位置；见 [screenshot-unified-moved-1000x600.png](evidence/screenshot-unified-moved-1000x600.png) | 通过 |
| 截图入口点击「● 录屏」 | 用 UIA 触发 `● 录屏`：日志 `Record action chosen from overlay: initialMode=Screenshot region=(500,400,1000,600)` → 3 秒倒计时 → 开始录制；录制约 6.9 s 后 `--stop` 保存 `Recording_20261231_181121_533.mp4`（423,047 字节）；`ffprobe`：H.264 1000×600 30 fps + AAC 48 kHz 立体声，可解码抽帧；抽帧与桌面 `(500,400,1000,600)` 区域一致、无工具栏 / 选区边框进入画面；见 [recording-unified-frame.png](evidence/recording-unified-frame.png) | 通过 |
| 录屏入口开始 / 停止 | `--record` 框选 `(600,400,800,500)` 后按 `Enter`：`Recording UI active: region=(600,400,800,500)`，界面无残留；按 `Alt+Shift+R` 停止，保存 `Recording_20261231_181040_478.mp4`（126,770 字节，30 fps，硬件 `0xC00D6D60` 自动软件回退） | 通过 |
| 录屏入口点击「截图」 | `--record` 框选 `(600,400,700,450)` 后用 UIA 触发 `截图`：保存 `Screenshot_20261231_181243_123.png`（10,673 字节，700×450），剪贴板成功；日志 `Screenshot composed: selection=(600,400,700,450) annotations=0` | 通过 |
| 取消路径 | 截图模式、录屏模式下按 `Esc` 均关闭覆盖层且不保存文件，日志 `Capture overlay cancelled`；未选择区域按 `Enter` 不产生动作 | 通过 |
| 全局快捷键入口 | 发送 `Alt+Shift+S`：日志 `Capture overlay ready: mode=Screenshot`，拖拽 `(500,450)→(1500,1050)` 显示 `1000 × 600` 和新双行工具栏；见 [overlay-unified-hotkey.png](evidence/overlay-unified-hotkey.png)；按 `Esc` 取消 | 通过 |
| 入口互斥 | 录制中或覆盖层打开时再次触发截图 / 录屏入口由 `RunCaptureOverlayAsync` 统一拦截并托盘提示；录屏中停止键 `Alt+Shift+R` 仍走停止保存路径（上项已实测） | 通过 |
| 输入脚本 DPI 适配 | 更新 [tests/UiInput.ps1](../tests/UiInput.ps1)：启动时声明 PerMonitorV2 DPI 感知，`Screen-Shot` 按 `SystemInformation.VirtualScreen` 抓全虚拟桌面，解决 4K 200% 下测试脚本鼠标坐标被系统乘 2 的问题（应用本身坐标正确） | 测试工具修复 |

> 说明：本次复测在 SMX-家用（单显示器 3840×2400、200%）完成，未改动 `E:\Projects\hub-smx`；公司机 WFHZY08 同版统一框选回归见 2.9。

### 2.9 公司机 WFHZY08 统一框选版回归（2K 2560×1440、100% 缩放）

WFHZY08 本轮同步同源工程到 `E:\Projects\capture-smx`，本机 .NET SDK 8 构建后自动部署到 `E:\Program Files\CaptureSMX`（`CaptureSMX.exe` 0.1.0，PE subsystem=2 无控制台）；托盘进程运行中，注册快捷键 `Alt+Shift+S` / `Alt+Shift+R` 均成功。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 统一框选界面（2K 100%） | `--screenshot` 打开覆盖层：`Capture overlay ready: mode=Screenshot virtual=(0,-715,6400,4320) windowDip=6400.0x4320.0 dpiScale=1.00`；物理拖动 `(400,300)→(1200,800)` 显示 `800 × 500`，下方双行工具栏完整、位置无偏移；见 [company-wfhzy08-2k-unified.png](evidence/company-wfhzy08-2k-unified.png) | 通过 |
| QQ 风格标注 + 截图保存 | 通过 UIA 定位工具栏按钮并鼠标点击：矩形（绿）、直线、箭头、高亮笔、序号 1/2、文字工具粘贴中文「公司机 2K 统一框选测试」；日志 `Screenshot composed: selection=(400,1015,800,500) annotations=7`；保存 `Screenshot_20261231_184003_757.png`（255,204 字节，800×500），剪贴板图片 800×500；导出 PNG 无工具栏、中文渲染和位置正确；见 [company-wfhzy08-2k-screenshot-800x500.png](evidence/company-wfhzy08-2k-screenshot-800x500.png) | 通过 |
| 区域录屏（2K 100%、硬件编码） | `--record` 拖选 `(400,300)→(1200,750)` 得到 `800×450`，`Enter` 后约 3.07 s 开始录制；`MediaTranscoder prepared: hardware=True, fallback=False, video=H264 800x450@30 4000000bps, audio=AAC 48kHz stereo 192k`；录制约 6.0 s 后 `--stop` 保存 `Recording_20261231_184044_953.mp4`（3,149,299 字节），`clipboard=True`、托盘提示正常；系统 Explorer 属性：800×450、30.00 fps、数据速率 4001 kbps、视频 H.264、总比特率 4194 kbps；MP4 含 `ftyp/moov/mdat/avc1/mp4a`；见 [company-wfhzy08-2k-recording-800x450.mp4](evidence/company-wfhzy08-2k-recording-800x450.mp4) | 通过 |
| 系统声音实际录到 | 录制期间循环播放 `tests/tone.wav`；WASAPI loopback 日志 `Audio chunk=300 frames=960 sysFrames=287039 micFrames=0`（约 5.98 s）；用 NAudio MediaFoundationReader 解码 AAC 为 PCM 48 kHz 双声道，逐秒 RMS：`0.143 / 0.2589 / 0.2589 / 0.259 / 0.2589 / 0.2507`，峰值 `0.3677`，确认真实录到系统播放音而非静音数据包 | 通过 |
| 成片可播放与抽帧检查 | WPF `MediaPlayer` 打开成片：`opened=True failed= duration=00:00:06 vw=800 vh=450 hasAudio=True hasVideo=True`，播放 1.5 s 后 `Position=1.48s`；WFHZY08 无 ffmpeg，用 MediaPlayer 渲染第 2 秒帧保存 [company-wfhzy08-2k-recording-frame.png](evidence/company-wfhzy08-2k-recording-frame.png)，画面为选区内容，无录制控制条 / 选区边框 | 通过 |
| 全局快捷键 | 用 `keybd_event` 发送 `Alt+Shift+R` → 覆盖层打开（`mode=RecordRegion`），`Esc` 取消；发送 `Alt+Shift+S` → 覆盖层打开（`mode=Screenshot`），`Esc` 取消；再次 `Alt+Shift+R` 框选后 `Enter` 进入倒计时并录制，再按 `Alt+Shift+R` 成功停止，保存 `Recording_20261231_184221_515.mp4`（753,512 字节，1.4 s，`hardware=True fallback=False`，`clipboard=True`，托盘提示正常），停止后无覆盖层残留，进程 `responding=True` | 通过 |
| 设置窗口与配置 | `--settings` 打开 `CaptureSMX 设置`，UIA 点击「保存并应用」后窗口关闭并生成 `%LOCALAPPDATA%\CaptureSMX\settings.json`，内容为默认值：`Alt+Shift+S` / `Alt+Shift+R`、`DefaultFps=30`、`RecordSystemAudio=true`、`ShowPointer=true`、`AutoStart=false`、`MicrophoneDeviceId=""` | 通过 |
| 覆盖层退出 / 进程稳定性 | 全部自动化结束后无常驻覆盖层 / 设置窗口，`CaptureSMX` 托盘进程存活且响应；日志无 ERROR / 未处理异常 | 通过 |

> 说明：WFHZY08 上的旧版批量分进程自动化曾出现标注数量异常（`annotations=30`）以及覆盖层停留期间被外部输入触发录屏的现象；改用单进程、全流程一气呵成的 `tests/wfh-unified-check.ps1`、`tests/wfh-record-check.ps1`、`tests/wfh-hotkey-check.ps1` 后结果稳定可复现。该组测试脚本引用了 WFHZY08 的绝对路径，作为本机回归脚本保留。WFHZY08 工程副本只包含本节新增的公司机证据，其余 2.1–2.8 的证据文件位于 SMX-家用 `E:\Projects\capture-smx\docs\evidence`。

### 2.10 SMX-家用源码同步 + 4K 200% 回归（2026-12-31 晚）

- 从 WFHZY08 打包最新工程（`capture-smx-src-20261231.zip`，2,167,278 字节，51 项，含 2.9 文档、`tests/wfh-*.ps1`、公司机 4 项证据）复制回 SMX-家用 `E:\Projects\capture-smx`；本地 `.gitignore`、`dist` 与既有证据保留，源码与 WFHZY08 保持一致。
- 家用本机执行 `build.ps1 -Deploy -StopRunning -Run` 构建并重新部署成功：`CaptureSMX.exe` 0.1.0（200,192 字节，SHA-256 `23DA743ADBF6928B2EB9E053A12EE0FD3687FA04D671B6FE0E24425284C1FA7B`）、`CaptureSMX.dll`（244,736 字节，SHA-256 `4228E3B1E37B61D95C24925DED61EDDA70262AB46A569CFFC6886D4DE88441F0`）；新托盘进程启动并成功注册 `Alt+Shift+S` / `Alt+Shift+R`。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 统一框选 + QQ 风格标注（4K 200%） | `--screenshot`：`Capture overlay ready: mode=Screenshot virtual=(0,0,3840,2400) windowDip=1920.0x1200.0 dpiScale=2.00`；物理拖动 `(400,300)→(1200,800)` 得到 `800×500`，工具栏完整；鼠标点击颜色/工具，画矩形、直线、箭头、高亮、序号 1/2，文字粘贴「家用 4K 200% 统一框选测试」；日志 `Screenshot composed: selection=(400,300,800,500) annotations=7`，保存 `Screenshot_20261231_184815_103.png`（133,243 字节，800×500），剪贴板图片 800×500；见 [home-4k200-unified.png](evidence/home-4k200-unified.png)、[home-4k200-screenshot-800x500.png](evidence/home-4k200-screenshot-800x500.png) | 通过 |
| 区域录屏（4K 200%、800×450@30） | `--record` 拖选 `(400,300)→(1200,750)` 得到 `800×450`；倒计时 `Countdown started 18:48:35.740` → `Starting recording 18:48:38.749`（3.01 s）；硬件准备再次返回 `HRESULT=0xC00D6D60`，`MediaTranscoder prepared: hardware=False, fallback=True, video=H264 800x450@30 4000000bps, audio=AAC 48kHz stereo 192k`；录制约 6.3 s 后 `--stop` 保存 `Recording_20261231_184838_749.mp4`（270,762 字节）；`ffprobe`：H.264 800×450、30/1 fps、190 帧，AAC 48 kHz 双声道、格式时长 6.50 s；`clipboard=True`、托盘提示正常；见 [home-4k200-recording-800x450.mp4](evidence/home-4k200-recording-800x450.mp4) | 通过 |
| 系统声音与成片画面 | 录制中播放 `tests/tone.wav`；`ffmpeg volumedetect`：`mean_volume: -12.5 dB`、`max_volume: -8.2 dB`；日志音频块 sysFrames 递增至 262,079（约 5.46 s），停止时按音频尾部补静音对齐；第 2 秒抽帧见 [home-4k200-recording-frame.png](evidence/home-4k200-recording-frame.png)，画面为选区内容，无录制控制条 / 选区边框；剪贴板文本为成片完整路径 | 通过 |
| 全局快捷键（重启后） | `Alt+Shift+R` 打开 `mode=RecordRegion` 覆盖层，`Esc` 取消；`Alt+Shift+S` 打开 `mode=Screenshot` 覆盖层，`Esc` 取消；再由 `Alt+Shift+R` 打开并拖选 `(500,350)→(1100,700)` 得到 `600×350`，`Enter` 后 3.02 s 开始录制，再按 `Alt+Shift+R` 停止，保存 `Recording_20261231_184912_902.mp4`（8,470 字节，2.1 s，软件回退）；托盘提示正常、无覆盖层残留、进程 `responding=True` | 通过 |

> 说明：家用上首次自动化使用 60/50 ms 快速鼠标注入时，选区起点落在第一次移动采样点（800×500 变成 720×450）；把测试脚本鼠标移动/按下等待调到 90 ms 后坐标精确复原为 `(400,300,800,500)`，系测试输入时序问题，应用自身坐标换算正确。`tests/home-unified-check.ps1`、`tests/home-record-check.ps1` 为本机回归脚本。

### 2.11 交互增强：序号+文字 / 倒计时保留选区 / 录制范围框 / 左下角悬浮预览（2026-12-31 晚）

新增设置 `NumberLabelEnabled`（默认 true）与 `ShowPreviewAfterCapture`（默认 true）；工具栏增加「序号+字」快捷开关；新增 `CapturePreviewWindow`、`RecordingFrameWindow`；区域录屏的 3 秒倒计时移入框选覆盖层内完成。重新构建部署本机：`CaptureSMX.exe` 200,192 字节（SHA-256 `23DA743ADBF6928B2EB9E053A12EE0FD3687FA04D671B6FE0E24425284C1FA7B`），`CaptureSMX.dll` 265,728 字节（SHA-256 `2ED96E7FE08C6811DFB896395E0134D87125F36F2D46D2086973D87C204D994C`），进程 pid 7076 正常响应。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 序号附带文字（可选项） | 4K 200% `--screenshot` 物理拖动 `(400,300)→(1200,800)` 精确得到 `800×500`；点击「序号」后点画布 `(600,420)`，UIA 焦点落到 `NumberLabelEditor`（rect `644,386,300×68`），粘贴「流程说明」后 `Enter`；再点 `(600,520)` 输入「第二步」`Enter`；再点 `(600,660)` 按 `Esc` 取消文字但保留序号 3；切回选择工具后日志 `Screenshot composed: selection=(400,300,800,500) annotations=3`，保存 `Screenshot_20261231_190224_163.png`（125,749 字节，800×500），剪贴板图片 800×500；导出图中 1 右侧「流程说明」、2 右侧「第二步」、3 只有编号，颜色/字号与当前设置一致；见 [home-number-label-editing.png](evidence/home-number-label-editing.png)、[home-number-label-overlay.png](evidence/home-number-label-overlay.png)、[home-number-label-screenshot.png](evidence/home-number-label-screenshot.png) | 通过 |
| 工具栏 / 设置开关 | 工具栏「序号+字」Toggle 存在，鼠标点击从 On 切到 Off 后，再点序号不会弹出输入框（`NumberLabelEditor` 宽 0）；`--settings` 中 `NumberLabelToggle` / `PreviewToggle` 均存在且为 On，点击「保存并应用」后 `settings.json` 写入 `"NumberLabelEnabled": true`、`"ShowPreviewAfterCapture": true`，日志记录 `numberLabel=True preview=True`；见 [home-settings-options.png](evidence/home-settings-options.png) | 通过 |
| 点击「● 录屏」保留选区倒计时 | 在截图入口框选 `800×450` 后用鼠标点击工具栏「● 录屏」：日志 `Record action chosen ... region=(400,300,800,450)`、`Recording countdown started in overlay: seconds=3`；0.65 秒后覆盖层仍在，画面保留冻结屏幕、选区外变暗、蓝色选区边框和「● 录制倒计时 3 秒 · 800 × 450 · Esc 取消」徽标；见 [home-countdown-overlay.png](evidence/home-countdown-overlay.png)；随后 `Recording countdown tick: remaining=2`，倒计时结束覆盖层关闭并立即录制 | 通过 |
| 倒计时取消 | `--record` 框选 `600×350` 后 `Enter` 进入倒计时（`overlay_in_countdown=True`），按 `Esc` 后覆盖层关闭、无录制窗口、无新 MP4（`new_recording_files=0`），日志 `Recording countdown cancelled in overlay` → `Capture overlay cancelled` | 通过 |
| 录制中范围反馈 | 开始录制后 UIA 窗口 `CaptureSMX 录制中` 存在，rect `1488,52,864×124`，其中 `RecordingRegionText = 800 × 450`；`CaptureSMX 录制范围` 窗口存在，rect `394,294,812×462`（即选区 `400,300,800×450` 四周外扩 6 像素），日志 `Recording frame shown ... click-through and excluded from capture`；停止后两个窗口均消失 | 通过 |
| 录制成片 / 系统声音 | 点击录制条「停止并保存」按钮：成片 `Recording_20261231_185958_769.mp4`（247,698 字节）；`ffprobe`：H.264 800×450、30/1 fps、174 帧，AAC 48 kHz 双声道、281 帧，格式时长 6.02 s；硬件再次返回 `0xC00D6D60` 走软件回退；`tone.wav` 的 `volumedetect` 为 `mean_volume: -12.2 dB` / `max_volume: -8.7 dB`；第 2 秒抽帧 [home-feature-recording-frame.png](evidence/home-feature-recording-frame.png) 确认画面中无蓝色范围框、无录制控制条；成片副本 [home-feature-recording.mp4](evidence/home-feature-recording.mp4) | 通过 |
| 悬浮预览（截图） | 截图保存后 `CaptureSMX 预览` 窗口出现在主屏左下 `36,1824,600×460`（200% 下 18 DIP 边距）；缩略图显示带标注的导出图，左上角徽标 `800 × 500`，标题为文件名，下方提示「按住图片拖拽，单击再次复制」；单击缩略图后 UIA `PreviewHintText=已复制图片到剪贴板 ✓`；调用关闭后窗口消失；见 [home-preview-screenshot.png](evidence/home-preview-screenshot.png) | 通过 |
| 悬浮预览（录屏） | 录屏保存后预览小窗出现在同一位置：时长徽标 `00:06`、`MP4 录屏` 卡片、标题文件名、提示 `6.0s · 0.2 MB · 拖拽到其他程序，双击播放`；见 [home-preview-video.png](evidence/home-preview-video.png) | 通过 |
| 从预览小窗拖拽文件 | 启动 WinForms DropTarget 窗口（rect `1800,950,520×300`），用鼠标从预览缩略图 `(336,1974)` 拖动到目标中心 `(2060,1100)`；目标 `DragDrop` 收到 `FileDrop` 文件路径、`BITMAP=YES`、`TEXT=路径`；CaptureSMX 日志 `Preview drag completed: ...Screenshot_20261231_190115_259.png`；测试后关闭预览成功 | 通过 |

> 本组新增测试脚本：`tests/home-feature-number-preview.ps1`、`home-feature-record-feedback.ps1`、`home-feature-preview-drag.ps1`、`drop-target.ps1`、`home-feature-options.ps1`、`home-feature-countdown-cancel.ps1`。测试期间无未处理异常；日志中的 `0xC00D6D60` 为家用机预期的硬件编码不可用回退。

### 2.12 工程与交付文件

| 检查 | 结果 |
| --- | --- |
| 源码工程 | `E:\Projects\capture-smx`，未修改 `E:\Projects\hub-smx` 任何文件 |
| 构建脚本 | `build.ps1`（发布 + 可选部署/停止/启动）、`install.ps1`（发布 + 部署 + 文档 + 开始菜单快捷方式） |
| 可运行程序 | `E:\Program Files\CaptureSMX\CaptureSMX.exe`（0.1.0，未签名，200,192 字节，SHA-256 `23DA743ADBF6928B2EB9E053A12EE0FD3687FA04D671B6FE0E24425284C1FA7B`）；`CaptureSMX.dll` 当前家用构建（含 2.11 功能）265,728 字节 / SHA-256 `2ED96E7FE08C6811DFB896395E0134D87125F36F2D46D2086973D87C204D994C`；2.10 同步时旧构建 244,736 字节 / `4228E3B1E37B61D95C24925DED61EDDA70262AB46A569CFFC6886D4DE88441F0`；WFHZY08 尚未同步 2.11 新功能，仍为旧同源构建 243,712 字节 / `955B0261BFB400F3663FD58B06A9F443A4B7A2F3F631D0933ED83DB36CDFE9D4`；两机 PE subsystem=2（Windows GUI） |
| 配置文件 | `%LOCALAPPDATA%\CaptureSMX\settings.json` |
| 说明文档 | `README.md`、`THIRD-PARTY-NOTICES.md`、`docs/TEST-RESULTS.md` |
| 测试证据 | `docs/evidence/`（覆盖层、设置窗口、导出 PNG、录屏 MP4、抽帧图） |
| 版本约定 | 保持 `0.1.0`；未打 git tag、未创建 GitHub Release、未 push |

### 2.13 录制气泡（暂停 / 终止）/ 录屏缩略图 / 拖拽复制与 Shift 移动 / 预览 UI 修复（2027-01-01）

本轮变更：移除顶部 `RecordingBarWindow` 的显示，改用主显示器右下角（任务栏托盘上方）HubSMX 风格深色胶囊气泡 `RecordingBubbleWindow`（`REC`/`已暂停`、`mm:ss`、暂停/继续按钮、红色「终止」按钮，WDA 排除捕获）；`ScreenRecorder` 增加真正的时间轴暂停/继续；录屏预览用 WPF `MediaPlayer` 抽帧生成缩略图；预览拖拽改为 `Copy | Move` 并附带 `Preferred DropEffect=Copy`；预览小窗改为固定宽度 + 自适应高度并重新排布元素。测试机 SMX-家用：单显示器 3840×2400、缩放 200%（日志 `dpiScale=2.00`）。家用机硬件编码仍按预期返回 `0xC00D6D60` 并自动回退软件 H.264。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 录制中不再显示顶部计时条 | 点击「● 录屏」后 UIA 查找 `CaptureSMX 录制气泡` 成功，旧窗口 `CaptureSMX 录制中` 不存在；气泡 rect `3244,2188,572×108`（200% 下 286×54 DIP，位于任务栏右上方），`CaptureSMX 录制范围` 蓝色范围框仍在（rect `394,294,812×462`） | 通过 |
| 气泡样式与暂停/继续/终止 | 通过仅测试用环境变量 `CAPTURESMX_BUBBLE_VISUAL_TEST=1` 临时关闭气泡排除捕获后抓屏核对：录制态为深蓝黑圆角胶囊、红点 `REC`、白色 `00:01`、暂停图标按钮、红色「终止」按钮（[home-bubble-visual-recording.png](evidence/home-bubble-visual-recording.png)）；点击暂停后状态变 `已暂停`、计时变琥珀色并冻结、暂停图标变播放图标（[home-bubble-visual-paused.png](evidence/home-bubble-visual-paused.png)）；UIA 各子控件 rect 均在气泡窗口内；正常启动不设置该环境变量，日志记录 `excluded from capture via WDA_EXCLUDEFROMCAPTURE`。鼠标点击暂停/继续/终止均生效 | 通过 |
| 暂停时间轴（静音桌面） | 区域 `800×450@30` 录制中点击暂停约 2.6 s：`elapsed_paused_1=00:01`、等待 1.6 s 后仍 `00:02/00:01` 冻结（状态 `已暂停`），恢复后继续计时；日志 `Recording paused: elapsed=2.0s` → `Recording resumed: elapsed=2.0s paused=2.6s` → `Recording timeline resumed: shift=2.62s`；停止时 `elapsed=4.6s`，成片 `Recording_20270101_031719_044.mp4`（125,073 字节）`ffprobe`：H.264 800×450、30/1 fps、137 帧，AAC 48 kHz 双声道，格式时长 **4.65 s**（暂停 2.6 s 未计入）；日志 `timeline=4.6s elapsed=4.6s videoSamples=239 lastVideo=4.60s`，无「编码速度不足」警告；见 [home-feature-bubble-pause.mp4](evidence/home-feature-bubble-pause.mp4)、[home-feature-bubble-pause-frame.png](evidence/home-feature-bubble-pause-frame.png) | 通过 |
| 暂停时间轴（系统声音） | 录制中循环播放 `tests/tone.wav`，同样暂停 2.6 s：活动录制 4.4 s，成片 `Recording_20270101_031748_359.mp4`（119,693 字节），H.264 800×450 30/1、132 帧，AAC 208 帧，格式时长 4.47 s；`volumedetect` mean `-12.4 dB` / max `-7.8 dB`，前段（0.5–1.5 s）与恢复后（3.0–4.0 s）均检测到 real tone（mean `-11.7 dB`）；见 [home-feature-bubble-pause-tone.mp4](evidence/home-feature-bubble-pause-tone.mp4)、[home-feature-bubble-pause-tone-frame.png](evidence/home-feature-bubble-pause-tone-frame.png) | 通过 |
| 静音桌面音频修复 | 发现并修复：系统声音开启但桌面静音（WASAPI loopback 无数据）时原实现会等待音频数据并导致 MediaTranscoder 视频取样被拖慢、成片时长异常（曾出现活动 4.6–5.6 s 成片 6.4–7.0 s 及「编码速度不足」）；改为静音时立即返回 20 ms 静音块 + `MediaStreamSourceSampleRequest` 异步 Deferral 实时节流 + 不再阻塞音频请求。复测 5.6 s 静音录制：成片 `Recording_20270101_031659_616.mp4` 151,733 字节，H.264 800×450 30/1、169 帧，AAC 48 kHz 双声道 267 帧，格式时长 5.73 s，日志 `videoSamples=299 lastVideo=5.68s lastAudio=5.68s`，无警告；有系统声音（tone）录制 5.6 s 成片 5.67 s，AAC mean `-12.4 dB` | 通过 |
| 气泡不进入成片 | 框选包含右下角气泡位置的区域 `(3080,2090)-(3830,2310)`（750×220，覆盖气泡 `3244,2188,572×108`）开始录制 3 s，气泡在录制期间显示并被点击终止；成片 `home-bubble-exclude.mp4`（91,365 字节，H.264 750×220、30 帧/秒、90 帧，AAC 143 帧，3.08 s），第 1.5 秒抽帧 [home-bubble-exclude-frame.png](evidence/home-bubble-exclude-frame.png) 中只有桌面背景，无气泡/暂停/终止按钮；日志 `WDA_EXCLUDEFROMCAPTURE`；范围框同样不进入画面 | 通过 |
| 录屏预览缩略图 | 录屏保存后日志 `Video thumbnail rendered: 640x360`（另一次 640x401）；预览窗显示真实成片画面缩略图 + 左上时长徽标 `00:04` + 左下「拖拽 · Shift 移动」提示 + 右下播放小图标；`MediaPlayer` 取帧后关闭释放句柄；见 [home-preview-video-thumb.png](evidence/home-preview-video-thumb.png)、[home-preview-video-thumb-screen.png](evidence/home-preview-video-thumb-screen.png) | 通过 |
| 预览 UI 不越界 | 新布局 `Width=324` + `SizeToContent=Height`（外层 10 margin，缩略图 158，底栏 Auto）；4K 200% 下预览窗 rect `36,1813,648×471`（324×235.5 DIP）；UIA 枚举 `PreviewThumbImage`、`BadgeText`、`DragHint`、`PreviewCloseButton`、`TitleText`、`PreviewHintText` 全部 `inside=True`；截图核对卡片、关闭按钮、标题、提示均在圆角窗口内；见 [home-preview-screenshot-new.png](evidence/home-preview-screenshot-new.png) | 通过 |
| 正常拖拽 = 复制 | WinForms DropTarget（`tests/drop-target-move.ps1`，rect `1500,620,520×300`）接收：`effect=Copy keystate=0`，`source_exists_after=True dest_exists_after=True`；CaptureSMX 日志 `Preview drag completed (Copy)`；预览状态 `已拖出文件（复制）✓` | 通过 |
| 拖拽中按 Shift = 移动 | 从预览缩略图拖到目标窗口，途中按下 Shift：DropTarget 收到 `effect=Move keystate=4`，`source_exists_after=False dest_exists_after=True`；CaptureSMX 日志 `Preview drag completed (Move)`，预览底部提示 `已移动文件 ✓`；`tests/home-feature-preview-shift.ps1` 在 4K 200% 复测通过 | 通过 |
| 真实资源管理器复测 | 新建空目录 `E:\Temp\capture-smx-explorer-test` 打开 Explorer 窗口：先将新截图 `Screenshot_20270101_032254_520.png` 用 Shift 拖入空目录 → 目录中存在、原文件消失（`move_folder_has_A=True orig_A_exists_after_move=False`）；再生成新截图 `Screenshot_20270101_032305_189.png` 普通拖入 → 目录中存在、原文件保留（`copy_folder_has_B=True orig_B_exists_after_copy=True`）；日志分别 `Preview drag completed (Move)` / `(Copy)`；见 [tests/explorer-drop-test.ps1](../tests/explorer-drop-test.ps1) | 通过 |
| 停止后清理与稳定性 | 点击气泡「终止」后气泡与范围框都关闭，预览出现，无覆盖层残留；托盘提示 `录屏已保存，文件路径已复制到剪贴板`；进程响应正常；英文/中文测试脚本及 Explorer 测试结束后均清理测试窗口/文件 | 通过 |

> 本轮新增测试脚本：`tests/home-feature-bubble-pause.ps1`（`tone` 参数测试系统声音）、`tests/home-bubble-visual.ps1`、`tests/home-bubble-visual-screen.ps1`、`tests/home-quick-record.ps1`、`tests/home-bubble-exclude.ps1`、`tests/home-preview-layout.ps1`、`tests/home-feature-preview-shift.ps1`、`tests/drop-target-move.ps1`、`tests/explorer-drop-test.ps1`。构建部署产物：`CaptureSMX.exe` 361,984 字节 / SHA-256 `BFABB259D7669DB3810684EDD77717562B978568B9DDD47A19FBDC2C1F7D8384`（未改），`CaptureSMX.dll` 477,184 字节 / SHA-256 `7B4AB1E0DB8FAD042585F98CF53F1FB1CC3C611F7032883E308FB587D744750C`；版本保持 0.1.0，未修改 `E:\Projects\hub-smx`。

### 2.14 序号引线 + 二次拖动文字框（2027-01-01）

本轮变更：序号（开启「序号+字」）改为两步布局：第一次左键在画面上落下序号圆标后进入拉线状态，鼠标移动时从圆标边缘向光标自动拉出同色引线（末端带圆点，超出选区贴边）；第二次左键确定引线终点并在该处弹出文字输入框；输入框改为 `NumberLabelBox`（左侧 `⋮⋮` 拖动手柄 + 文字输入框 `NumberLabelEditor`），按住手柄可在当前截图覆盖层内二次拖动精调位置，引线末端随文字框实时移动并始终限制在选区内；拖动结束后自动回到输入框继续输入。提交后序号圆标 + 引线 + 深色圆角文字底框按拖动后的位置合成到成片；关闭「序号+字」时仍只打圆标；拉线阶段 `Esc` 只取消本次引线与文字框并保留序号圆标，再按 `Esc` 才退出截图。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 单击序号只落圆标，不立即弹输入框 | 4K 200% 选区 `(400,300,800×500)`、序号工具单击 `(600,420)` 后：UIA 树中无 `NumberLabelEditor`（`after_first_click_editor=False`、`after_move_editor=not_in_tree`），焦点为空；覆盖层截图 [home-number-leader-preview.png](evidence/home-number-leader-preview.png) 显示红色圆标 `1` 与从圆标边缘拉向鼠标 `(900,500)` 的红色引线和末端圆点，没有文字框 | 通过 |
| 第二次左键定引线终点后弹出输入框 | 鼠标移到 `(900,500)` 后左键单击：焦点 `FocusedElement.AutomationId=NumberLabelEditor`；输入框 rect `907,469,290×62`（即 145×31 DIP，贴近点击锚点并按选区右边界回夹）；见 [home-number-leader-editing.png](evidence/home-number-leader-editing.png) | 通过 |
| 输入框左侧手柄二次拖动精调 | 按住文字框左侧 `22 DIP` 手柄（物理中心 `885,500`）从 `(885,500)` 拖到 `(785,660)`：输入框 rect 由 `907,469` 变为 `807,629`，`dx=-100 dy=+160` 物理像素（`-50 +80 DIP`，与 200% 缩放一致）；拖动后焦点仍在 `NumberLabelEditor`，引线末端跟随到文字框左侧锚点；见 [home-number-leader-dragged.png](evidence/home-number-leader-dragged.png) | 通过 |
| 拖动后继续输入并提交 | 拖完自动聚焦输入框，粘贴「流程说明」后见 [home-number-leader-typed.png](evidence/home-number-leader-typed.png)；`Enter` 提交后 `NumberLabelEditor` 从 UIA 树消失（`editor_after_commit=False`），成图在拖动后的位置渲染红色文字「流程说明」+ 引线 + 圆点 | 通过 |
| 拉线阶段 Esc 只取消引线保留圆标 | 提交 #1 后清零状态再次点击序号工具：单击 `(600,600)` 落圆标 #2，移动到 `(820,660)` 形成引线，按 `Esc`：覆盖层仍打开（`overlay_after_esc_still_open=True`），输入框未出现（`editor_after_esc=not_in_tree`），圆标 #2 保留且没有残留引线；见 [home-number-leader-committed.png](evidence/home-number-leader-committed.png) | 通过 |
| 成图坐标与所见即所得 | 截图保存 `Screenshot_20270101_034116_485.png`（17,400 字节，800×500；日志 `annotations=2`），复制到 [home-number-leader-screenshot.png](evidence/home-number-leader-screenshot.png)：圆标 1 圆心在选区相对 `(200,120)`（对应点击 `(600,420)`，4K 200% 无偏移），圆标 2 在 `(200,300)`，文字框与引线终点在拖动后的目标位置；剪贴板 `clip_img=800x500`；预览小窗正常出现 | 通过 |
| 回归 | 序号+字关闭路径仍走原逻辑只打圆标（`AddNumber` 仅在 `_numberLabelEnabled` 时进入 `BeginNumberLeader`）；原二维/箭头/画笔/文字/马赛克代码未改动；`build.ps1 -Deploy -StopRunning -Run` 构建部署成功，进程响应正常 | 通过 |

> 本轮新增/更新测试脚本：`tests/home-feature-number-leader.ps1`（新流程全链路 + 拖动 + Esc）；同步更新 `tests/home-feature-number-preview.ps1` 以适配两步流程。新增证据：`home-number-leader-preview.png`、`home-number-leader-editing.png`、`home-number-leader-dragged.png`、`home-number-leader-typed.png`、`home-number-leader-committed.png`、`home-number-leader-screenshot.png`（均位于 `docs/evidence`）。版本保持 0.1.0，未修改 `E:\Projects\hub-smx`。

### 2.15 标注二次编辑 + 工具栏切换 Lucide 图标（2027-01-01）

本轮变更：① 新增选择工具下的标注二次编辑：`Annotation` 不再画完定死，继续绘制其他内容后仍可选中之前的标注进行移动、缩放 / 端点调整、改文字、删除、应用颜色与大小；② 工具栏 10 个工具改为纯图标（不再使用中文文字按钮，ToolTip 与 UIA Name 保留中文名和快捷键），图标取自开源 Lucide Icons v1.98.0（ISC，`square`/`circle`/`arrow-up-right`/`type` 含 Feather MIT 声明），原始 SVG 与 LICENSE 保存在 `docs/icons-source/lucide/`，声明同步写入 `THIRD-PARTY-NOTICES.md`；③ 工具顺序调整为「选择、矩形、椭圆、直线、箭头、画笔、文字、序号、高亮、马赛克」，高亮位于马赛克左侧。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 工具栏图标顺序与来源 | UIA 枚举 10 个工具 RadioButton：选择 / 矩形 / 椭圆 / 直线 / 箭头 / 画笔 / 文字 / 序号 / 高亮 / 马赛克，物理 rect 从 `416,832,76×68` 起步进 80（200% 下 38×34 DIP），高亮在 `1056,832`、马赛克在 `1136,832`；截图 [home-icons-toolbar.png](evidence/home-icons-toolbar.png) 显示矢量线条图标、选中箭头为蓝底白图标；图标全部来自 Lucide SVG 路径转换（无 AI 自绘） | 通过 |
| 画完别的内容后仍可回头选中编辑 | 在 4K 200% 选区 `(400,300,800×500)` 内依次画出矩形 / 椭圆 / 直线 / 箭头 / 画笔 / 高亮 / 文字 / 序号+文字 / 马赛克共 9 个标注（[home-edit-annotations-before.png](evidence/home-edit-annotations-before.png)）后，切回「选择」工具单击矩形内部选中并拖动 `(580,440)→(600,455)`：矩形整体右移 20、下移 15（[home-edit-rect-moved.png](evidence/home-edit-rect-moved.png)）；再拖动右下角手柄 `(700,515)→(740,545)` 放大（[home-edit-rect-resized.png](evidence/home-edit-rect-resized.png)） | 通过 |
| 选中标注应用颜色 / 大小 | 矩形选中状态下点击蓝色色块与「粗」：矩形由红色细线变为蓝色粗线；同一采样点 `(560,395)` 像素由 `#FF5A5A` 变为 `#57A9FF`，线宽由 6 变为 9 物理像素；见 [home-edit-rect-styled.png](evidence/home-edit-rect-styled.png) | 通过 |
| 双击文字二次编辑 + Esc 恢复 + 拖动移动 | 双击文字 `(820,455)` 打开 `TextEditor`（rect `754,429,440×74`）；改为「新文字」提交后成图更新（[home-edit-text-edited.png](evidence/home-edit-text-edited.png)）；再次双击并输入「放弃放弃」按 `Esc`：覆盖层保持打开，文字仍为「新文字」（[home-edit-text-cancelled.png](evidence/home-edit-text-cancelled.png)）；随后拖动文字主体 `(820,455)→(780,490)` 文字整体移动（[home-edit-text-moved.png](evidence/home-edit-text-moved.png)） | 通过 |
| 双击序号二次编辑 + 拖动文字框 | 双击序号圆标 `(560,720)` 打开 `NumberLabelBox`，UIA `NumberLabelEditor` 回显原值 `说明A`（rect `855,679,290×62`）；改为「改后备注」提交后更新（[home-edit-number-edited.png](evidence/home-edit-number-edited.png)）；拖动文字框 `(882,710)→(840,760)` 后文字框与引线终点一起移动到新位置并保持圈内（[home-edit-number-moved.png](evidence/home-edit-number-moved.png)） | 通过 |
| 直线 / 箭头端点与画笔缩放 | 箭头拖动终点手柄 `(1080,590)→(1080,630)` 箭头方向与长度随之改变（[home-edit-arrow-endpoint.png](evidence/home-edit-arrow-endpoint.png)）；直线拖动终点手柄 `(660,580)→(720,620)` 通过（[home-edit-line-endpoint.png](evidence/home-edit-line-endpoint.png)）；画笔选中后拖右下角手柄 `(600,650)→(660,680)` 笔迹按包围盒等比放大（[home-edit-pen-scaled.png](evidence/home-edit-pen-scaled.png)） | 通过 |
| 删除选中标注 | 选择椭圆并确认选中后按 `Delete`：椭圆消失并退出选中状态（[home-edit-ellipse-deleted.png](evidence/home-edit-ellipse-deleted.png)）；最终成图日志 `annotations=8`（原 9 个减去被删椭圆） | 通过 |
| 最终合成与回归 | `Enter` 导出 `Screenshot_20270101_035434_087.png`（20,206 字节，800×500，日志 `annotations=8`），复制到 [home-edit-final.png](evidence/home-edit-final.png)，全部编辑后的位置 / 改字 / 删除 / 颜色粗细均保留，选中框与手柄不进入成图；原有 `home-feature-number-leader.ps1` 回归通过（首次单击不弹框、第二次单击焦点 `NumberLabelEditor`、手柄拖动 `dx=-100 dy=160`、Esc 保留圆标、成图 `annotations=2`） | 通过 |

> 本轮新增测试脚本：`tests/home-toolbar-icons-check.ps1`（工具栏图标 / UIA 名称与顺序检查）、`tests/home-feature-annotation-edit.ps1`（9 种标注绘制 + 移动 / 缩放 / 改字 / 取消 / 拖动 / 端点 / 删除 / 最终成图全链路）。本轮部署产物：`CaptureSMX.dll` 492,032 字节 / SHA-256 `B9010BBE81C040FB20D650F0421E7E296179477406FBF0EAEC9292A9B79CD5E0`，`CaptureSMX.exe` 361,984 字节 / SHA-256 `BFABB259D7669DB3810684EDD77717562B978568B9DDD47A19FBDC2C1F7D8384`（未变）；版本保持 0.1.0，未修改 `E:\Projects\hub-smx`。

### 2.16 截图置顶贴图 + 工具栏与界面打磨（2027-01-01）

本轮变更：① 新增截图置顶贴图（Pin）：框选工具栏新增「置顶」按钮与 `Ctrl+Enter`，把当前选区（含标注）合成后直接生成无边框置顶窗口 `PinnedImageWindow`，支持多张共存、悬停工具条（复制 / 另存为 PNG / 锁定 / 关闭）、深色右键菜单（复制、另存为、锁定、不透明度预设、缩放预设、关闭）、拖动移动、8 方向等比缩放、滚轮光标锚点缩放、`Ctrl+滚轮` 不透明度、方向键微移、`Ctrl+0`/`+`/`-`、`Ctrl+C`/`Ctrl+S`、`Esc` / 双击关闭（锁定后禁双击）以及状态胶囊提示；② 框选工具栏整体收紧并重排：工具按钮 34→30 DIP 高、38→32 DIP 宽、图标 18→16 DIP，颜色与大小各自收进圆角胶囊分组，撤销 / 重做改为 Lucide 图标，工具栏相对选区水平居中；③ 马赛克图标从 `layout-grid` 换成更直观的 `grid-3x3` 3×3 网格；④ 图标源文件与 `THIRD-PARTY-NOTICES.md` 同步更新（新增 `grid-3x3`、`undo-2`、`redo-2`、`copy`、`save`、`lock`、`lock-open`、`x`）。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 新工具栏尺寸、顺序与视觉 | UIA 工具按钮 rect 由旧 `76×68` 变为 `64×60` 物理像素（200% 下 32×30 DIP），依次为选择 / 矩形 / 椭圆 / 直线 / 箭头 / 画笔 / 文字 / 序号 / 高亮 / 马赛克；颜色胶囊 8 个 `44×60`、大小胶囊 `60×56`；工具栏水平居中于选区下方；截图 [home-toolbar-polished.png](evidence/home-toolbar-polished.png) 显示紧凑图标工具栏、3×3 网格马赛克图标、图标化撤销 / 重做、分组颜色 / 大小与「取消 / 置顶 / 完成 Enter / ● 录屏」按钮 | 通过 |
| 置顶按钮生成 1:1 贴图 | 4K 200% 选区 `(400,300,800×500)` 画红色矩形 + 文字「置顶测试」后点击 `PinButton`：覆盖层关闭（`overlay_after_pin=False`），出现标题 `CaptureSMX 置顶` 窗口，UIA rect `372,272,856×556`（内容 800×500 + 四周 28px 阴影边距，与选区坐标精确重合）；日志 `Screenshot composed: annotations=2`、`Pin created: image=800x500 region=(400,300,800,500)`；见 [home-pin-initial.png](evidence/home-pin-initial.png) | 通过 |
| 悬停工具条 | 鼠标移入贴图后右上角出现 4 个按钮：`PinCopyButton` `954,324,52×52`、`PinSaveButton` `1006,324,52×52`、`PinLockButton` `1058,324,52×52`、`PinCloseButton` `1124,324,52×52`（26 DIP 方形，均在圆角内容内）；初始底部状态胶囊显示「已置顶 · 滚轮缩放 · 右键更多」；见 [home-pin-hover.png](evidence/home-pin-hover.png) | 通过 |
| 复制图片 | 点击工具栏复制按钮：剪贴板 `GetImage()` 得到 `800×500` 图像，状态胶囊变为「已复制到剪贴板 ✓」，日志 `Pin copy image: ok`；见 [home-pin-copied.png](evidence/home-pin-copied.png) | 通过 |
| 另存为 PNG | 按 `Ctrl+S` 打开另存为对话框并按 `Enter` 使用默认文件名：生成 `CaptureSMX_Pin_20270101_041803.png`（95,698 字节，800×500），状态「已另存为 PNG ✓」，日志 `Pin saved: ... (95698 bytes)`；测试文件验证后已清理 | 通过 |
| 锁定位置与尺寸 | 点击锁按钮后状态 `已锁定位置与尺寸`，拖动内容 `(620,470)→(720,520)` 窗口位移 `dx=0 dy=0`；解锁后再拖动 `dx=100 dy=50` 正常移动（见 [home-pin-moved.png](evidence/home-pin-moved.png)） | 通过 |
| 滚轮光标锚点缩放 | 光标位于贴图中心 `(cx,cy)` 滚轮 +1 档：窗口 rect `472,322,856×556 → 432,297,936×606`，内容 `800×500 → 880×550`（110%）；按光标相对位置换算的锚点误差 `0,0` 物理像素；状态/日志 `缩放 110%`；见 [home-pin-zoomed.png](evidence/home-pin-zoomed.png) | 通过 |
| Ctrl+滚轮不透明度 | `Ctrl` + 滚轮 -1 档：状态胶囊显示「不透明度 95%」，日志 `Pin opacity: 95%` | 通过 |
| 角落等比缩放 | 拖右下角手柄 `(sx,sy)→(sx-100,sy-60)`：窗口 rect `432,297,837×544`，内容 `781×488`，宽高比保持 `1.6`（原始 800×500），状态胶囊显示「缩放 98%」；见 [home-pin-resized.png](evidence/home-pin-resized.png) | 通过 |
| 右键菜单与子菜单 | 右键弹出深色圆角菜单（复制图片 Ctrl+C / 另存为 PNG Ctrl+S / 锁定位置与尺寸 / 不透明度 / 缩放 / 关闭贴图 Esc）；键盘 ↓×4 高亮「不透明度」并 → 展开预设子菜单，↓×2 选 80% 回车后状态「不透明度 80%」、日志 `Pin opacity: 80%`；`Esc` 关闭菜单时贴图仍保留；见 [home-pin-menu.png](evidence/home-pin-menu.png)、[home-pin-menu-highlight.png](evidence/home-pin-menu-highlight.png)、[home-pin-menu-sub.png](evidence/home-pin-menu-sub.png) | 通过 |
| 多张置顶 + Ctrl+Enter + Esc / 双击关闭 | 第一张贴图存在时再次 `--screenshot` 框选 `(1400,300,350×220)` 并按 `Ctrl+Enter` 创建第二张：置顶窗口数 `2`；新贴图自动聚焦，按 `Esc` 关闭最新一张，窗口数回到 `1`（剩余第一张 rect `432,297,837×544`）；双击第一张关闭，窗口数 `0`，日志两次 `Pin closed`；见 [home-pin-two.png](evidence/home-pin-two.png) | 通过 |
| 回归 | 新 UI 下 `tests/home-feature-number-leader.ps1` 通过（首次单击无输入框、第二次单击焦点 `NumberLabelEditor` rect `907,469,290×62`、拖动手柄 `dx=-100 dy=160`、拉线 Esc 保留圆标、成图 `annotations=2`）；`tests/home-feature-annotation-edit.ps1` 通过（矩形像素 `#FF5A5A→#57A9FF`、文字与序号二次编辑、成图 800×500 `annotations=8`） | 通过 |

> 本轮新增测试脚本：`tests/home-feature-pin.ps1`（置顶按钮 / 悬停工具条 / 复制 / 另存为 / 锁定 / 移动 / 滚轮缩放锚点 / Ctrl+滚轮不透明度 / 角落等比缩放 / 右键菜单与子菜单 / 多张贴图 / Ctrl+Enter / Esc / 双击关闭全链路）。本轮部署产物：`CaptureSMX.dll` 514,560 字节 / SHA-256 `81A8A2C39F5448579C21117282071D8041D5FD57219FD2530A8CCAA54E68DDF7`，`CaptureSMX.exe` 362,496 字节 / SHA-256 `F751FD27A96E67F9F885568E862613FD8EED456E3BCE1E31AEC99B90DB64B281`；版本保持 0.1.0，未修改 `E:\Projects\hub-smx`。

### 2.17 截图完成静默提示（2027-01-01）

本轮变更：截图（区域截图与全屏截图）保存完成后不再调用托盘 `ShowTip` / `ShowBalloonTip`，因此不再弹出右下角托盘气泡、也不触发系统提示音；保存失败仍使用错误对话框，剪贴板复制失败改为日志警告并把左下角预览提示改成「复制到剪贴板失败 · 单击重试」；录屏完成提示保持原逻辑不变。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 区域截图完成无托盘气泡 / 音效 | 运行 `tests/home-feature-number-leader.ps1` 完成 800×500 截图：日志依次为 `Screenshot composed` → `Screenshot saved` → `Screenshot clipboard copy OK` → `Preview window shown`，保存与预览之间不再出现 `TrayTip shown`；`preview_found=True`，剪贴板 `clip_img=800x500` | 通过 |
| 全屏截图路径代码检查 | `RunScreenshotFullAsync` 中删除托盘提示调用，保存/复制结果只写入日志并调用 `ShowScreenshotPreview(path, frame.Image, clip)`；失败仍弹出错误对话框 | 通过（代码路径；与区域截图共用静默预览函数） |

> 本轮部署产物：`CaptureSMX.dll` 514,560 字节 / SHA-256 `94EE65C506912E8915C12D856E80C98237C43837B1587FE85A63F9533A14EC37`，`CaptureSMX.exe` 362,496 字节 / SHA-256 `7D6C2A8C34D49B4B1A3791DBF660DD3D7E0CE59993B8184FE4B0FB5B22DDF3CF`；版本保持 0.1.0，未打 tag / 未建 Release。

### 2.18 右键取消截图、托盘交互与工具栏最终排版（2027-01-01）

本轮变更（当前测试机显示为 2560×1440、100%，工作区 2560×1400、任务栏高 40px）：① 框选覆盖层新增鼠标右键取消：任何阶段右键直接取消本次截图并关闭覆盖层；② 托盘图标左键单击直接开启区域截图，右键单击弹出托盘菜单；菜单显示后按当前屏幕 `WorkingArea` 回夹，始终位于任务栏上方；③ 工具栏重排：截屏模式下「● 录屏」移到第一行最后（红色圆点），第二行保留颜色 / 大小 / 取消 / 置顶 / 完成；置顶按钮改成 Lucide `pin` 图钉图标；完成按钮文字改为「完成」；选择工具改用 Lucide `grab` 抓手图标；④ `THIRD-PARTY-NOTICES.md` 与图标源文件更新（`grab`、`pin` 加入，移除 `mouse-pointer-2`）。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 截图模式工具栏布局 | 工具按钮 `520,817,32×30` 等；`SelectTool` 名称「选择」、Help「选择 / 移动（V）」；`RecordButton` rect `1024,817,57×30`、名称 `● 录屏`，与工具按钮同一行（Y 差 0）且在 `NumberLabelToggle` `950,817` 之后；`PinButton` rect `967,852,34×30`、名称「置顶」；`ScreenshotButton` rect `1004,852,46×30`、名称「完成」；`CancelButton` `923,852`；录屏按钮内采样到红色像素（`record_red_dot_found=True`）；见 [home-toolbar-final.png](evidence/home-toolbar-final.png) | 通过 |
| 录屏模式工具栏布局 | `RecordButton` 名称 `● 开始录屏 Enter`、rect `993,817,117×30`，仍在第一行末尾；`ScreenshotButton` 名称「截图」、rect `1003,852,46×30`；见 [home-toolbar-recordmode.png](evidence/home-toolbar-recordmode.png) | 通过 |
| 右键取消截图 | 截图模式框选并画矩形后右键 `(800,500)`：覆盖层关闭（`overlay_after_rightclick=False`），置顶窗口 0 个，截图目录 PNG 数量无变化（`screenshot_count_delta=0`）；日志 `Overlay cancelled by right click` → `Capture overlay cancelled` | 通过 |
| 右键取消录屏框选 | `--record` 进入录屏框选后右键：覆盖层关闭（`recordmode_overlay_after_rightclick=False`），日志同上 | 通过 |
| 置顶图钉按钮可用 | 截图模式点击 `PinButton` 生成置顶窗口，UIA rect `386,286,828×528`（当前 100% 下内容 800×500 + 四周 14px 阴影边距，与选区 `400,300` 精确重合），`Esc` 关闭后窗口消失；日志 `Pin created` / `Pin closed` | 通过 |
| 托盘菜单显示在任务栏上方 | 在测试进程用反射构造 `TrayService` 并把光标放到任务栏 `(2500,1420)`，调用 `ShowTrayMenu`：菜单 window rect `2339,1125,221×274`，`Bottom=1399 ≤ WorkingArea.Bottom=1400`、`Right=2560`，完整位于工作区内、任务栏上方；见 [home-tray-menu-position.png](evidence/home-tray-menu-position.png) | 通过 |
| 托盘左键直接截图 | `TrayService` 不再把 `ContextMenuStrip` 绑到 `NotifyIcon`；`_icon.MouseClick` 左键分支直接调用 `_command("screenshot")`，右键分支才调用 `ShowTrayMenu()`（当前环境的任务栏托盘图标未暴露为 UIA Button，未做托盘图标真实鼠标点击自动化，仅代码路径核对与进程正常托盘驻留） | 代码路径核对 |

> 本轮新增测试脚本：`tests/home-feature-toolbar-tray.ps1`（工具栏布局与红点像素采样、右键取消、置顶按钮、录屏模式工具栏）。本轮部署产物：`CaptureSMX.dll` 515,584 字节 / SHA-256 `D1D4B2F73B21D22DEBED3D409926F9E0D261ABBCDE235A94BC0BCBBAC4A193C5`，`CaptureSMX.exe` 362,496 字节 / SHA-256 `A89C75FEB30F7315DB792EC29B7AD3DBFACFC6769DB840469330BFE7963340CA`；版本保持 0.1.0，未打 tag / 未建 Release。

### 2.19 贴图不透明度 5%–100% + 新 Logo 接入（2027-01-01）

本轮变更：① 置顶贴图 `Ctrl+滚轮` 不透明度范围由 25%–100% 改为 **5%–100%**（仍为 5% 步进），右键菜单不透明度预设更新为 100% / 80% / 60% / 40% / 20% / 10% / 5%；② 重新设计 CaptureSMX 软件 Logo（旧标缩小后偏细偏窄、识别度低）：使用 Seedream 5.5 重新生成以 C 为主体、更粗更宽更饱满的粗体 C 标，黑底 + 奶白 + 亮蓝配色、透明圆角背景；已导出 `CaptureSMX/02-c-bold` 母版（1536×1536）、多尺寸 `logo-256/128/64/32.png` 与 `icon.ico`（16–256 共 10 档），旧版 `01-c-mark` 标记为 retired；更新 `manifest.json`、图库 `index.html`、`smx-logos/README.md`，并把 `capturesmx.png` / `capturesmx.ico` 同步到工程并重新构建部署。

| 测试 | 实际结果 | 结论 |
| --- | --- | --- |
| 贴图不透明度下限 5% | 置顶 800×500 贴图后按住 `Ctrl` 滚轮向下 25 档：状态胶囊显示「不透明度 5%」，继续向下仍保持 5%；日志出现 `Pin opacity: 5%`（`opacity_min_log=True`） | 通过 |
| 贴图不透明度上限 100% | 继续按住 `Ctrl` 滚轮向上 25 档：状态胶囊显示「不透明度 100%」，继续向上仍保持 100%；日志出现 `Pin opacity: 100%`（`opacity_max_log=True`）；`Esc` 关闭贴图正常 | 通过 |
| 新 Logo 透明圆角与导出 | `master.png`、`logo-256.png`、工程 `Assets\capturesmx.png` 均为 RGBA，四角 alpha 均为 0；`icon.ico` 215,133 字节（16/20/24/32/40/48/64/96/128/256）；从部署 exe 提取关联图标成功（32×32） | 通过 |
| 构建部署与新图标生效 | `build.ps1 -Deploy -StopRunning` 成功；部署产物 `CaptureSMX.dll` 525,312 字节 / SHA-256 `467AC6B6F7F053990EB6737549CA9810065D5FB84F94B36F455FE56E8151C7D4`，`CaptureSMX.exe` 368,128 字节 / SHA-256 `F1F240B0EFC281B116690C25829B0B71BC9116437FE424211BD1521883B1ED39`；版本保持 0.1.0，未打 tag / 未建 Release | 通过 |

> 本轮新增测试脚本：`tests/home-feature-pin-opacity.ps1`。新 Logo 源文件归档在 `E:\Projects\smx-logos\CaptureSMX\02-c-bold\`（`master.png`、`icon.ico`、`logo-256/128/64/32.png`），旧版 `01-c-mark` 保留作历史档案。

## 3. 尚未解决的问题 / 限制

1. **硬件编码取决于机器环境**：SMX-家用上 `HardwareAccelerationEnabled=true` 准备阶段返回 `0xC00D6D60`，CaptureSMX 自动回退到 Windows 自带软件 H.264 编码器并记录 HRESULT；公司机 WFHZY08 上同一版本二进制同样参数准备结果为 `hardware=True, fallback=False`，已实测硬件路径成功（含统一框选版 `800×450@30` 连续 6 秒与 `592×364@30` 1.4 秒均硬件编码完成）。若目标机硬件编码不可用，则只能走软件编码。
2. **4K 全屏软件编码性能有限**：在 SMX-家用上，软件编码 `3840×2400@30` 只能约 25 fps 消化帧，最初版本曾导致 20.1 s 实际录制只生成 15.3 s 成片。现已加入高像素率自动降帧（4K 30/60 设置自动按 15 FPS 录制，并在托盘提示 + 日志说明），实测 4K 15 FPS 时长与墙钟一致；但本机无法实现 4K 30/60 的实时软件编码。`1280×720@30/60` 实测可实时、时长完整。
3. **音频缓冲与尾部静音**：WASAPI loopback / 麦克风在启动和停止时存在约数百毫秒到 1 秒的缓冲差异，最终实现会在停止时用静音把 AAC 音轨补齐到与视频时间轴一致（日志 `Audio tail padded with silence` 只在首块和每 25 块记录一次）。系统声音与麦克风都能录到并混音，但未做逐帧 A/V 同步仪级别校准，也暂不支持单独调节系统声音 / 麦克风增益。桌面静音时已修复为异步静音节流，不再拖慢视频取样；但系统声音中途停止/恢复时，loopback 的 ~100 ms 缓冲仍可能带来轻微延迟，未做逐帧补偿。
4. **标注能力边界**：已支持矩形、椭圆、直线、箭头、画笔、高亮笔、多行文字、自动序号（可附右侧文字，编号+文字作为同一标注）、马赛克，8 种预设颜色与细 / 中 / 粗三档大小，以及选择工具下的二次选中、移动、8 手柄缩放、直线 / 箭头端点调整、文字与序号二次编辑、删除、对选中标注应用颜色与大小；暂不支持自定义任意颜色、马赛克块大小调节、标注旋转、多选与层级调整。
5. **截图抓屏方式**：截图使用 GDI `CopyFromScreen` 冻结屏幕；对 DRM 保护视频或某些独占全屏 / 硬件覆盖层内容可能抓到黑屏（录屏的 WGC 路径对硬件覆盖层更友好）。
6. **多显示器 / 混合缩放**：WFHZY08 实测了 3 显示器、100% 缩放、虚拟桌面 `(0,-715,6400,4320)` 的覆盖层与区域截图（全局选区含负 Y 偏移换算正确），2K 主屏截图 / 录屏通过。不同 DPI 缩放的混合场景（例如 4K 200% + 1080p 100%）仍未做实机验证；单显示器 4K 200% 与 100% 已实测。
7. **录制范围与交互**：从录屏入口（`Alt+Shift+R` / `--record` / 托盘区域录屏）框选时，选区限制在起始鼠标所在的单个显示器内；从截图入口跨显示器框选后再点「● 录屏」时，会按选区中心所在显示器自动裁剪区域并在日志记录（`Record selection clipped to monitor`）。选区支持拖动、8 手柄缩放；录屏已支持暂停 / 继续（暂停时间不计入成片时间轴，暂停期间不捕获音频），但不支持分段导出、录制中修改选区或恢复后单独生成多段文件。录制气泡固定显示在主显示器右下角（任务栏托盘上方），跨多显示器时不会跟随录制所在显示器移动。
8. **托盘菜单交互**：托盘 `NotifyIcon` 已创建并成功显示成功 / 错误气泡提示；托盘菜单项与快捷键 / CLI 共用同一处理函数，但本次自动化未逐项用鼠标点击托盘菜单（Windows 11 默认把新托盘图标收入折叠区），因此托盘菜单点击本身未像设置窗口 / 覆盖层那样做 UIA 逐项实测。
9. **签名与 SmartScreen**：exe 未做代码签名，首次运行可能出现 SmartScreen 提示。
10. **未做发版动作**：按约定，未改版本号、未打 tag、未创建 GitHub Release、未 push。
11. **悬浮预览边界**：录屏预览现在会抽取首段画面生成缩略图并显示时长 / 大小信息；小窗固定显示在主显示器工作区左下角，宽度固定 324 DIP、高度自适应；拖拽数据为 `FileDrop` 文件列表 + 路径文本 + `Preferred DropEffect=Copy`，截图额外附带 `Bitmap` 图像格式；正常拖拽复制，拖拽途中按 Shift 可让 Explorer 等支持的目标执行移动，但目标程序是否接收 / 是否支持 Shift 移动取决于目标自身（QQ、微信等聊天窗口通常只接收复制，不会接受移动）。移动后原文件不存在时，预览再拖拽会提示文件已移动；没有历史列表、多选预览或批量拖拽；小窗 15 秒自动收起，鼠标移入或拖拽中暂停，设置里可关闭。
12. **序号引线/文字框交互边界**：序号附带文字是「单击圆标 → 移动鼠标拉引线 → 再单击进入输入」；文字框在输入阶段可按住左侧 `⋮⋮` 手柄在当前选区内拖动精调；提交后可用选择工具单击选中序号，整体拖动圆标或直接拖动文字框（引线终点随文字框移动并限制在选区内），双击圆标 / 文字可再次编辑（`Esc` 恢复原文字，清空文字提交只保留圆标）；文字框宽度随内容自动变宽，过长时在框内横向滚动，不自动换行。
13. **置顶贴图边界**：贴图窗口始终置顶（不提供取消置顶），只存在于当前进程内，关闭即释放，不自动保存到历史；不透明度 / 缩放为单次会话内有效，不持久化；初始尺寸与位置按创建时覆盖层 DPI 换算并用 `SetWindowPos` 对齐选区，混合 DPI 多显示器之间移动时仍按创建时 DPI 计算鼠标位移与边界，未做实机验证；贴图内容为合成后的静态位图（不随原窗口变化）；锁定状态禁用拖动 / 缩放 / 方向键移动 / 双击关闭，但仍可通过 `Esc`、右键菜单或悬浮关闭按钮关闭；选区很小（内容宽 < 118 DIP）时悬浮工具条自动隐藏另存为与锁定按钮，仅保留复制 / 关闭，完整功能仍可从右键菜单使用。

## 4. 证据文件索引（docs/evidence）

| 文件 | 内容 |
| --- | --- |
| `settings-window.png` | 设置窗口完整布局（4K 200%） |
| `overlay-selection.png` | 区域选择、尺寸标签、手柄、标注工具栏 |
| `overlay-annotated.png` | 6 种标注 + 中文文字的覆盖层截图 |
| `screenshot-region-800x500.png` | 最终区域截图（800×500，含矩形） |
| `screenshot-annotated-1000x600.png` | 6 种标注导出的 PNG（1000×600） |
| `screenshot-fullscreen-3840x2400.png` | 鼠标所在屏幕的全屏截图 PNG |
| `recording-1280x720-30fps-sysaudio.mp4` | 720p30 + 系统声音成片 |
| `recording-1280x720-60fps-cursor-on.mp4` | 720p60 + 系统声音 + 鼠标指针成片 |
| `recording-3840x2400-15fps-auto-downshift.mp4` | 4K 全屏、设置 30 FPS 自动降为 15 FPS 成片 |
| `recording-frame-cursor-on.png` | 60fps 成片抽帧（鼠标指针可见） |
| `recording-frame-cursor-off.png` | 关闭指针后的成片抽帧（鼠标指针不可见） |
| `recording-bar-excluded-topcrop.png` | 4K 全屏成片顶部裁剪（录制控制条未进入画面） |
| `company-wfhzy08-2k-region.png` | 公司机 WFHZY08 2K 100% 区域截图（1000×600，含矩形标注，旧版） |
| `company-wfhzy08-2k-unified.png` | 公司机 WFHZY08 2K 100% 统一框选界面：800×500 选区 + 双行标注工具栏 |
| `company-wfhzy08-2k-screenshot-800x500.png` | 公司机 WFHZY08 2K 100% 带标注导出 PNG：矩形 / 直线 / 箭头 / 高亮 / 序号 1、2 / 中文文字，共 7 个标注 |
| `company-wfhzy08-2k-recording-800x450.mp4` | 公司机 WFHZY08 统一录屏入口 800×450@30 硬件编码 6.0 s 成片（H.264 + AAC 系统声音） |
| `company-wfhzy08-2k-recording-frame.png` | 上述成片第 2 秒抽帧（无录制控制条 / 选区边框） |
| `home-4k200-unified.png` | 家用 4K 200% 源码同步后统一框选界面：800×500 选区 + 完整双行工具栏 |
| `home-4k200-screenshot-800x500.png` | 家用 4K 200% 带标注导出 PNG：矩形 / 直线 / 箭头 / 高亮 / 序号 1、2 / 中文文字，共 7 个标注 |
| `home-4k200-recording-800x450.mp4` | 家用 4K 200% 统一录屏入口 800×450@30 软件回退 6.4 s 成片（H.264 + AAC 系统声音） |
| `home-4k200-recording-frame.png` | 上述家用成片第 2 秒抽帧（无录制控制条 / 选区边框） |
| `home-number-label-editing.png` | 序号+文字：点击序号后在编号右侧弹出文字输入框（正在输入「流程说明」） |
| `home-number-label-overlay.png` | 序号+文字：1 流程说明、2 第二步、3 仅编号，工具栏右侧「序号+字」开关 |
| `home-number-label-screenshot.png` | 序号+文字导出的 800×500 PNG（3 个编号，其中 2 个带右侧文字） |
| `home-countdown-overlay.png` | 点击「● 录屏」后覆盖层保留选区边框与「录制倒计时 3 秒 · 800 × 450 · Esc 取消」徽标 |
| `home-feature-recording.mp4` | 新版点击录制 / 停止按钮生成的 800×450@30 6.0 s 成片（无范围框 / 控制条） |
| `home-feature-recording-frame.png` | 上述成片第 2 秒抽帧（无蓝色范围框、无录制条） |
| `home-preview-screenshot.png` | 截图保存后左下角悬浮预览小窗（带标注缩略图 + 尺寸徽标 + 单击复制提示） |
| `home-preview-video.png` | 录屏保存后左下角悬浮预览小窗（MP4 卡片 + 00:06 时长 + 拖拽 / 双击提示） |
| `home-settings-options.png` | 设置窗口新增「序号附带文字」「完成后悬浮预览」开关 |
| `overlay-unified-screenshot-mode.png` | 统一框选界面：截图入口（`完成 Enter` + `● 录屏` + 双行标注工具栏） |
| `overlay-unified-record-mode.png` | 统一框选界面：录屏入口（`截图` + `● 开始录屏 Enter`） |
| `overlay-unified-annot-rect.png` | 矩形标注绘制中 |
| `overlay-unified-annotations.png` | 矩形 + 箭头 + 高亮笔 + 序号 1/2 + 文字标注 |
| `overlay-unified-text-multiline.png` | 多行中文 / 英文文字标注 |
| `overlay-unified-undo.png` / `overlay-unified-redo.png` | 撤销 / 重做文字标注 |
| `overlay-unified-hotkey.png` | `Alt+Shift+S` 热键打开的框选界面 |
| `screenshot-unified-1000x600.png` | 统一界面导出的 1000×600 PNG（6 个标注） |
| `screenshot-unified-moved-1000x600.png` | 移动选区后导出的 1000×600 PNG（多行中文文字随选区移动） |
| `recording-unified-1000x600.mp4` | 从截图入口点击 `● 录屏` 生成的成片（H.264 1000×600 30fps + AAC，约 6.9 s 录制） |
| `recording-unified-frame.png` | 上述成片第 2.5 秒抽帧（画面区域与桌面一致，无工具栏 / 选区框） |
| `home-bubble-visual-recording.png` | 录制气泡录制态：红点 REC、00:01、暂停按钮、红色「终止」（仅视觉验证时临时关闭 WDA 排除捕获） |
| `home-bubble-visual-paused.png` | 录制气泡暂停态：琥珀色「已暂停」、冻结计时、播放图标（继续）与红色「终止」 |
| `home-bubble-exclude.mp4` / `home-bubble-exclude-frame.png` | 包含气泡位置的区域录屏成片及抽帧：气泡与范围框均未进入画面 |
| `home-feature-bubble-pause.mp4` / `-frame.png` | 静音桌面下暂停 2.6 s 的成片（活动 4.6 s，成片 4.65 s）及抽帧 |
| `home-feature-bubble-pause-tone.mp4` / `-frame.png` | 播放 tone 时暂停 2.6 s 的成片（活动 4.4 s，成片 4.47 s，含系统声音）及抽帧 |
| `home-preview-video-thumb.png` / `home-preview-video-thumb-screen.png` | 录屏预览小窗：真实视频缩略图 + 时长徽标 + 拖拽提示 + 播放小图标 + 底栏 |
| `home-preview-screenshot-new.png` | 新版自适应高度预览小窗：截图缩略图、尺寸徽标、关闭按钮、拖拽提示与底栏均不越界 |
| `home-number-leader-preview.png` | 序号新流程：第一次单击落圆标后，鼠标移动时的红色引线与末端圆点预览（尚无文字框） |
| `home-number-leader-editing.png` | 第二次左键确定引线终点后，文字输入框出现在锚点处（带左侧拖动手柄） |
| `home-number-leader-dragged.png` | 按住文字框左侧手柄二次拖动精调位置，引线终点跟随移动后的文字框 |
| `home-number-leader-typed.png` | 拖动后自动继续输入文字「流程说明」 |
| `home-number-leader-committed.png` | 提交后的序号引线文字 + 第二个序号圆标（拉线按 Esc 仅取消引线并保留圆标） |
| `home-number-leader-screenshot.png` | 最终成图 800×500：圆标 + 引线 + 末端圆点 + 拖动后位置的文字框，坐标与 4K 200% 操作一致 |
| `home-icons-toolbar.png` | 新版 Lucide 图标工具栏：选择 / 矩形 / 椭圆 / 直线 / 箭头 / 画笔 / 文字 / 序号 / 高亮 / 马赛克（高亮在马赛克左侧） |
| `home-edit-annotations-before.png` | 画完 9 种标注后的覆盖层（矩形 / 椭圆 / 直线 / 箭头 / 画笔 / 高亮 / 文字 / 序号+文字 / 马赛克） |
| `home-edit-rect-moved.png` / `home-edit-rect-resized.png` | 选择工具单击选中旧矩形并拖动移动、拖右下角手柄放大（带虚线选中框与 8 手柄） |
| `home-edit-rect-styled.png` | 选中矩形后点击蓝色与「粗」：矩形变蓝加粗 |
| `home-edit-text-edited.png` / `home-edit-text-cancelled.png` / `home-edit-text-moved.png` | 双击文字改为「新文字」；再次编辑输入后按 Esc 保持「新文字」；拖动文字主体移动 |
| `home-edit-number-edited.png` / `home-edit-number-moved.png` | 双击序号改为「改后备注」；拖动文字框移动并带动引线终点 |
| `home-edit-arrow-endpoint.png` / `home-edit-line-endpoint.png` / `home-edit-pen-scaled.png` | 箭头 / 直线拖动端点手柄；画笔拖手柄缩放笔迹 |
| `home-edit-ellipse-deleted.png` | 选中椭圆按 Delete 后消失并退出选中 |
| `home-edit-final.png` | 本轮二次编辑后的最终 800×500 成图（8 个标注，无选中框 / 手柄） |
| `home-toolbar-polished.png` | 打磨后的紧凑居中双行工具栏：30 DIP 图标按钮、3×3 网格马赛克、图标化撤销 / 重做、颜色 / 大小胶囊分组、置顶按钮 |
| `home-pin-initial.png` | 点击「置顶」后生成的贴图窗口：与选区 1:1 重合、圆角阴影、底部「已置顶 · 滚轮缩放 · 右键更多」胶囊 |
| `home-pin-hover.png` | 鼠标移入贴图后右上角悬浮工具条（复制 / 另存为 / 锁定 / 关闭） |
| `home-pin-copied.png` | 点击复制后状态胶囊「已复制到剪贴板 ✓」 |
| `home-pin-moved.png` | 拖动贴图主体移动 `dx=100 dy=50` 后的位置 |
| `home-pin-zoomed.png` | 滚轮以光标为锚点放大到 110%（内容 880×550） |
| `home-pin-resized.png` | 拖右下角手柄等比缩小到 98%（内容 781×488，宽高比 1.6） |
| `home-pin-menu.png` / `home-pin-menu-highlight.png` / `home-pin-menu-sub.png` | 深色圆角右键菜单、键盘高亮「不透明度」、展开不透明度预设子菜单 |
| `home-pin-two.png` | 两张置顶贴图共存（小贴图 350×220 + 大贴图 80% 不透明度） |
| `home-toolbar-final.png` | 最终版截屏工具栏：第一行抓手选择图标…「序号+字」、带红点的「● 录屏」；第二行颜色 / 大小胶囊、取消、图钉置顶、完成 |
| `home-toolbar-recordmode.png` | 录屏入口工具栏：第一行末尾蓝底红点「● 开始录屏 Enter」，第二行保留取消、图钉置顶、截图 |
| `home-tray-menu-position.png` | 托盘右键菜单完整显示在任务栏上方（菜单 bottom 1399，工作区 bottom 1400） |

---

## 2.20 版本 0.0.1：应用更新（断点续传）、开机自启与智能悬停框选

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 版本号统一 | `CaptureSMX.csproj` 的 Version/AssemblyVersion/FileVersion 更新为 `0.0.1` / `0.0.1.0`；`CaptureSMX.exe` 文件版本读取为 `0.0.1.0`；设置页标题显示 `v0.0.1`；启动日志 `CaptureSMX 0.0.1 started` | 通过 |
| 启动自动检查更新 | 模拟 Releases 接口（`tests/mock-update-server.ps1`，`CAPTURESMX_UPDATE_URL=http://127.0.0.1:18765/releases`）返回 `v0.0.2`：启动日志 `Startup update check: success=True latest=0.0.2 available=True`；真实 GitHub 仓库无更新时显示 `latest=0.0.1 available=False`；设置卡片显示「发现新版本 v0.0.2」「下载 12 次」「共 1 个历史版本可查看」「下载更新」 | 通过 |
| 更新内容窗口 | 点击「更新内容」打开 HubSMX 风格版本窗口：左侧 `v0.0.2` 列表、右侧「最新版本 v0.0.2 / 发布日期 2027-01-01 · stable 渠道 · 当前版本 v0.0.1」、更新说明、下载 / 复制链接 / 打开在线更新内容 / 关闭；复制链接后剪贴板为 `http://127.0.0.1:18765/releases/v0.0.2`；`Esc` 关闭；证据 `docs/evidence/home-update-dialog.png` | 通过 |
| 下载中取消并继续（同进程） | 点击「下载更新」：卡片显示「正在下载 v0.0.2 · 21%」「取消下载」，`.part` 已有 524,288 字节；点击「取消下载」后显示「下载已暂停 · 已下载 22%」「继续下载」，`.part` 保留 622,592 字节；再次点击「继续下载」后服务端日志出现 `GET /asset Range=bytes=622592- -> 206 start=622592`，进度从 37% 继续，最终 `zip_size=2810577`、SHA256 与源文件一致、`.part` 已清理，按钮变为「安装更新」；证据 `home-update-paused.png`、`home-update-settings.png` | 通过 |
| 取消后关闭重启再继续 | 下载 393,216 字节后取消并结束进程；重新启动后设置卡片显示「下载已暂停 · 已下载 14%」「继续下载」；点击「更新内容 → 下载」后服务端日志 `GET /asset Range=bytes=393216- -> 206 start=393216`，断点续传完成并校验通过（2810577 字节 / SHA256 一致） | 通过 |
| 更新包解压与安装脚本 | 通过程序集调用 `ExtractDownloadedAsync` 解压到 `staging-v0.0.2`，找到 `CaptureSMX.exe` 与 payload；在临时目标目录测试 `LaunchInstaller`：生成 `apply-update.ps1`，进程退出后脚本通过 robocopy 成功复制全部文件（`robocopy exit=1`），未改动真实安装目录 | 通过 |
| 开机自启同步 | 设置窗口 `AutoStartToggle` 从 On 关掉并保存：`settings.json` AutoStart=False，`HKCU\...\Run\CaptureSMX` 值已删除；重新打开设置显示 Off，打开保存后注册表值恢复为 `"E:\Program Files\CaptureSMX\CaptureSMX.exe"`、AutoStart=True；托盘命令 `--toggle-autostart` 连续两次切换均同步配置与注册表 | 通过 |
| 智能悬停识别按钮 / 窗口 | 运行记事本并打开框选覆盖层：鼠标移到「最小化」按钮自动高亮该按钮，日志 `Smart hover detected: [按钮 · 最小化] rect=(1504,580,47,30)`，标签显示「按钮 · 最小化 47 × 30」；单击一次选中该框并按 Enter，保存的截图尺寸精确为 `47×30`；移入记事本空白区识别为「窗口 · 无标题 - 记事本 1604×450」；证据 `docs/evidence/home-smart-hover.png` | 通过 |
| 手动拖拽不受影响 | 带悬停识别时在记事本内按住鼠标拖动 `300×150` 再松开：自动取消悬停候选并转为自由框选，保存截图尺寸 `300×150` | 通过 |

---

## 2.21 任务栏图标点击、最近截图栏按需展开与悬浮编辑窗口

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 左键任务栏图标 | 实际物理鼠标左键点击任务栏 CaptureSMX 四色 C 图标：日志 `Tray icon clicked: Left` → `Capture overlay ready`，截图覆盖层正常打开；`Esc` 取消后无 ERROR/WARN、进程保持运行。托盘点击命令改为 `Dispatcher.BeginInvoke` 异步派发，不在 NotifyIcon 回调内直接打开模态窗口，并增加点击与异常日志 | 通过 |
| 最近截图栏默认隐藏 | 启动后仅存在托盘进程，无 `CaptureSMX 最近截图` 窗口；左键截图并取消后仍不自动弹出 | 通过 |
| 右键任务栏图标展开最近截图栏 | 实际右键点击任务栏图标：日志 `Tray icon clicked: Right` → `Recent screenshot dock expanded from tray`，底部出现「最近截图」栏（12 张缩略图），同时托盘菜单在任务栏上方展开；证据 `docs/evidence/home-tray-right-dock.png` | 通过 |
| 收起最近截图栏 | 点击栏头「最近截图」按钮后窗口隐藏（日志 `Recent screenshot dock hidden`）；之后左键截图、取消，栏保持隐藏；再次右键任务栏图标重新展开。展开状态下左键截图会临时隐藏，取消后恢复展开 | 通过 |
| 悬浮编辑窗口 | 在最近截图栏悬停第一张缩略图点击铅笔：打开 `CaptureSMX 截图` 窗口，窗口尺寸 `763×664`（位于 `898,368`），并非全屏；图片 `735×516` 居中显示，图片下方为双行标注工具栏，周围桌面保持可见；日志 `Capture overlay ready: mode=Screenshot virtual=(898,368,763,664) windowDip=763.0x664.0`；证据 `docs/evidence/home-float-edit.png` | 通过 |
| 悬浮窗口拖动 | 在悬浮编辑窗口左上空白处按住拖动 `(+60,+40)`：窗口位置从 `898,368` 变为 `958,408`，尺寸保持不变 | 通过 |
| 悬浮窗口保存 | 直接按 `Enter` 保存：日志 `Screenshot composed (edit): image=(735,516) displayScale=1.00 annotations=1` → `Screenshot re-edited ... (735x516, annotations=1)`；保存 PNG 尺寸仍为 `735×516`，原有 1 个可编辑标注完整保留，编辑窗口关闭后最近截图栏恢复显示 | 通过 |

---

## 2.22 最近栏收录录屏、预览小窗常驻、倒计时可配置与最近栏向右展开

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 录屏进入最近截图栏 | 录屏保存后日志 `Recording saved UI: path=...Recording_20270101_224754_827.mp4` → `Recent screenshot added: ...Recording_20270101_224754_827.mp4`，`recent-screenshots.json` 共 12 项且录屏排在首位；右键任务栏图标展开的栏标题为「最近截图 · 录屏」，第 1 项为录屏占位并显示播放角标 | 通过 |
| 录屏缩略图抽帧 | `MediaPlayer` 抽帧后覆盖到占位之上（Image 必须在占位之后加入 Grid，否则被不透明占位遮住）；展开后第 1 项显示录屏首帧画面 + 左下角播放角标；日志 `Video thumb queued` → `Video thumb MediaOpened, player=True` | 通过 |
| 录屏悬停放大预览 | 鼠标移到录屏缩略图上，上方弹出放大预览（360×240 画面），底部标注 `Recording_20270101_224754_827.mp4 · 录屏`；缩略图右上角出现「▶ 打开播放」「× 删除到回收站」按钮；证据 `docs/evidence/tmp-hover.png` | 通过 |
| 悬浮预览小窗常驻 | `CaptureSMX.exe --screenshot-full` 后等待 19 秒截屏检查：左下角预览小窗（缩略图 + `Screenshot_20270101_225342_328.png` + 「单击可再次复制图片」）仍在显示，无自动收起定时器；右上角 `×` 点击后关闭；证据 `docs/evidence/tmp-preview-19s.png` | 通过 |
| 录屏倒计时默认 1 秒 | 设置默认 `RecordCountdownSeconds=1`：全屏录屏日志 `Countdown started: ... seconds=1` → 约 1 秒后 `Recording UI active`；框选覆盖层内点录屏日志 `Recording countdown started in overlay: seconds=1` → 1 秒后 `Recording countdown completed in overlay` → `Recording UI active: region=(700,500,300,200)` | 通过 |
| 倒计时可配置（3 秒 / 关闭） | `settings.json` 改 `RecordCountdownSeconds=3` 后全屏录屏日志 `Countdown started: ... seconds=3`（22:54:35.255 开始 → 22:54:38.786 进入录制）；改 `0` 时日志 `Recording countdown disabled in settings; starting immediately`，无倒计时直接录制；测完已改回默认 1 | 通过 |
| 设置窗口倒计时选项 | `--settings` 打开的窗口「录屏」卡片新增一行「录屏倒计时」，下拉框默认显示「1 秒」，提示「默认 1 秒；关闭后选好区域立即开始录屏」；选项为 关闭 / 1 秒 / 2 秒 / 3 秒；证据 `docs/evidence/tmp-settings.png` | 通过 |
| 最近栏向右展开（右边缘生长、左边缘固定） | 满 12 项时窗口 rect `L=734 W=1092`（正好是 2560 宽居中位置）；临时把 `recent-screenshots.json` 减到 6 项并重启后 rect `L=737 W=642`，左边缘保持不动、宽度缩小，而不是重新居中到 959；测完已还原 12 项 | 通过 |

---

## 2.23 托盘菜单改为向右展开

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 右键任务栏图标菜单朝右展开 | `TrayMenu.ClampAboveTaskbar` 改为以鼠标（任务栏图标）X 为左锚点：`x = cursor.X`，超出工作区右边界才整体左移，Y 仍夹在工作区底边（任务栏上沿）之上。实际右键任务栏图标（图标 x=2077）后枚举窗口：菜单 `L=2077 T=924 R=2377 B=1400 W=300`，左边缘正好在图标处、向右展开 300px，不再像之前那样 `L=1777 R=2077` 压在图标左侧；底边仍为 1400（工作区底边 / 任务栏上方）；证据 `docs/evidence/tmp-menu-right.png` | 通过 |

---

## 2.24 最近栏横向滑动、右键缩略图菜单与去掉标题文字

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 去掉左侧标题文字 | `RecentScreenshotsWindow.xaml` 去掉「最近截图 · 录屏」`TextBlock`，栏头只保留 Lucide 图库图标 + 数量徽标（12）；点击图标仍可收起；证据 `docs/evidence/tmp-dock-a.png` | 通过 |
| 一屏显示上限与宽度 | `ThumbsScroll`（`MaxWidth=592` = 8 × 74）封顶，12 项时窗口 rect `L=927 T=1310 R=1633 B=1388 W=706`（`(2560-706)/2=927`，满一屏时居中）；左锚定右展开逻辑仍生效 | 通过 |
| 滚轮左右滑动 | 在栏上滚动鼠标滚轮（3 格 × -120）：可见缩略图从最新 8 项切换为更早的 8 项（录屏 `Recording_20270101_224754_827.mp4` 等进入视野并触发悬停放大预览）；证据 `docs/evidence/tmp-dock-c0.png`（滚动前）与 `tmp-dock-c1.png`（滚动后） | 通过 |
| 右键截图缩略图菜单 | 右键第一张截图缩略图：弹出深灰圆角菜单（细线图标 + 左对齐白字 + 细分隔线），项为 打开 / 编辑标注 / 打开所在文件夹 / 复制图片 / 复制文件路径 / 删除到回收站（红色）；日志 `Recent thumb context menu opened: ...Screenshot_20270101_230504_112.png`；证据 `docs/evidence/tmp-thumbmenu.png` | 通过 |
| 打开所在文件夹 | 点击菜单「打开所在文件夹」：日志 `Recent item revealed in folder: C:\Users\SunmanXU\Pictures\CaptureSMX\Screenshots\Screenshot_20270101_230504_112.png`，资源管理器新窗口 `Screenshots - 文件资源管理器` 打开并选中该文件 | 通过 |
| 右键录屏缩略图菜单 | 右键录屏缩略图：菜单项为 打开播放 / 打开所在文件夹 / 复制文件路径 / 删除到回收站；日志 `Recent thumb context menu opened: ...Recording_20270101_225458_128.mp4`；证据 `docs/evidence/tmp-thumbmenu2.png` | 通过 |
| 菜单打开时点击外部不误关最近栏 | 菜单打开期间低层鼠标钩子跳过收起最近栏，仅由 WPF 菜单自身关闭；`Esc` 关闭菜单后最近栏仍保持展开（证据 `docs/evidence/tmp-dock-final.png`）；菜单关闭后点击外部仍照旧收起最近栏 | 通过 |

---

## 2.25 最近栏去掉左侧大按钮，改为右上角悬停显示的小红叉关闭

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 去掉左侧大按钮 | `RecentScreenshotsWindow.xaml` 删除 `HeaderButton`（图库图标 + 数量徽标）与 `HeaderDivider`、不再使用的 `HeaderBtn`/`HeaderIcon` 样式和 `IconGallery` 几何、相关 `CountText`/`HeaderDivider` 代码；缩略图直接贴左排列，12 项时窗口 rect `L=966 T=1310 R=1594 B=1388 W=628`（`(2560-628)/2=966`，仍是满一屏居中基准）；证据 `docs/evidence/tmp-dock-idle.png` | 通过 |
| 小红叉仅鼠标靠近时显示 | 新增 `CloseButton`（`DockCloseBtn` 样式：18×18 深色圆形 + 红色细线 ✕ `#F07178`，悬停变红底白 ✕），贴右上角，`DataTrigger` 绑定 `Window.IsMouseOver=False` 时 `Collapsed`。实测鼠标不在最近栏上时截屏看不到 ✕（`tmp-dock-idle.png`），鼠标移入后右上角出现红色 ✕（`tmp-x-a.png`），1.5 秒后仍在（`tmp-x-b.png`） | 通过 |
| 点击小红叉收起 | 鼠标移到 ✕ 位置（1583,1322）点击：日志 `Recent screenshot dock hidden`，最近栏收起、无报错 | 通过 |

---

## 2.26 二次编辑后缩略图刷新、悬停只留底部白边、删除源文件与缓存占用统计

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 二次编辑保存后缩略图刷新 | 之前 `LoadBitmap` 用 `BitmapImage.UriSource` 会命中 WPF 按 URI 的旧图缓存；改为 `File.ReadAllBytes` + `MemoryStream` 解码（`BitmapCacheOption.OnLoad`，不再用 `IgnoreImageCache` + Stream 的组合，那样会报 `Value cannot be null (Parameter 'key')`）。实测：全屏截图进最近栏（1 项）→ 悬停点铅笔进入悬浮编辑 → 按 `R` 画一个红色矩形 → `Enter` 保存，日志 `Screenshot composed (edit): image=(2560,1440) displayScale=0.84 annotations=1` → `Screenshot re-edited ...` → `Recent screenshot added ...`；保存后的 PNG 中能看到红色矩形，最近栏缩略图同步显示该红色矩形（`docs/evidence/tmp-after-edit2.png`，对比编辑前 `tmp-hover-off.png`）；修复中途出现的 `加载最近截图缩略图失败: Value cannot be null. (Parameter 'key')` 已消失 | 通过 |
| 悬停高亮只保留底部白边 | `BuildThumb` 去掉 `hoverBorderBrush`（#57A9FF 四周蓝边），改为在缩略图底部叠一条 2px 白色圆角下划线（Margin 4,0,4,0）；MouseEnter 时 `border.BorderBrush = Transparent` + 白边可见，MouseLeave 恢复默认细描边并隐藏白边。实测悬停截图 `docs/evidence/tmp-hover-on.png`：无蓝边、底部有白线；移开后 `tmp-hover-off.png`：恢复默认细描边、无白线 | 通过 |
| 垃圾桶是否真的删源文件 | 在最近栏悬停缩略图点垃圾桶：日志 `Recent screenshot removed from list: ...Screenshot_20270101_232354_338.png` → `Recent screenshot deleted: ...`；删除后 `Test-Path` 该 PNG 为 `False`，`recent-screenshots.json` 为 `[]`（`RecentScreenshotStore.DeleteFile` 走 `FileSystem.DeleteFile(..., RecycleOption.SendToRecycleBin)`，进回收站，回收站不可用时才 `File.Delete`）；录屏同样走 `DeleteFile` | 通过 |
| 托盘菜单缓存占用实时重算 | `TrayService.UpdateUsage` 每次菜单 `Opening` 都调用 `StorageService.DirectorySize` 重新统计两个目录并加日志 `Tray menu usage refreshed: ...`。实测删除后右键任务栏图标：日志 `缓存占用：截图 3.0 MB · 录屏 12.0 MB`，与磁盘实际统计一致（Screenshots 目录 33 个文件 3.01 MB、Recordings 目录 25 个文件 12.02 MB）。剩余占用来自最近栏 12 项之外更早的历史文件；菜单「清空截图与录屏」会清空两个目录并 `RefreshExistence`，之后占用为 `0 B` | 通过 |

---

## 2.27 悬浮栏两行（暂存 / 最近）、置顶贴图「暂存」按钮、4K 200% 悬浮编辑窗工具栏适配

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 两行悬浮栏 | `RecentScreenshotsWindow` 改为上下两行：上行「暂存」（书签图标 + 小标签，空态「暂无暂存」）、下行「最近」（时钟历史图标 + 小标签），中间 1px 分隔线；每行独立 `ScrollViewer`（`MaxWidth=592`，8 个槽位），滚轮 / 中键拖动只滚鼠标所在那一行。实测宽 1920×1200@200%（物理 3840×2400）下窗口 rect `L=1233 T=2030 R=2015 B=2296 W=782`；证据 `docs/evidence/tmp-dock2rows.png`、`tmp-dock-staged.png`、`tmp-dock-final2.png` | 通过 |
| 最近行右键「暂存」→ 暂存行 | 右键最近行缩略图，菜单新增「暂存」（书签图标）；点击后日志 `Recent thumb stage requested: ...Screenshot_20270102_013732_398.png` → `Staged item added: C:\Users\SunmanXU\Pictures\CaptureSMX\Staged\Screenshot_20270102_013732_398.png (copied from ...)`；`Staged\` 目录新增同名 PNG（309257 字节），`staged-items.json` 记录该路径，最近行仍保留原条目，暂存行出现缩略图；证据 `docs/evidence/tmp-ctx.png`、`tmp-dock-staged.png` | 通过 |
| 置顶贴图「暂存」按钮 | `PinnedImageWindow` 右上角悬浮工具条在「另存为」后面新增书签按钮 `StagePinButton`（右键菜单同步新增「暂存（放到暂存栏）」）。框选区域 (1700,500,396,300) 后 `Ctrl+Enter` 置顶（日志 `Pin created: image=396x300`），鼠标移入贴图点书签按钮：日志 `Pin stage requested` → `Screenshot edit sidecar saved: ...\Staged\Staged_20270102_014540_729.png` → `Pinned image staged: ... (396x300)`；`Staged\Staged_20270102_014540_729.png`（1396 字节）生成并排在暂存行最前；证据 `docs/evidence/tmp-pinbar.png` | 通过 |
| 暂存行右键「移出暂存」 | 右键暂存行缩略图，菜单为 打开 / 编辑标注 / 打开所在文件夹 / 复制图片 / 复制文件路径 / 移出暂存 / 删除到回收站；点「移出暂存」：日志 `Staged item removed from list (file kept): ...Screenshot_20270102_013732_398.png`，`staged-items.json` 从 2 项变 1 项，`Staged\` 目录里该文件仍在；证据 `docs/evidence/tmp-ctx-staged.png` | 通过 |
| 暂存持久化与清空隔离 | 重启应用后 `staged-items.json` 原样加载，`--show-recent` 展开两行：暂存行 1 项、最近行 4 项；暂存文件位于 `Pictures\CaptureSMX\Staged\`，与「清空截图与录屏」清理的 Screenshots / Recordings 目录分离，清空缓存不影响暂存 | 通过 |
| 4K 200% 悬浮编辑窗工具栏不再压图 / 被裁 | 根因：`BuildEditFrame` 的 `topBar=44 / padX=14 / bottomArea=104 / minWidth=620` 是 DIP 设计值却直接当物理像素用，200% 缩放下窗口只有 310×276 DIP（日志 `virtual=(1610,884,620,552) windowDip=310.0x276.0 dpiScale=2.00`），DIP 布局的两行工具栏（高约 70 DIP）放不进 52 DIP 的底部区，只能回退叠到图片上并被窗口裁掉。修复：新增 `NativeMethods.GetDpiForSystem()`，编辑态构造时先 `Toolbar.Measure` 得到实际宽高（DIP），`BuildEditFrame` 内所有设计尺寸 × 缩放换算为物理像素，底部区 = max(104, 工具栏高 + 22) DIP、最小宽 = max(620, 工具栏宽 + 30) DIP。实测同一张 396×300 暂存图进入二次编辑：窗口 `virtual=(1300,862,1240,596)`、`windowDip=620.0x298.0 dpiScale=2.00`，截图（`docs/evidence/tmp-edit-new.png`）显示图片在上、两行完整工具栏（工具 / 撤销重做 / 颜色 / 大小 / 取消 / 图钉 / 保存）完整排在图片下方，无重叠、无裁切 | 通过 |

---

## 2.28 两行悬浮栏去掉「暂存 / 最近」标签，保留悬停底部白条

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 去掉标签 | `RecentScreenshotsWindow.xaml` 删除两行左侧的图标 + 「暂存」「最近」文字（及行内分隔线），两行只保留缩略图，行间保留 1px 细线，空态文字仍在；4 项实际宽度 664 px（2 DIP 边距 + 4×74×2） | 通过 |
| 悬停底部白条保留 | 鼠标悬停到缩略图上：底部仍显示 2px 白色圆角下划线、四周无蓝边，铅笔 / 垃圾桶按钮与悬停大图照常出现（证据 `docs/evidence/tmp-dock-nolabel.png`） | 通过 |

---

## 2.29 恢复「暂存 / 最近」标签，去掉悬停时缩略图底部的小白条

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 恢复两行标签 | 还原 `RecentScreenshotsWindow.xaml` 两行左侧的书签图标 +「暂存」、时钟历史图标 +「最近」及行内分隔线；窗口 rect `L=1233 T=2030 R=2015 B=2296`（782 px）与 2.27 一致 | 通过 |
| 去掉悬停底部白条 | `BuildThumb` 删除 `hoverUnderline`（2px 白色下划线 Rectangle），MouseEnter/Leave 不再改边框颜色，只控制铅笔 / 垃圾桶按钮与悬停大图。实测鼠标悬停「暂存」行第一张缩略图：出现铅笔与垃圾桶按钮、上方放大预览与文件名，缩略图下方无白条、四周无蓝边（证据 `docs/evidence/tmp-dock-y.png`） | 通过 |

---

## 2.30 最近行「暂存」改为移动到暂存目录并从最近行移除；二次编辑不再把暂存项塞回最近行

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 最近行「暂存」= 移动并移出最近行 | `App.StageExistingFile` 由 `File.Copy` 改为 `File.Move` 到 `Pictures\CaptureSMX\Staged\`（跨卷失败时回退复制+回收站删除），随后 `_editStore.Move(old, new)` 迁移标注 sidecar、`_recentStore.RemoveEntry(src)`、`_stagedStore.Add(dest)`。实测右键最近行 `Screenshot_20270102_013732_398.png` →「暂存」：日志 `Recent thumb stage requested` → `Recent screenshot removed from list: ...Screenshots\Screenshot_20270102_013732_398.png` → `Staged item added: ...Staged\Screenshot_20270102_013732_398_20270102_023909_149.png` → `Staged item moved: ... -> ...`；`Test-Path` 原截图路径 `False`、Staged 目录下 `True`；`recent-screenshots.json` 4→3 项、`staged-items.json` 1→2 项（新的在最前） | 通过 |
| 二次编辑暂存项不再跑回最近行 | 之前 `EditScreenshotFile` 保存后调用 `_recentStore.Add(path)`，导致 02:36 用户二次编辑暂存图后该图又被塞进最近行首位（日志 `Screenshot re-edited ...Staged_...png` → `Recent screenshot added ...Staged_...png`）。改为 `RecentScreenshotStore.Touch(path)`：只在所在行触发缩略图刷新、不新增不改顺序；`EditScreenshotFile` 保存后对 `_recentStore`、`_stagedStore` 各调用一次 `Touch`。启动时额外迁移：把 `recent-screenshots.json` 里位于 Staged 目录的条目清掉（实测重启后 recent 列表只剩 3 个 Screenshots 文件） | 通过 |

---

## 2.31 4K 200% 缩放下托盘右键菜单错位 / 文字截断修复

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 复现 | 4K 屏 200% 缩放（物理 3840×2400，`GetDpiForSystem()=192`）右键任务栏图标：WinForms 菜单字体按 DPI 放大到 2 倍，但 `ItemW=288 / ItemH=34 / 分隔线 10 / 缓存占用行 24` 和渲染器里的图标列 `12/20/39`、文字右边距 `12/30`、勾选位 `28/16`、分隔线缩进 `13`、圆角 `11/10.5/7` 全部还是物理像素 → 文字被 EndEllipsis 截成「全屏截图（鼠标所…」「缓存占用：截图 3.2 MB …」，图标压在文字上、行高放不下放大的字；证据 `docs/evidence/tmp-menu4k.png`（修复前） | 已复现 |
| 修复 | `TrayService` 用 `GetDpiForSystem()/96` 得到缩放系数，`Px(dip)` 换算：项宽 288→576、行高 34→68、分隔线 10→20、缓存占用行 24→48、显示器子菜单项 178×32→356×64、菜单最小宽 300/190 DIP；`TrayMenu` / `TrayMenuRenderer` 接收缩放系数，圆角（11 / 10.5 / 7）、内边距 6、图标列 12/20/39、文字边距 12/30、勾选位 28/16、分隔线缩进 13、描边宽度全部按系数缩放（属性改名 `DpiScale` 避免遮蔽 `Control.Scale(float)` 的 CS0108 警告） | 通过 |
| 验证 | 重新部署后右键任务栏图标并截屏（`docs/evidence/tmp-menu4k-fixed.png`）：菜单宽 600 px、行高 68 px，所有文字完整显示（「全屏截图（鼠标所在屏幕）」「缓存占用：截图 3.2 MB · 录屏 12.0 MB」不再截断），左侧 Fluent 图标与文字列对齐不重叠，分隔线 / 悬停 / 危险项（红色 × 退出 CaptureSMX）样式正常；整屏截图 `docs/evidence/tmp-screen3.png` 同时确认两行悬浮栏仍正常 | 通过 |

---

## 2.32 「移出暂存」改为按原时间顺序回到「最近」行（含旧版散落文件回收）

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 移出暂存回到最近行原顺序 | 新增 `RecentScreenshotStore.GetItemTime`（解析 `Screenshot_/Recording_/Staged_yyyyMMdd_HHmmss_fff` 文件名时间，取不到用 LastWriteTime）与 `InsertByTime`（按时间倒序插入）；`RecentScreenshotsWindow.UnstageRequested` 事件由 `App.UnstageFile` 处理：`RestoreStagedFileToRecent` 把文件 `File.Move` 回截图 / 录屏目录（还原暂存时因重名追加的 `_yyyyMMdd_HHmmss_fff` 后缀，仍重名才追加新后缀）、迁移标注 sidecar、从暂存列表移除、按时间插回最近行。实测：最近行第 3 张 `Screenshot_20270102_013729_227.png` 右键「暂存」→ 移到 Staged（recent 5→4、staged 0→1）；再在暂存行右键「移出暂存」→ 日志 `Staged item unstage requested` → `Staged file restored to recent: ...Staged\... -> ...Screenshots\Screenshot_20270102_013729_227.png` → `Recent screenshot inserted by time`；最近行顺序恢复为 `Staged_..._014540_729`(01:45:40) / `013732_398`(01:37:32) / `013729_227`(01:37:29) / `013725_382`(01:37:25) / `013423_831`(01:34:23)，该图回到 013732 与 013725 之间（原顺序），Staged 目录清空 | 通过 |
| 旧版「移出暂存」散落文件回收 | 之前 02:44 用旧版点过「移出暂存」的两项被只移出列表、文件还留在 Staged 目录。启动时 `RecoverOrphanedStagedFiles` 扫描 Staged 目录里不在暂存列表的散落文件：按文件时间顺序调 `RestoreStagedFileToRecent` 移回最近行；同图同尺寸的重复副本（旧版复制暂存留下的 `..._398_20270102_023909_149.png`）不重复插入，移入回收站。实测重启日志：`Recovering orphaned staged file back to recent: ...\Staged\Screenshot_20270102_013732_398.png` → `Staged file restored to recent ...`；`Orphan staged duplicate skipped ... moving stray copy to recycle bin`；`Recovering ...\Staged\Staged_20270102_014540_729.png` → 移回 `Screenshots\Staged_20270102_014540_729.png`（sidecar 一并迁移）；重启后最近行 5 项顺序 `Staged_..._729`(01:45:40) / `013732_398` / `013729_227` / `013725_382` / `013423_831`，Staged 目录为空 | 通过 |

---

## 2.33 缩略图「二次编辑 / 删除」按钮移到右上角并部分探出缩略图

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 按钮贴角外探 | `BuildThumb` 把 `actions`（铅笔 + 垃圾桶）从 `host` 内移出，与缩略图 `border` 一起放进 68×44 的 `outer Grid`（`border.ClipToBounds` 仍裁剪图片圆角，按钮不受影响）；`actions` 右上对齐、`Margin=(0,-6,-5,0)` 即向上探出 6 DIP、向右探出 5 DIP；按钮由 19→17 DIP、圆角 8、图标 10 DIP；两行 `ScrollViewer` 内容外包 `Border Padding="0,6,6,0"` 留出血区（`MaxWidth` 592→598），按钮伸出部分不被 ScrollViewer 裁掉 | 通过 |
| 按钮可悬停 / 可点击 | 鼠标从缩略图移到探出的按钮上时 `border.MouseLeave` 不立即隐藏按钮（`ScheduleHoverHide` 180ms 延迟 + 判断 `border.IsMouseOver / actions.IsMouseOver`，`actions.MouseEnter/Leave` 同步取消或重排）。实测：先悬停最近行第 1 张 `Staged_20270102_014540_729.png`（缩略图物理位置 1387,2174 大小 136×88 px），再移到探出的铅笔按钮（1478,2179）点击：日志 `Screenshot edit sidecar loaded: ...Staged_...png annotations=1` → `Capture overlay ready: mode=Screenshot virtual=(1300,862,1240,596) windowDip=620.0x298.0 dpiScale=2.00`，编辑窗正常打开；`Esc` 后 `Screenshot edit cancelled`；证据 `docs/evidence/tmp-corner-final.png`（按钮位于缩略图右上角、仅压住很小一块角） | 通过 |

---

## 2.34 缩略图右键菜单：「暂存」移到倒数第二项，与「移出暂存」对齐

| 测试项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 最近行菜单顺序 | `OpenThumbContextMenu` 中把「暂存」项从「编辑标注」之后移出，改到「复制文件路径」之后、末尾分隔线与「删除到回收站」之前（与暂存行「移出暂存」同一插槽，用 `if (isStagedRow) 移出暂存 else 暂存` 二选一）。实际右键最近行缩略图（`Screenshot_20270102_013732_398.png`）截图：打开 / 编辑标注 / 打开所在文件夹 / ─ / 复制图片 / 复制文件路径 / 暂存 / ─ / 删除到回收站，证据 `docs/evidence/tmp-menu-order.png`；录屏项同样为 打开播放 / 打开所在文件夹 / 复制文件路径 / 暂存 / 删除到回收站 | 通过 |
| 两行菜单逐行对齐 | 右键暂存行缩略图（`Staged\Staged_20270102_014540_729.png`）截图：打开 / 编辑标注 / 打开所在文件夹 / ─ / 复制图片 / 复制文件路径 / 移出暂存 / ─ / 删除到回收站，证据 `docs/evidence/tmp-menu-staged.png`；「暂存」与「移出暂存」处于同一行高度，上下条目逐项一致 | 通过 |

---

## 2.35 v0.0.2 批量增强验证记录

| 项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 构建 | `dotnet build -c Release -r win-x64` 0 个警告 0 个错误；`build.ps1 -Deploy -StopRunning -Run` 部署启动成功 | 通过 |
| 设置窗口新项 | 新增 5 个热键框、录屏格式 / 完成后复制成品开关、文件名模板 / 自动保存开关、最近栏条数 / 自动清理 / 贴图失焦变淡；实际打开设置窗口截图 `docs/evidence/settings-new.png`：快捷键 5 行、保存位置新行均正常排版，无裁切 | 通过 |
| 启动 & 热键注册 | 日志：`Hotkey registered: 截图快捷键 = Ctrl+Alt+A / 录屏快捷键 = Ctrl+Alt+B / 全屏截图快捷键 = Alt+Shift+F / 暂停/继续录屏快捷键 = Alt+Shift+P / 最近栏快捷键 = Alt+Shift+A`，`CaptureSMX 0.0.2 started` | 通过 |
| OCR 运行时 | 从发布目录反射加载 `CaptureSMX.Services.OcrService`，对含中文的窗口截图（1800×1400，超 2600 上限自动缩放路径另行处理）调用 `RecognizeAsync`：返回 1404 字符，正确识别「点播源收纳软件 / AI 生成可能有误请核实 / 新工作任务 / 工作台 / 插件・技能 / 资料库」等文本，未抛异常（WinRT `Windows.Media.Ocr` 投影在 .NET 8 下可用） | 通过 |
| GIF 录制器 | 反射调用 `GifRecorder`：400×300 区域 @10 FPS，录制 1.3s 后 `StopAsync` → 420882 字节，时长 1.4s、14 帧，`GifBitmapEncoder` 正常写出循环 GIF | 通过 |
| WAV 仅音频录制器 | 反射调用 `AudioOnlyRecorder`（仅系统声音，静音桌面）：Start→1.2s→Stop → 写出 48 kHz / 16-bit 立体声 WAV，头部正常、可播放（结束时按实际时长补静音对齐） | 通过 |
| 滚动长截图 | 已实现 `ScrollCaptureService`（低层鼠标钩子监听选区内向下滚轮 → 停稳抓帧 → 末 28 行模板匹配求纵向偏移 → 追加新增行，上限 20000 px）与顶部提示条；代码编译通过，**尚未**用真实滚动页面做端到端人机验证 | 待实测 |
| 撤销 / 重做升级 | 改为快照栈（`_undoStack` / `_redoStack`，最多 100 步），在新增、拖拽改点 / 改尺寸、改色、改大小、文字 / 序号提交、删除处压栈，新增 / 删除不再走旧 `Stack<Annotation>`；编译通过，交互手感待用户实测 | 待实测 |
| 贴图增强 | 右键新增「始终置顶」「失去焦点时自动变淡」开关，不透明度变更经 `OpacityChanged` 写回 `settings.json` 并在新建贴图时沿用；托盘新增「关闭全部贴图」；失焦淡出 35%（`RootGrid.Opacity` 动画 140ms） | 已实现，待实测 |
| 录制气泡跟随录制屏 | `RecordingBubbleWindow.PlaceBubble` 改用构造传入的录制显示器 `_monitor.WorkArea`（不再固定主屏） | 本机单屏验证通过 |
| 混合 DPI 多显示器 | 本机为单显示器 4K 200%，无法构造混合 DPI 环境；代码层已保证新气泡使用录制屏工作区，贴图 / 悬浮栏 / 编辑窗跨 DPI 移动未做实机验证 | 受环境限制未测 |
| 录制中调整选区 | MP4 走 WGC + MediaTranscoder 固定裁剪尺寸（`_cropX/_cropY/_outW/_outH` 在启动时确定并写入输出配置），本版暂未实现录制中改选区 | 未实现（保留说明） |

---

## 2.36 录屏增强（第二批）验证记录

| 项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 构建部署 | `build.ps1 -Deploy -StopRunning -Run` 0 警告 0 错误，部署启动正常 | 通过 |
| 全屏录制 + 气泡 + 完成复制 | `--record-full` 录 20.3s 后 `--stop`：日志 `Recording saved UI: ... size=11056882 duration=20.4s fps=15 ... clipboardFile=True clipboard=True`，气泡显示 `软编 15fps · x MB` 所需数据来源 `UsedSoftwareFallback / ActualFps / 文件大小` 正常；`active-recording.json` 保存后自动删除 | 通过 |
| 气泡「取消」丢弃 | 录制中点击气泡「取消」按钮（物理 3606,2242）：日志 `Recording discarded: cancelled=True tooShort=False ...` + `Recording notice: 已取消录制并删除文件`，输出文件被删除、未进最近栏、无预览 | 通过 |
| 区域录制 + 录制中拖动录制框 | `--record` 合成拖选 (800,600,800,496) → Enter 开始 → 边框「⋮⋮ 拖动录制框」显示；鼠标拖该提示条 +180,+200：日志连续 `Recorder region moved: (908,720)→(926,740)→…→(962,780)` 尺寸保持 800×496，`ScreenRecorder.UpdateRegionOrigin` 实时切换裁剪原点；随后 `--stop` 保存 `size=864894 duration=9.1s fps=30`，无异常 | 通过 |
| 麦克风测试 / 增益 | 设置窗口新增 质量 / 增益滑块 / 测试电平（WasapiCapture）/ 磁盘保护 / 大小上限 / 短录丢弃 / 气泡信息 行，打开设置排版正常；电平条与增益为实机声卡相关，未接麦克风逐项试听 | 已实现，部分待实测 |
| 磁盘保护 / 短录丢弃 / 崩溃恢复 | 逻辑已接入：开始前校验剩余空间、录制中 1.5s 定时器检查低磁盘 / 大小上限、StopCoreAsync 里按 MinRecordingSeconds 丢弃、启动时 `RecoverInterruptedRecording` 收编残留文件；阈值触发以人为构造条件为主，未逐一构造实机触发 | 已实现，待实测 |
| 未纳入本批的录屏项 | 窗口跟随录制（WGC window item）、鼠标高亮 / 点击涟漪 / 按键显示、录制后裁剪去头尾、自动分段、麦克风降噪 / 分轨音量 / 单应用音频回环 | 未实现（保留后续） |

---

## 2.37 强力排查与修复记录（测试中发现并修复的问题）

| # | 问题 | 根因 | 修复 |
| --- | --- | --- | --- |
| 1 | **截图文件名模板把字面文字当日期格式**：`Shot_{yyyyMMdd_HHmmss_fff}` 曾输出 `S3o上_20270102_030405_678`、默认模板输出 `Screenshot_yyyyMMdd_HHmmss_fff`（未替换） | `DateTime.ToString(template)` 会把 `Screenshot` 里的 `S/c/r/e/n/s/h/o/t` 当成时间格式符；逐 token 替换又匹配不到连写花括号 | 改为正则只对 `{…}` 内格式串求值、外部文字原样保留；实测 `Screenshot_20270102_030405_678`、`Shot_2027-01-02_030405`、`capture` 均正确 |
| 2 | **滚动长截图提示条位置/宽度为 0**（在 `OnSourceInitialized` 里测量 `ActualWidth` 尚未布局） | 布局未完成时 `ActualWidth=0`，`SetPhysicalBounds` 宽高为 0 | 改到 `OnContentRendered` 里布局完成后放置并记录日志 `Scroll capture bar placed` |
| 3 | **长截图时 Enter / Esc 收不到**（用户滚动页面后焦点在目标窗口） | 只在提示条窗口的 `PreviewKeyDown` 处理按键 | 增加全局 `WH_KEYBOARD_LL` 键盘钩子，任意焦点下 Enter 完成 / Esc 取消，并吞掉该两次按键 |
| 4 | **低磁盘 / 大小上限由定时器触发停止时跨线程改气泡控件** | `GuardTick` 在 Timer 线程里调 `StopAsync` → `bubble.SetStopping` 非 UI 线程 | 气泡更新改 `Dispatcher.BeginInvoke`，`_onSaved/_onFailed` 也回到 UI 线程调用（保证剪贴板 STA 写入正常） |
| 5 | 最近栏里 GIF / WAV 会被当视频去抽帧（MediaPlayer 对 WAV 无法出图） | 新的录屏格式都归到 `IsVideo` | `.gif` 走位图缩略图并显示「· GIF」，`.wav/.m4a` 不再排队抽帧、悬停显示「· 录音」 |

### 已完成的其他实测

- 重新构建部署（0 警告 0 错误）并启动；`--screenshot` 框选界面实拍：选区 1004×718、工具行含 选择/矩形/椭圆/直线/箭头/画笔/文字/序号/高亮/马赛克 + 撤销/重做 + 文字识别 + 滚动长截图 + ● 录屏，第二行 颜色/大小/取消/置顶/完成，布局正常无裁切。
- 设置校验：重复热键提示「快捷键 Alt+Shift+S 被重复使用…」、空模板提示「截图文件名模板不能为空」。
- 日志巡检：仅存在预期内的硬件编码不可用回退 WARN（家机 `0xC00D6D60` → 软编 15 FPS），无未处理异常。
- 已知待人工：合成键鼠对 WPF 全屏遮罩的键盘焦点不可靠（测试中 R/L/Ctrl+Z 等按键可能发往当时的前台窗口），标注绘制/撤销/长截图滚轮拼接仍需在真实操作下手动确认；本次未再强行注入键盘以免影响前台应用。

---

## 2.38 端到端实测（前台自动化，已修复/已验证）

| 项 | 过程与结果 | 结论 |
| --- | --- | --- |
| 截图标注重绘 / 撤销 / 重做 / 保存 | 合成操作前先用 `SetForegroundWindow(overlay)` 确认前台为「CaptureSMX 截图」再注入键鼠：框选 (1000,700)–(2000,1300) → `R` 画矩形 → `L` 画直线 → `Ctrl+Z` 日志 `Undo: remaining undo=1 redo=1` → `Ctrl+Y` 日志 `Redo: remaining undo=2 redo=0` → `Enter`：`Screenshot saved: Screenshot_20270102_041212_454.png (1000×600)` + `clipboard copy OK` + `Preview window shown`；像素抽检红色标注样本 2472 个，矩形与直线均在成图中 | 通过 |
| 滚动长截图（真实滚轮） | 打开 260 行测试文本的记事本并移到 (120,80,1500,2000)；`--screenshot` 框选 (400,300,1000,1200) → UIA 点击「滚动长截图」：`Scroll capture bar placed: phys=(1515,24,809,74) dpi=2.00`（提示条居中顶部，宽 404 DIP 正常）→ 在选区内滚 3 次滚轮（每次 -120）→ 全局 Enter：`Scroll capture finished: ok=True size=1000x1569 frames=4`、`Scroll capture image ready: 1000x1569`、保存 `Screenshot_20270102_041615_648.png (1000×1569)` + 预览；人工查看成图：第 4 行→第 41 行连续无缺行、无重复、无错位接缝 | 通过 |
| 长截图算法离线复核 | 反射调用 `AppendShot`，两帧（滚动 369px）→ `avg=0.0 (limit 12) d=369`，成功追加 369 行（accH 1200→1569） | 通过 |
| 测试中顺手修复 | ① 首帧抓取前加 320ms 等待，避免首帧混入正在关闭的遮罩；② `AppendShot` 输出诊断信息（avg/k/d）便于后续排查；③ 修掉 `ScrollCaptureBarWindow` 初始放置宽高为 0、及前文 2.37 的模板/键盘钩子/跨线程/缩略图问题 | 已修复并验证 |
| 测试环境清理 | 所有测试用截图 / 录屏 / 记事本 / 临时脚本文档已删除；未写回仓库 | 已清理 |
| 仍需人工 | 麦克风电平条需真实麦克风输入（本机未接，未逐项试听）；其余核心流程已自动实测通过 | — |
