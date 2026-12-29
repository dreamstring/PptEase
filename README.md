# PptEase

**PPT 增强** 是 Windows 版 PowerPoint 加载项，提供对象管理、排版辅助、原生取色、自由画布、GPU Shader 与放映交互控件。 [English](#english)

![PowerPoint 中的 PPT 增强选项卡](docs/images/ribbon-zh-CN.png)

<details>
<summary>安装与维护、Shader Studio 截图</summary>

![安装与维护](docs/images/setup-zh-CN.png)

![Shader Studio](docs/images/shader-studio-zh-CN.png)

</details>

[下载单页涂鸦交互示例](Samples/Graffiti/Graffiti-Sample.pptx?raw=true)（[查看文件](Samples/Graffiti/Graffiti-Sample.pptx)）。这是作者单独分享的个人作品，权利归作者所有。公开展示不代表授权复制、改编或商用。

## 使用

下载 [单 EXE 发行版](https://github.com/dreamstring/PptEase/releases/latest)，运行后选择 **安装加载项** 或 **更新加载项**。保存文稿并重启 PowerPoint，打开 **PPT 增强** 选项卡。

需要 Windows x64 和 64 位桌面版 PowerPoint。单文件版自带 .NET 9 运行时，首次启动自动解包。GLSL 后端还需要 WebView2 Runtime。

## 构建

安装 .NET 9 SDK。COM 宿主使用 Windows 自带的 .NET Framework 4.x 编译器。

```powershell
./build.ps1
./test.ps1
./build-standalone.ps1
```

目录版输出 `publish/PptEase.exe`，单文件版输出 `artifacts/single-exe/PptEase-Standalone.exe`。

## 功能与边界

- 锁定、解锁或隐藏所选对象。通过本页列表按名称解锁或恢复显示，也可以一次处理全部对象。锁定对象仍可能挡住鼠标点击。
- 根据文字、形状或线条选区调用 PowerPoint 原生吸管。
- 文本框收紧、本文档字体、文档颜色写入主题、实时模板样式。
- 将母版或版式上的标记对象生成为页面图形，目前限无文字、无阴影的不透明纯色形状。
- 自由画布支持平移、缩放和居中适配。仅支持已适配的 Office 版本，极端边界与辅助线同步仍有限制。
- Shader Studio 支持 HLSL / GLSL 编辑、草稿预览、贴图和参数调节，组件随 PPTX 保存。
- 滑块、圆盘、方形坐标和复选框在编辑时可整组移动缩放，预览和放映时可交互。无需 VBA 或 ActiveX。
- 动态播放需要在放映电脑上加载 PptEase，否则显示静态封面。复杂遮挡、旋转、动画与多屏放映仍有限制。

## 文档

- [技术实现详解](docs/Architecture.md)
- [Shader Studio](docs/Shader-Studio.md)
- [交互控件](docs/Shape-Slider.md)

本仓库不包含 Office 二进制、本机日志、旧测试输出或凭据。插件源码采用 [GPL-3.0-only](LICENSE)。Samples 中作者个人作品保留其单独声明的权利，不适用插件源码许可证。

## 界面语言

支持中文和英文，启动时跟随 PowerPoint 的显示语言，其他语言回退到英文。独立启动时优先读取已加载的 PowerPoint 宿主，其次读取 Office 语言设置，最后使用系统界面语言。切换 Office 显示语言后，请重启 PowerPoint 和独立窗口。

文稿内容、字体名称、Shader 源码及参数标识不会翻译。开发测试可用环境变量 `PPTEASE_UI_LANGUAGE=zh-CN` 或 `en` 指定界面语言。

---

# English

PptEase adds object management, layout tools, the native eyedropper, free canvas, GPU shaders and interactive slide show controls to PowerPoint for Windows.

![PptEase tab in PowerPoint](docs/images/ribbon-en.png)

<details>
<summary>Setup and Shader Studio screenshots</summary>

![Installation & maintenance](docs/images/setup-en.png)

![Shader Studio](docs/images/shader-studio-en.png)

</details>

[Download the single-slide graffiti sample](Samples/Graffiti/Graffiti-Sample.pptx?raw=true) ([view file](Samples/Graffiti/Graffiti-Sample.pptx)). The author shares this personal artwork separately and retains all rights. Public display does not grant permission to copy, adapt or use it commercially.

## Usage

Download the [single EXE release](https://github.com/dreamstring/PptEase/releases/latest). Run it and choose **Install add-in** or **Update add-in**. Save your presentations, restart PowerPoint and open the **PptEase** tab.

Requires Windows x64 and 64-bit desktop PowerPoint. The package includes the .NET 9 runtime and extracts automatically on first launch. GLSL also requires the WebView2 Runtime.

## Build

Install the .NET 9 SDK. The COM host uses the .NET Framework 4.x compiler supplied with Windows.

```powershell
./build.ps1
./test.ps1
./build-standalone.ps1
```

The directory build produces `publish/PptEase.exe`. The single-file build produces `artifacts/single-exe/PptEase-Standalone.exe`.

## Features and limitations

- Lock, unlock or hide selected objects. Use the current slide’s lists to unlock or show objects by name or all at once. Locked objects can still intercept clicks.
- Context-aware native eyedropper for text, shapes and lines.
- Tighten text boxes, list document fonts, save document colors as theme colors, and read template styles dynamically.
- Create editable slide shapes from marked objects on a master or layout. Supported shapes have an opaque solid fill, no shadow and no text.
- Pan, zoom and fit the slide to the window on supported Office builds. Far outside the slide, clipping and guide alignment can vary.
- Shader Studio supports HLSL and GLSL editing, draft previews, textures and parameters. Components are saved in the PPTX.
- Move and resize grouped sliders, disks, square pads and checkboxes in editing view. Use them in preview or during a slide show without VBA or ActiveX.
- Live playback requires PptEase on the presentation computer. Otherwise PowerPoint displays the static poster. Complex overlaps, rotation, animation and multiple displays have limitations.

## Documentation

- [Architecture](docs/Architecture.md#english)
- [Shader Studio](docs/Shader-Studio.md#english)
- [Interactive controls](docs/Shape-Slider.md#english)

The repository excludes Office binaries, local logs, old test outputs and credentials. Plugin source code is licensed under [GPL-3.0-only](LICENSE). Personal works in Samples retain their separately stated rights and are excluded from the plugin source license.

## Interface language

PptEase follows the PowerPoint display language at startup. Chinese and English are supported, with English as the fallback. Standalone launches prefer the connected PowerPoint host, then Office language settings, then the system UI language. Restart PowerPoint and standalone windows after changing the Office display language.

Presentation content, font names, Shader source and parameter identifiers are never translated. For development testing, set `PPTEASE_UI_LANGUAGE` to `zh-CN` or `en`.
