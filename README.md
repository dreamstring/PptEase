# PptEase

[English](#english) | [下载 Windows x64 版](https://github.com/dreamstring/PptEase/releases/latest) | [Shader Studio](docs/Shader-Studio.md) | [交互控件](docs/Shape-Slider.md) | [技术实现](docs/Architecture.md)

PptEase 把对象管理、文本排版、取色和模板工具放在 PowerPoint 的 **PPT 增强** 选项卡里。用 Shader Studio 做动态画面，再把参数绑到幻灯片上的滑块或圆盘，放映时就能直接调节。

![Shader Studio 中的流动波形、实时预览和参数](docs/images/shader-studio-zh-CN.png)

## 开始使用

下载 [最新版本](https://github.com/dreamstring/PptEase/releases/latest) 的 `win-x64-standalone.exe` 文件。一个文件包含主程序、加载项和 .NET 9 运行时。首次启动会自动解包到当前用户的本地应用数据目录。

- **在 PowerPoint 中使用** 选择 **安装加载项**。已有旧版时选择 **更新加载项**。保存文稿，退出所有 PowerPoint 窗口再重新打开，进入 **PPT 增强** 选项卡。
- **先试编辑器** 在 Shader Studio 一栏点 **打开**。选 **示例 → 流动波形**，拖动 `amplitude` 改变波幅。按 Ctrl+S 保存草稿，之后可从 PowerPoint 打开编辑器并点 **恢复**。
- **检查安装状态** 再次运行 EXE，按 F5 刷新。修复、停用、卸载和连接信息在 **维护与诊断** 里。

支持 Windows x64 和 64 位桌面版 PowerPoint。GLSL 预览需要 WebView2 Runtime。界面跟随 PowerPoint 的显示语言，支持中文与英文，其他语言使用英文。切换 Office 语言后请重新打开 PowerPoint 和编辑器。

<details>
<summary>安装窗口与功能区</summary>

![安装窗口](docs/images/setup-zh-CN.png)

下图为早期版本的功能区。新版在“对象与选择”中增加了隐藏和恢复入口。

![早期版本的中文功能区](docs/images/ribbon-zh-CN.png)

</details>

## 编辑幻灯片

| 操作 | 使用方法 |
| --- | --- |
| 暂时移开遮挡物 | 选中形状后点 **隐藏所选**。打开 **本页隐藏对象**，按名称恢复单个对象或全部显示。 |
| 防止误改 | 锁定所选对象，再从 **本页锁定对象** 中按名称解锁。 |
| 让文本框随内容伸缩 | 点 **收紧文本框**。保留段落对齐、文字方向与旋转角度，文本框会随增删文字调整大小。 |
| 统一字体和颜色 | 从 **本文档字体** 复用字体，或把文稿中的颜色保存为主题色。**智能取色** 根据当前选区调用对应的 PowerPoint 吸管。 |
| 复用版式 | 指定一张模板页，随时从中取用样式。可把母版或版式中符合条件的形状生成为可编辑的页面对象。 |
| 写入动画 | 在 **插入 Shader** 中编译预览，选择封面，点 **写入幻灯片**。选中旧组件后用 **编辑 Shader** 修改。 |

## 在放映时调参数

打开 **示例 → 柔光**，把 `centerX` 和 `centerY` 分别绑定到圆盘的两条轴。先在属性窗格的 **试用控件** 中拖动，确认范围再放到幻灯片上。[按步骤创建第一个控件](docs/Shape-Slider.md)

编辑时控件是一组普通形状，可以移动和缩放。保存为 PPTX 即可，无需宏或 ActiveX。播放电脑也需要加载 PptEase 才能显示动态效果和响应操作。未加载时显示静态封面和控件形状。

[下载单页涂鸦示例](Samples/Graffiti/Graffiti-Sample.pptx?raw=true) | [查看文件](Samples/Graffiti/Graffiti-Sample.pptx)

该示例是作者单独分享的个人作品，权利归作者所有。公开展示不代表授权复制、改编或商用。

## 兼容性

- 自由画布仅在已适配的 Office 构建上启用。大幅移出页面时，画面裁剪和辅助线同步仍有限制。
- 锁定对象仍可能挡住下方对象的鼠标点击。可先隐藏上层对象再编辑。
- Shader 播放窗口跟随幻灯片。复杂前景遮挡、旋转、组合、对象动画和多屏放映建议提前在目标设备上检查。

## 从源码构建

在 Windows 上安装 .NET 9 SDK，使用系统的 .NET Framework 4.x 编译器生成 COM 宿主。在仓库根目录运行以下命令。

```powershell
.\build.ps1
.\test.ps1
.\build-standalone.ps1
```

目录版入口为 `publish/PptEase.exe`，单文件版为 `artifacts/single-exe/PptEase-Standalone.exe`。用 `--shader-studio` 可直接进入本地编辑器。插件源码采用 [GPL-3.0-only](LICENSE)。[技术实现与测试](docs/Architecture.md)

---

# English

[Download for Windows x64](https://github.com/dreamstring/PptEase/releases/latest) | [Shader Studio](docs/Shader-Studio.md#english) | [Controls](docs/Shape-Slider.md#english) | [Architecture](docs/Architecture.md#english)

PptEase adds tools for shapes, typography, colors and templates to the **PptEase** tab in PowerPoint. Use Shader Studio to create a live visual, then bind a slider or disk on the slide to adjust it during a presentation.

![Waves in Shader Studio with live preview and parameters](docs/images/shader-studio-en.png)

## Get started

Download the file ending in `win-x64-standalone.exe` from the [latest release](https://github.com/dreamstring/PptEase/releases/latest). It bundles the app, add-in and .NET 9 runtime. On first launch it extracts the files under your local application data folder.

- **Use PowerPoint** Choose **Install add-in** or **Update add-in**. Save your work, exit all PowerPoint windows and reopen PowerPoint. Select the **PptEase** tab.
- **Try the editor first** Choose **Open** next to Shader Studio. Pick **Examples → Waves** and drag `amplitude` to change the height of the waves. Press Ctrl+S to save a draft. Later, open the editor from PowerPoint and choose **Restore**.
- **Check the installation** Run the EXE again and press F5. Expand **Maintenance and diagnostics** to check the connection, repair, disable or remove the add-in.

The add-in requires Windows x64 and 64-bit desktop PowerPoint. GLSL previews require the WebView2 Runtime. The interface follows the PowerPoint display language. It supports Chinese and English, with English as the fallback. Reopen PowerPoint and the editor after changing the Office language.

<details>
<summary>Setup and ribbon</summary>

![Setup](docs/images/setup-en.png)

This earlier ribbon screenshot predates the hide and restore commands in the object group.

![English ribbon in an earlier version](docs/images/ribbon-en.png)

</details>

## Edit slides

| Task | How to do it |
| --- | --- |
| Reach a covered shape | Choose **Hide selection**. Open **Hidden objects** to show one item by name or restore all of them. |
| Prevent accidental edits | Lock the selection and use **Locked objects** to unlock an item by name. |
| Resize boxes with the text | Choose **Tighten text boxes**. The box grows and shrinks as you edit. Paragraph alignment, text direction and rotation are preserved. |
| Reuse type and color | Pick a font from **Document fonts** or save the presentation colors as a theme. **Smart eyedropper** chooses the PowerPoint eyedropper for the selection. |
| Reuse a layout | Designate a template slide to pick up its current styles. Generate editable slide objects from supported shapes on a master or layout. |
| Add a live visual | Choose **Insert Shader**, preview the result, select a poster and choose **Apply to slide**. To edit a component, select it and choose **Edit Shader**. |

## Adjust a visual during a slide show

Choose **Examples → Soft light**. Bind `centerX` and `centerY` to the two axes of a disk. Drag in **Try control** to check the range before placing the control on the slide. [Build your first control](docs/Shape-Slider.md#english)

In editing view each control is a group of standard shapes. Move or resize the group and save as PPTX. No macros or ActiveX are required. The presentation computer needs PptEase for live playback and interaction. Without it, PowerPoint displays the poster and the static control shapes.

[Download the one-slide graffiti sample](Samples/Graffiti/Graffiti-Sample.pptx?raw=true) | [View file](Samples/Graffiti/Graffiti-Sample.pptx)

The author shares this personal artwork separately and retains all rights. Public display does not grant permission to copy, adapt or use it commercially.

## Compatibility

- Free canvas runs only on supported Office builds. Clipping and guide alignment can vary far outside the slide.
- A locked object can still intercept clicks. Hide it temporarily to edit objects behind it.
- Shader playback uses a window that follows the slide. Check complex overlaps, rotation, groups, object animations and multi-display setups on the presentation computer.

## Build from source

Install the .NET 9 SDK on Windows. The COM host uses the .NET Framework 4.x compiler included with Windows. Run these commands from the repository root.

```powershell
.\build.ps1
.\test.ps1
.\build-standalone.ps1
```

The directory build starts at `publish/PptEase.exe`. The single-file build is `artifacts/single-exe/PptEase-Standalone.exe`. Pass `--shader-studio` to launch the local editor directly. The plug-in source is licensed under [GPL-3.0-only](LICENSE). [Architecture and testing](docs/Architecture.md#english)
