# tests

`UiInput.ps1` 是实测时使用的鼠标 / 键盘输入辅助脚本（Win32 `SetCursorPos` / `mouse_event` / `keybd_event`），用于驱动截图覆盖层、设置窗口和录屏控制；不是 CaptureSMX 运行所需文件。

常用调用示例（假设 CaptureSMX 已在托盘运行）：

```powershell
$u = 'E:\Projects\capture-smx\tests\UiInput.ps1'
# 区域截图：Alt+Shift+S，拖动选区，再在选区内画一个矩形并确认
$exe = 'E:\Program Files\CaptureSMX\CaptureSMX.exe'
Start-Process $exe -ArgumentList '--screenshot'
Start-Sleep -Seconds 2
& $u drag 500 500 1300 1000
& $u key 82          # R = 矩形
& $u drag 600 600 900 800
& $u key 13          # Enter 确认
```

完整实测数据、命令与限制见 `docs/TEST-RESULTS.md`，证据文件在 `docs/evidence/`。
