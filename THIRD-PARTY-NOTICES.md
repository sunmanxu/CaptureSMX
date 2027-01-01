# Third-Party Notices — CaptureSMX 0.0.1

CaptureSMX 自身源码版权归 SMX / 徐梓峰所有。

CaptureSMX 使用或随 .NET 发布输出分发的第三方组件如下。除另有说明外，均为 MIT 许可证。

## NuGet 运行时依赖

| 组件 | 版本 | 作者 / 版权声明 | 许可证 | 项目地址 |
| --- | --- | --- | --- | --- |
| Vortice.Direct3D11 | 3.9.0 | Copyright (c) Amer Koleci and Contributors | MIT | https://github.com/amerkoleci/Vortice.Windows |
| Vortice.DXGI | 3.9.0 | Copyright (c) Amer Koleci and Contributors | MIT | https://github.com/amerkoleci/Vortice.Windows |
| Vortice.DirectX | 3.9.0 | Copyright (c) Amer Koleci and Contributors | MIT | https://github.com/amerkoleci/Vortice.Windows |
| Vortice.Mathematics | 2.1.0 | Copyright (c) Amer Koleci and Contributors | MIT | https://github.com/amerkoleci/Vortice.Mathematics |
| NAudio.Wasapi | 2.4.0 | © Mark Heath 2026 | MIT | https://github.com/naudio/NAudio |
| NAudio.Core | 2.4.0 | © Mark Heath 2026 | MIT | https://github.com/naudio/NAudio |
| SharpGen.Runtime | 2.4.2-beta | (c) 2010-2017 Alexandre Mutel, 2017-2023 Jeremy Koritzinsky, 2023-2024 Amer Koleci | MIT | https://github.com/SharpGenTools/SharpGenTools |
| SharpGen.Runtime.COM | 2.4.2-beta | (c) 2010-2017 Alexandre Mutel, 2017-2023 Jeremy Koritzinsky, 2023-2024 Amer Koleci | MIT | https://github.com/SharpGenTools/SharpGenTools |
| System.IO.Pipelines | 9.0.1 | © Microsoft Corporation. All rights reserved. | MIT | https://dot.net/ |
| System.Text.Encodings.Web | 9.0.1 | © Microsoft Corporation. All rights reserved. | MIT | https://dot.net/ |
| System.Text.Json | 9.0.1 | © Microsoft Corporation. All rights reserved. | MIT | https://dot.net/ |

## Windows SDK / .NET 平台组件

| 组件 | 版本 | 版权声明 | 许可证 |
| --- | --- | --- | --- |
| Microsoft.Windows.SDK.NET.Ref（Windows SDK / CsWinRT 投影，含 WinRT.Runtime、Microsoft.Windows.SDK.NET） | 10.0.22621.56 | © Microsoft Corporation. All rights reserved. | MIT |
| .NET 8 / Windows Desktop Runtime（运行环境，不随本工程重新分发源码） | 8.0.x | © .NET Foundation and Contributors | MIT |

CaptureSMX 是框架依赖发布（framework-dependent），目标机器需要已安装 .NET 8 Desktop Runtime x64。

## 安装包（构建期工具，不随程序运行时分发）

| 组件 | 用途 | 版权 / 许可 |
| --- | --- | --- |
| Inno Setup 6（`ISCC.exe`，`installer\CaptureSMX.iss`） | 生成 `dist\CaptureSMX-Setup-<版本>.exe` 安装向导 | Copyright (c) 1997-2026 Jordan Russell；Inno Setup License（允许免费分发用其生成的安装包） |
| ChineseSimplified.isl（简体中文语言文件，来自 jrsoftware/issrc 仓库 `Files/Languages/ChineseSimplified.isl`） | 安装向导界面中文化 | 跟随 Inno Setup 源码仓库许可；译者 Zhenghan Yang (Kira) |

## 图标（工具栏）

工具栏图标取自开源图标库 **Lucide Icons**（`lucide-static` v1.98.0，https://lucide.dev/）。CaptureSMX 将下列图标的内联 SVG 路径转换为 WPF `PathGeometry` 资源嵌入 `UI\CaptureOverlayWindow.xaml` 与 `UI\PinnedImageWindow.xaml`，未自行绘制图标：

| 位置 | 用途 | Lucide 图标 | 许可证 |
| --- | --- | --- | --- |
| 框选工具栏 | 选择（抓手） | `grab` | ISC |
| 框选工具栏 | 矩形 | `square` | ISC + MIT（Feather 衍生） |
| 框选工具栏 | 椭圆 | `circle` | ISC + MIT（Feather 衍生） |
| 框选工具栏 | 直线 | `slash` | ISC |
| 框选工具栏 | 箭头 | `arrow-up-right` | ISC + MIT（Feather 衍生） |
| 框选工具栏 | 画笔 | `pencil` | ISC |
| 框选工具栏 | 文字 | `type` | ISC + MIT（Feather 衍生） |
| 框选工具栏 | 序号 | `list-ordered` | ISC |
| 框选工具栏 | 高亮 | `highlighter` | ISC |
| 框选工具栏 | 马赛克 | `grid-3x3` | ISC |
| 框选工具栏 | 撤销 | `undo-2` | ISC |
| 框选工具栏 | 重做 | `redo-2` | ISC |
| 框选工具栏 | 置顶贴图 | `pin` | ISC |
| 置顶贴图窗口 | 复制图片 | `copy` | ISC |
| 置顶贴图窗口 | 另存为 PNG | `save` | ISC |
| 置顶贴图窗口 | 锁定 | `lock` | ISC |
| 置顶贴图窗口 | 解锁 | `lock-open` | ISC |
| 置顶贴图窗口 | 关闭 | `x` | ISC + MIT（Feather 衍生） |

原始 SVG 与完整许可证文本保存在工程 `docs\icons-source\lucide\`（含 `LICENSE`）。

### Lucide ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted, provided that the above copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

### Feather-derived icons — MIT License

The following icons used by CaptureSMX are derived from the Feather project: `square`, `circle`, `arrow-up-right`, `type`, `x`.

Copyright (c) 2013-present Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## 没有使用的组件

- **没有**下载、捆绑或调用 FFmpeg / libav / libx264 等外部可执行文件或原生库。
- **没有**使用 ShareX、CyberSnap 或其他 GPL 项目代码。
- 录屏画面捕获使用 Windows 自带的 `Windows.Graphics.Capture`，编码使用 Windows 自带的 `Windows.Media.Transcoding.MediaTranscoder` / Media Foundation H.264、AAC 编解码器；音频捕获使用 Windows WASAPI（通过 NAudio.Wasapi 封装）。
- 截图、标注、选区交互、托盘、快捷键、设置窗口为本工程独立实现；设计阶段参考了 Microsoft Learn 的 Windows.Graphics.Capture 文档以及 MIT 项目 iPrtSc、WinSnipper 的公开功能说明，未复制其源代码。

## MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
