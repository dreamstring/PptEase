# Shader Studio

[English](#english)

在 PowerPoint 的“PPT 增强”选项卡选择 **插入 Shader**。要修改已有组件，单选它再点 **编辑 Shader**，或右键组件选择同名命令。编辑器在独立窗口中打开，可以一边看幻灯片一边修改草稿。

也可以直接运行单文件版，在 Shader Studio 一栏点 **打开**。本地模式可编辑、预览、保存和导出，无需先安装加载项。之后从 PowerPoint 打开编辑器，点 **恢复** 选择刚才的草稿。

![中文 Shader Studio](images/shader-studio-zh-CN.png)

将编辑器贴在 PowerPoint 旁边时，窄窗口会把代码和属性放在同一区域，预览留在下方。按 **F4** 在代码和属性之间切换，或点击预览上方的 **属性**、**代码**。拉宽窗口可以同时看到两栏。

从 **示例** 菜单可打开 **流动波形**、**柔光** 或 **双色渐变**。示例按当前 HLSL 或 GLSL 后端载入。已有编辑内容时会先询问，再把当前草稿保存在本机。

## 把一个数值做成滑块

1. 在新建的波形示例里找到 `float y = 0.44 + …`，只选中 `0.44`。
2. 点 **数值转滑块** 或按 Ctrl+Shift+P，输入参数名 `waveCenter`、最小值 `0`、最大值 `1`，点 **创建**。
3. 拖动右侧的 `waveCenter`，观察波形上下移动。也可以在数值框里按上下键微调，按住 Shift 加大步幅。直接输入时按 Enter 确认，按 Esc 取消。
4. 点参数名回到代码声明处。点参数名旁的还原按钮回到默认值。要撤销整次数值转换，立即按 Ctrl+Z。

![把波形位置 0.44 转成 waveCenter 滑块](images/shader-slider-zh-CN.png)

编辑器把所选数值替换为参数名，并在源码中添加一条声明。四个字段依次为名称、最小值、最大值和默认值。

```hlsl
// @param waveCenter 0 1 0.44
```

HLSL 编译器会补入自定义浮点变量。GLSL 需要同名的 `uniform float`，使用“数值转滑块”时会自动添加。请选取可以由运行时浮点参数替代的数值。数组长度、整数索引和要求编译期常量的位置可能无法使用滑块。

## 预览和封面

- 开启 **自动编译** 后，停止输入约 650 毫秒就会刷新。编译失败时保留上一次成功的画面，按 F8 定位错误。
- 拖动时间轴会暂停本地预览。逐帧步进按“输出”中的目标 FPS 计算。拖动分隔条调整预览和属性窗格大小，F11 可放大预览。
- 可在时间轴右侧输入秒数，按 Enter 跳转或按 Esc 取消。**输出** 页提供常用尺寸和 **交换宽高** 按钮。
- 点 **设为封面** 记下当前时间点。写入时会按这个时间点重新渲染静态封面，动画的播放起点保持不变。可在 **输出** 中转到封面或恢复首帧。
- **输出 → 导出当前帧 PNG** 按输出分辨率渲染当前帧，保留原始宽高比。每边可设为 16 到 2048 像素。导出图片不会改动幻灯片。

## 保存与放映

| 操作 | 保存或更新的内容 |
| --- | --- |
| 保存草稿 | 本机快照，包含源码、参数、贴图、封面时间和输出设置。后续自动保存另存一份。 |
| 恢复 | 显示最近 8 份草稿。可浏览 `%LOCALAPPDATA%\PptEase\ShaderDrafts`，最多保留 30 份。 |
| 打开源码 / 导出源码 | 支持 HLSL、FX、GLSL 和 FRAG。导出为 UTF-8 源码，贴图和调参值随草稿保存。 |
| 写入幻灯片 | 编译并创建或更新组件及其封面。记得在 PowerPoint 中保存文稿。 |
| 应用参数 / 写入参数 | 前者实时更新当前播放，后者把已有参数的数值写入文稿组件。增删参数后请重新写入幻灯片。 |

### 给参数绑定放映控件

1. 在 PowerPoint 打开的编辑器里点 **写入幻灯片**。新增参数也要先写入。
2. 点参数名旁的链接图标。**绑定** 页会选中这个参数。已绑定的图标会变成橙色，点圆盘或方形坐标的任一轴都能查看整组设置。
3. 选择控件类型和取值范围。滑块、复选框各用一个参数，圆盘和方形坐标各用两个不同的参数。
4. 在 **试用控件** 中拖动，确认范围。试用只改草稿，可以在写入幻灯片前完成。
5. 点 **新建并绑定**，或在 PowerPoint 中选中完整的控件组后点 **绑定所选**。在编辑视图里调整控件位置和大小，进入放映后拖动控件。

解除绑定会保留幻灯片上的控件形状。删除已绑定的参数并写入时，相关绑定也会解除。

## 快捷键

| 操作 | 按键 |
| --- | --- |
| 保存草稿 / 打开源码 / 导出源码 | Ctrl+S / Ctrl+O / Ctrl+Shift+S |
| 编译预览 / 数值转滑块 | Ctrl+Enter / Ctrl+Shift+P |
| 补全 / 切换行注释 | Ctrl+J 或 Ctrl+Space / Ctrl+/ |
| 查找 / 替换 / 转到行 | Ctrl+F / Ctrl+H / Ctrl+G |
| 下一处 / 上一处 | F3 / Shift+F3 |
| 下一个错误 / 上一个错误 | F8 / Shift+F8 |
| 播放或暂停预览 / 上一帧 / 下一帧 | F6 / Alt+← / Alt+→ |
| 显示或隐藏属性窗格，在窄窗口中切换代码和属性 | F4 |
| 放大预览 / 还原布局 | F11 / Esc |
| 缩放代码 / 恢复字号 / 快捷键列表 | Ctrl+滚轮 / Ctrl+0 / F1 |

[交互控件](Shape-Slider.md) | [技术实现](Architecture.md)

---

# English

On the **PptEase** tab in PowerPoint, choose **Insert Shader**. To edit an existing component, select it and choose **Edit Shader** on the ribbon or its context menu. The editor opens in a separate window so you can keep the slide in view.

To try the editor without installing the add-in, run the standalone executable and choose **Open** next to Shader Studio. You can edit, preview, save and export locally. Later, open the editor from PowerPoint and use **Restore** to bring the draft into that session.

![Shader Studio in English](images/shader-studio-en.png)

Place the editor beside PowerPoint. In a narrow window, code and properties share the area above the preview. Press **F4** or choose **Properties** or **Code** above the preview to switch between them. Widen the window to see both panes.

Open **Examples** to choose **Waves**, **Soft light** or **Two-color gradient** for the active HLSL or GLSL backend. If you have edits, the editor asks before replacing them and saves the current draft locally.

## Turn a number into a slider

1. In the starter wave example, select just `0.44` in `float y = 0.44 + …`.
2. Choose **Make slider** or press Ctrl+Shift+P. Enter `waveCenter` as the name, set the range from `0` to `1` and choose **Create**.
3. Drag `waveCenter` in the properties pane to move the wave up or down. Use the up and down arrows in the value box for small steps, or hold Shift for larger steps. When typing a value, press Enter to confirm or Esc to cancel.
4. Click the parameter name to jump to its declaration. Use the reset button beside it to restore the default. Press Ctrl+Z immediately after conversion to undo the whole edit.

![Turning the wave position 0.44 into a waveCenter slider](images/shader-slider-en.png)

The editor replaces the selected number with the parameter name and adds a declaration. The four fields give the name, minimum, maximum and default.

```hlsl
// @param waveCenter 0 1 0.44
```

The HLSL backend supplies the custom float declaration. GLSL needs a matching `uniform float`, which **Make slider** adds automatically. Pick a number that can be replaced with a runtime float. Array sizes, integer indices and other compile-time constants may not work.

## Preview and poster frames

- With **Auto-compile** on, the preview refreshes about 650 ms after you stop typing. A failed compile keeps the last good preview. Press F8 to jump to an error.
- Drag the timeline to pause and scrub. Frame stepping uses the target FPS under **Output**. Resize the preview and properties pane with the splitters, or press F11 to expand the preview.
- Enter a time in seconds to the right of the timeline. Press Enter to jump or Esc to cancel. **Output** includes size presets and a **Swap width and height** button.
- **Set poster** records the current time. Applying the draft renders a static cover at that time without moving the start of playback. Use **Output** to revisit the poster or reset it to the first frame.
- **Output → Export frame as PNG** renders at the configured resolution, independent of the preview size. Each dimension can range from 16 to 2048 pixels. Export leaves the slide unchanged.

## Saving and slide shows

| Action | Result |
| --- | --- |
| Save draft | Creates a local snapshot of the source, parameters, textures, poster time and output settings. Subsequent autosaves use another file. |
| Restore | Lists eight recent drafts. Browse up to 30 retained files in `%LOCALAPPDATA%\PptEase\ShaderDrafts`. |
| Open code / Export code | Open HLSL, FX, GLSL or FRAG files. Export writes UTF-8 source. Textures and adjusted values stay with the draft. |
| Apply to slide | Compiles and creates or updates the component and poster. Save the presentation in PowerPoint to keep the changes. |
| Apply values / Save values | Apply updates live playback. Save stores values for existing parameters in the component. Apply the full draft after adding or removing parameters. |

### Bind a slide-show control

1. In the editor opened from PowerPoint, choose **Apply to slide**. Apply the draft again after adding new parameters.
2. Click the link icon next to a parameter to select it in **Bindings**. An orange link marks a bound parameter. Either axis of a disk or square pad opens the settings for the pair.
3. Choose the control type and range. A slider or checkbox uses one parameter. A disk or square pad uses two different parameters.
4. Drag in **Try control** to check the range. You can do this before applying the draft to the slide. Only the draft changes.
5. Choose **Create and bind**, or select an entire control group in PowerPoint and choose **Bind selection**. Move and resize the group in editing view. Drag the control during the slide show.

Unbinding keeps the control shapes on the slide. Applying a draft that removes a bound parameter also clears the affected binding.

## Shortcuts

| Action | Keys |
| --- | --- |
| Save draft / Open code / Export code | Ctrl+S / Ctrl+O / Ctrl+Shift+S |
| Compile preview / Make slider | Ctrl+Enter / Ctrl+Shift+P |
| Complete / Toggle line comments | Ctrl+J or Ctrl+Space / Ctrl+/ |
| Find / Replace / Go to line | Ctrl+F / Ctrl+H / Ctrl+G |
| Next / previous match | F3 / Shift+F3 |
| Next / previous error | F8 / Shift+F8 |
| Play or pause / Previous frame / Next frame | F6 / Alt+← / Alt+→ |
| Show or hide properties, or switch panes in a narrow window | F4 |
| Expand preview / Restore layout | F11 / Esc |
| Zoom code / Reset zoom / Show shortcuts | Ctrl+wheel / Ctrl+0 / F1 |

[Interactive controls](Shape-Slider.md#english) | [Architecture](Architecture.md#english)
