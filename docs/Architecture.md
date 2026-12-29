# PptEase 技术实现

[English](#english) | [首页](../README.md) | [编辑器](Shader-Studio.md) | [交互控件](Shape-Slider.md)

## 1. 进程与职责

| 位置 | 入口 | 职责 |
| --- | --- | --- |
| PowerPoint 进程 | `Host/Connect.cs` | 加载 COM 宿主，提供功能区，读取选区、页面和形状，在 Office 线程上执行文稿操作 |
| 桌面程序 | `App/App.xaml.cs` | 安装维护、连接检查、Shader 编辑和本地预览 |
| 独立播放进程 | `--shader-runtime <PID>` | 跟踪当前 PowerPoint 窗口，渲染组件并处理控件输入 |
| 文稿 | `Shared/ShaderComponent.cs` 和 `ShaderPayload.cs` | 保存静态封面、源码、参数、绑定与贴图 |

普通 PPTX 自身保留封面和控件形状。动态画面来自本机播放进程，所以放映电脑需要加载 PptEase。关闭编辑器不会删除已经写入的组件。

## 2. 发布、安装与更新

`build.ps1` 先用 .NET Framework 4.x 的 64 位编译器构建 COM 宿主，再把 .NET 9 WPF 程序发布为自包含的 win-x64 目录。`build-standalone.ps1` 把目录、依赖和许可文件压缩后嵌入单文件启动器。发布裁剪只作用于启动器，WPF 应用保留完整依赖。

`Launcher/Program.cs` 以压缩包 SHA-256 作为缓存目录名。相同包的并发启动共用互斥量。首次解包成功后写入完成标志。再次启动会检查文件是否存在且长度正确，缺失或长度异常的文件经临时文件替换。长度检查无法发现等长内容损坏。

`App/SetupState.cs` 分别判断注册版本、PowerPoint 进程和实际已连接的宿主版本。`IntegrationInstaller.cs` 负责当前用户的 COM 注册与加载项设置，`MaintenanceDeployment.cs` 负责部署版本目录和复制校验。若 PowerPoint 仍加载旧 DLL，需要保存文稿并正常重启。可在维护窗口刷新状态，早先的诊断记录与当前连接状态分开显示。

## 3. 功能区与进程通信

`Host/Ribbon.xml` 嵌入宿主 DLL。`Connect.cs` 把命令回调交给对象、配色、模板和 Shader 模块。固定命令 ID 可供快速访问工具栏引用。大部分按钮用 Office 的 `imageMso`，`RibbonIcons.cs` 为四种交互控件提供各自的图标。共享语言资源位于 `Shared/Strings.en.xml`，显示语言不会改写文稿内容或 Shader 标识符。

每个 PowerPoint 进程提供 `PptEase-<PID>` 命名管道，允许当前 Windows 用户访问。请求和应答均为单行 UTF-8 JSON。宿主把 Office 操作调回 STA 线程。以下是连接探测请求。

```json
{"id":"1","op":"uiLanguage","payload":{}}
```

`App/HostClient.cs` 检查响应的 `id` 和 `ok`，从 `result` 或 `error` 读取结果。指定 PID 时只连接目标进程。未指定时可跳过无法建立连接的进程。连接成功后即使应答丢失，也不会把同一操作发送到另一个 PowerPoint 实例，因为首次请求可能已经改动文稿。

## 4. 选择、锁定与隐藏

`Host/Visibility.cs` 共用一套对象检查和批量更新逻辑。对象键包含宿主会话、文稿标识、SlideID 与形状层级。打开菜单时重建当前页列表，长列表按每组 24 项组织，同名对象附加区分信息。执行命令前重新核对目标，切换文稿或页面会使旧键失效。

批量操作在写入前记录原状态，使用一次 PowerPoint 撤销边界。中途失败时尝试恢复已经改动的对象。显示组合时保留组内原先隐藏的子项。隐藏后无法直接点选的对象可以从 **本页隐藏对象** 恢复。锁定只限制编辑，前景对象仍可能接收点击。

## 5. 文字、颜色和页面工具

- **收紧文本框** `Host/DocumentStyles.cs` 记录文字实际边界 `BoundLeft` 与 `BoundTop`，关掉自动换行并开启形状随文字调整。布局完成后用两次文字边界之差平移形状，保留段落对齐、原有换行、旋转和竖排方向。后续增删文字由 PowerPoint 自动调整框尺寸。
- **智能取色** 根据文本选区、文本框、线条或填充选择对应的 Office 吸管命令，通过 `CommandBars.ExecuteMso` 启动。字体和文档颜色从文稿内容收集，主题色映射到 Office 的 12 个槽位。
- **模板样式** `Host/TemplateStyles.cs` 将模板页 SlideID 写入文稿标记。展开菜单时读取源对象当前样式，应用时调用 Office 格式复制接口。
- **页面对象** `Host/PageObjects.cs` 根据母版或版式上的生成标记创建普通页面形状，并按来源去重。目前只支持不透明、纯色、无阴影且无文字的普通形状。

## 6. 自由画布

`NativeCanvas.cs` 在调用内部视图接口前核对 `ppcore.dll` 的哈希和入口字节。`CanvasInput.cs` 处理平移、滚轮与缩放，`CanvasFeature.cs` 负责启停。Office 更新后若版本校验不匹配，该功能不会启用。极端越界、裁剪和辅助线同步仍受原生视图限制。

## 7. Shader 在 PPTX 中的保存方式

组件对应一个有静态封面的原生形状。`Shared/ShaderComponent.cs` 定义后端、源码、参数、贴图、控件绑定、输出尺寸、帧率、封面时间和重新进入页面时的播放策略。`CoverTimeSeconds` 缺省为零，选择封面不改变动画起点。

`Shared/ShaderPayload.cs` 将 UTF-8 JSON 用 Deflate 压缩，转成十六进制，再按 200 个字符写入每个形状标记。Office 可能把标记转成大写，十六进制编码可保留原始字节。未压缩数据上限为 4 MiB。

每次更新使用新一代分块，写入后回读校验，再切换包含代次、块数和 SHA-256 的清单。清单切换前失败时仍可读取上一代。读取时检查缺块、校验值、组件版本和参数范围。

## 8. 编辑器与草稿

`--shader-studio` 启动本地编辑器。通过 PowerPoint 编辑组件时，`Host/ShaderComponents.cs` 使用 `--shader-component <PID> [key]` 指定文稿进程与目标。已有组件读取成功前禁用写入。

`StudioLayout.cs` 和 `StudioStyles.xaml` 管理命令区、属性窗格和预览。窄窗口切换代码和属性时保留 GPU 子窗口。`ShaderCodeEditor.cs` 基于 AvalonEdit，`ShaderLanguage.cs` 负责语法、补全、折叠与错误定位。`ExtractParameter.cs` 将数值替换与声明插入合并为一次撤销。HLSL 编译时注入自定义浮点参数，GLSL 需要对应的 `uniform float`。

`DraftPreviewHost.cs` 在新程序编译成功后才替换画面，丢弃落后的编译结果。`ShaderDraftStorage.cs` 把本地草稿保存在 `%LOCALAPPDATA%\PptEase\ShaderDrafts`，菜单显示最近 8 份，目录最多保留 30 份。写入幻灯片时从同一份快照编译源码并生成封面，再交由宿主更新形状。保存草稿、更新播放参数和写入文稿是三个独立操作。

## 9. GPU 播放

HLSL 由 `D3DShaderRenderer.cs` 编译为 `ps_5_0`，使用 Direct3D 11。时间、分辨率与浮点参数通过常量缓冲区更新，贴图绑定到采样资源。GLSL ES 由 `WebGlFrameRenderer.cs` 和 `preview.html` 经 WebView2 与 WebGL 执行。切换后端时需要对应语言的源码。

`GpuShaderRuntimeWindow.cs` 在有活动场景时约每 50 毫秒查询一次宿主，空闲时约每 150 毫秒一次。场景查询与渲染时钟分开。换页后过期的编译结果不能重新显示旧页面。`GpuSurfaceWindow.cs` 管理跟随 PowerPoint 的无激活呈现窗口。实时 HLSL 播放可直接在 GPU 上呈现，静态封面与图片导出需要读回像素。

呈现窗口独立于 PowerPoint 的对象合成顺序。复杂遮挡、旋转、组合、动画或多屏环境可能影响显示，部分场景会回退到封面。

## 10. 控件布局与输入

`Host/ControlLayout.cs` 优先在目标下方和右侧寻找空位。空间不足时按重叠面积选择位置，只调整新对象。控件由原生形状组合，绑定记录组件、轨道和游标的标识。编辑视图中可以移动或缩放整组。

`ControlPreview.cs` 把试用操作送到草稿。`ShapeSliderWindow.cs` 在预览或放映时接收实际输入。滑块映射一个连续范围，复选框取两个端值，方形坐标分别映射两轴，圆盘把坐标限制在圆内。输入先更新当前渲染值，再合并发送到宿主。短期保留本地值以免较旧的轮询结果把游标拉回。切页、重建组件或重新组合后须核对绑定指向的标识。

## 11. 验证

在仓库根目录运行 `.\test.ps1`，覆盖宿主协议、功能区、颜色、解锁菜单、COM 接口、语言资源、页面对象、组件结构和标记存储。可通过 `-OpenXmlAssembly` 指定本机 `DocumentFormat.OpenXml.dll`，增加中英文功能区与动态菜单的结构检查。

目录版支持以下独立测试。结果和截图会写到命令指定的位置。

```powershell
.\publish\PptEase.exe --setup-ui-test setup.png
.\publish\PptEase.exe --shader-editor-test editor.json
.\publish\PptEase.exe --shader-workspace-test workspace.png
.\publish\PptEase.exe --shader-gpu-surface-test surface.json
.\publish\PptEase.exe --shader-lifecycle-test lifecycle.json
```

用环境变量 `PPTEASE_UI_LANGUAGE` 选择 `zh-CN` 或 `en`。离屏界面测试使用模拟的安装状态和文稿宿主，GPU 测试调用本机渲染设备。发布前还应在目标 Office 环境检查原生菜单、撤销、放映输入和多屏位置。

---

# English

[Home](../README.md#english) | [Editor](Shader-Studio.md#english) | [Controls](Shape-Slider.md#english)

## 1. Processes and responsibilities

| Location | Entry point | Responsibilities |
| --- | --- | --- |
| PowerPoint process | `Host/Connect.cs` | Loads the COM add-in, supplies the ribbon and handles selections, slides and shapes on the Office thread |
| Desktop app | `App/App.xaml.cs` | Installs and maintains the add-in, checks the connection and runs the editor and local preview |
| Playback process | `--shader-runtime <PID>` | Follows one PowerPoint instance, renders components and handles input |
| Presentation | `Shared/ShaderComponent.cs` and `ShaderPayload.cs` | Holds posters, source, parameters, bindings and textures |

A regular PPTX retains the poster and control shapes. Live rendering requires PptEase on the presentation computer. Closing the editor leaves components already applied to the slide in place.

## 2. Packaging, installation and updates

`build.ps1` compiles the COM host using the 64-bit .NET Framework 4.x compiler and publishes the .NET 9 WPF app as a self-contained win-x64 directory. `build-standalone.ps1` compresses the directory, dependencies and licenses and embeds the archive in a single-file launcher. Trimming applies only to the launcher.

`Launcher/Program.cs` uses the archive's SHA-256 as the cache directory name. Concurrent launches of the same package share a mutex. The first successful extraction writes a completion marker. Later launches check file presence and length, replacing missing or incorrectly sized files via temporary files. This length check cannot detect corruption that preserves the file size.

`App/SetupState.cs` distinguishes registration, running PowerPoint processes and the actual loaded host build. `IntegrationInstaller.cs` manages per-user COM and add-in registration. `MaintenanceDeployment.cs` deploys and checks the versioned files. If PowerPoint still has an earlier DLL loaded, save your work and restart PowerPoint. Refresh the maintenance window to check the connection separately from earlier diagnostics.

## 3. Ribbon and communication

`Host/Ribbon.xml` is embedded in the host DLL. `Connect.cs` dispatches callbacks to the object, color, template and shader modules. Stable command IDs support Quick Access Toolbar shortcuts. Most commands use Office `imageMso` icons. `RibbonIcons.cs` supplies a distinct icon for each of the four control types. `Shared/Strings.en.xml` contains shared translations. Switching languages leaves slide content and shader identifiers unchanged.

Each PowerPoint instance serves a named pipe called `PptEase-<PID>` for the current Windows user. Each request and reply is one UTF-8 JSON line. The host sends Office operations back to its STA thread. A connection probe looks like this.

```json
{"id":"1","op":"uiLanguage","payload":{}}
```

`App/HostClient.cs` checks the response ID and `ok` flag, then reads `result` or `error`. With a target PID, the client connects only to that instance. Without one, it can skip unavailable processes. After a connection succeeds, the client never replays an operation in another process if the reply is lost. The first host may already have changed the presentation.

## 4. Selection, locking and visibility

`Host/Visibility.cs` handles target validation and batch updates. Object keys include the session, presentation identity, slide ID and shape path. Menus rebuild when opened, group long lists into sets of 24 and disambiguate duplicate names. The host validates the targets again before an edit. Changing the presentation or slide invalidates stale keys.

Batch operations record the previous state, start a single PowerPoint undo boundary and attempt to restore changed objects after a partial failure. Showing a group preserves the hidden state of its children. Use **Hidden objects** to recover shapes you can no longer select. A locked foreground object can still receive clicks.

## 5. Text, color and slide tools

- **Tighten text boxes** records the rendered `BoundLeft` and `BoundTop` in `Host/DocumentStyles.cs`, disables automatic wrapping and fits the shape to its text. After layout, the change in the rendered text bounds determines the position correction. Paragraph alignment, explicit line breaks, rotation and vertical text are preserved. PowerPoint handles later resizing as the text changes.
- **Smart eyedropper** selects the Office command for the text range, text box, line or fill and calls `CommandBars.ExecuteMso`. Fonts and colors come from the presentation. Theme extraction maps colors to the 12 Office theme slots.
- **Template styles** use a template slide ID stored in presentation tags by `Host/TemplateStyles.cs`. The menu reads the current source objects and applies formatting using Office methods.
- **Page objects** use generation markers on a master or layout. `Host/PageObjects.cs` creates ordinary slide shapes and tracks their origin to avoid duplicates. Supported source shapes have an opaque solid fill, no text and no shadow.

## 6. Free canvas

`NativeCanvas.cs` verifies the hash of `ppcore.dll` and the entry bytes before calling internal view functions. `CanvasInput.cs` handles panning, wheel input and zoom. `CanvasFeature.cs` controls activation. An unrecognized Office build disables this feature. Clipping and guide alignment far beyond the slide depend on the native view.

## 7. Storing shaders in PPTX

A component uses a native shape with a static poster. `Shared/ShaderComponent.cs` defines the backend, source, parameters, textures, bindings, output size, frame rate, poster time and playback policy on slide re-entry. `CoverTimeSeconds` defaults to zero. Choosing a different poster leaves the start of playback unchanged.

`Shared/ShaderPayload.cs` compresses UTF-8 JSON with Deflate, encodes the bytes as hex and splits them into 200-character shape tags. Hex preserves the original bytes even if Office uppercases tag values. The uncompressed payload limit is 4 MiB.

An update writes a fresh generation of chunks and reads them back before switching the manifest. The manifest records the generation, chunk count and SHA-256. A failure before the switch leaves the previous generation readable. Loading checks for missing chunks, checksum errors, schema versions and invalid parameter ranges.

## 8. Editor and drafts

`--shader-studio` starts a local editor. From PowerPoint, `Host/ShaderComponents.cs` passes `--shader-component <PID> [key]` to identify the host and target. Writes stay disabled until an existing component loads successfully.

`StudioLayout.cs` and `StudioStyles.xaml` lay out the command bar, properties and preview. Switching between code and properties in a narrow window keeps the GPU child window mounted. `ShaderCodeEditor.cs` uses AvalonEdit. `ShaderLanguage.cs` supplies highlighting, completions, folding and error locations. `ExtractParameter.cs` groups number replacement and declaration insertion into one undo operation. HLSL compilation injects custom float parameters. GLSL requires matching `uniform float` declarations.

`DraftPreviewHost.cs` swaps in a new program only after a successful compile and discards stale results. `ShaderDraftStorage.cs` keeps local drafts in `%LOCALAPPDATA%\PptEase\ShaderDrafts`. The menu lists the latest eight and the directory retains up to 30. Applying a draft compiles the source and renders the poster from the same snapshot before the host updates the shape. Draft storage, live updates and document writes are separate operations.

## 9. GPU playback

`D3DShaderRenderer.cs` compiles HLSL to `ps_5_0` for Direct3D 11. Constant buffers carry time, resolution and floating-point parameters. Textures bind as shader resources. `WebGlFrameRenderer.cs` and `preview.html` run GLSL ES through WebView2 and WebGL. Each backend needs source in its own language.

`GpuShaderRuntimeWindow.cs` polls the host about every 50 ms with an active scene and every 150 ms when idle. Rendering runs on a separate clock. After a slide change, stale compilation results cannot bring an old scene back. `GpuSurfaceWindow.cs` manages a non-activating surface that follows PowerPoint. Live HLSL playback can present directly on the GPU. Poster creation and image export read pixels back.

The playback surface is separate from PowerPoint's shape compositor. Complex overlaps, rotation, groups, animation and multiple displays can affect placement and visibility. Some configurations fall back to the poster.

## 10. Control placement and input

`Host/ControlLayout.cs` looks for a free slot below or beside the target. If space is tight, it scores candidates by overlap and moves only the new object. Controls are groups of native shapes. A binding identifies its component, track and thumb. Move or resize the whole group in editing view.

`ControlPreview.cs` sends trial input to the draft. `ShapeSliderWindow.cs` handles live input during preview or a show. A slider maps a continuous range, a checkbox selects an endpoint, a square pad maps each axis independently and a disk constrains the position to a circle. Input updates the rendered values first and batches updates to the host. Short-lived local overrides prevent a stale poll from pulling the thumb back. Check shape IDs after copying a control, rebuilding a component or regrouping shapes.

## 11. Verification

From the repository root, run `.\test.ps1` for the host protocol, ribbon, color tools, unlock menu, COM interfaces, localization, page objects, component schema and tag storage. Pass a local `DocumentFormat.OpenXml.dll` to `-OpenXmlAssembly` for additional checks of both languages and the dynamic menus.

The directory build also provides these standalone checks. Each path specifies where to write the result or screenshot.

```powershell
.\publish\PptEase.exe --setup-ui-test setup.png
.\publish\PptEase.exe --shader-editor-test editor.json
.\publish\PptEase.exe --shader-workspace-test workspace.png
.\publish\PptEase.exe --shader-gpu-surface-test surface.json
.\publish\PptEase.exe --shader-lifecycle-test lifecycle.json
```

Set `PPTEASE_UI_LANGUAGE` to `zh-CN` or `en`. Off-screen UI checks simulate installation state and the document host. GPU checks use the local graphics device. Native menus, undo, slide-show input and multi-display placement still need checks in the target Office environment.
