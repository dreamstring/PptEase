# 交互控件

[English](#english) | [Shader Studio](Shader-Studio.md) | [首页](../README.md)

控件在编辑视图里是一组 PowerPoint 形状。调整位置和大小时选中整组。要试手感，可以先在 Shader Studio 的 **绑定** 页拖动，放映时再直接操作幻灯片。

## 让圆盘控制光点

1. 在 PowerPoint 里选 **PPT 增强 → 插入 Shader**，再选 **示例 → 柔光**。
2. 打开右侧的 **绑定** 页，选择 **圆盘**。X 轴选 `centerX`，Y 轴选 `centerY`，范围都设为 `0` 到 `1`。
3. 在 **试用控件** 里拖动圆点，观察本地预览。它只改变草稿。需要到达四角时，把类型换成 **方形坐标**。
4. 点 **写入幻灯片**。回到 **绑定** 页，检查参数和范围，点 **新建并绑定**。如果幻灯片上已经有同类型控件，选中整组后点 **绑定所选**。
5. 在 PowerPoint 中摆好控件，按 Shift+F5 从当前页放映，拖动圆点。退出放映后保存文稿。

下图为 **流动波形** 示例。同一个圆盘也可以横向调频率、纵向调波幅。两个轴的范围可以不同。

![频率与波幅分别绑定到圆盘的 X 轴和 Y 轴](images/shader-control-zh-CN.png)

## 选择控件

| 控件 | 参数 | 适合的操作 |
| --- | --- | --- |
| 滑块 | 一个连续值 | 调快慢、半径或亮度 |
| 复选框 | 一个值的两个端点 | 在关和开之间切换 |
| 圆盘 | 两个不同的值 | 限制在圆形范围内，控制方向和强弱 |
| 方形坐标 | 两个不同的值 | 独立控制两轴，可以同时到达两个极值 |

**试用控件** 获得焦点后，方向键按量程的 1% 微调，按住 Shift 改为 10%。空格切换复选框。键盘操作适用于属性窗格中的试用区。

## 保存与排查

- **新建并绑定** 不可用时，确认是从 PowerPoint 打开的编辑器，并已把当前参数声明写入幻灯片。两条轴要选择不同的参数，最小值要小于最大值。
- 想先排版时，可以用 **插入交互控件** 放置形状。之后选中 Shader 并点 **编辑 Shader**，在 PowerPoint 再选完整的控件组进行绑定。
- **应用参数** 更新当前播放，**写入参数** 保存已有参数的值。修改源码、增删参数或更换封面后请用 **写入幻灯片**，最后保存 PPTX。
- 解除绑定会留下控件形状。跨页复制、取消组合或重新组合后，形状标识可能变化。如果控件不再响应，请检查绑定并重新选择控件组。
- 放映电脑需要加载 PptEase。未加载时，PPTX 仍保留静态封面和控件形状。

---

# English

[Shader Studio](Shader-Studio.md#english) | [Home](../README.md#english)

In editing view, a control is a group of PowerPoint shapes. Move or resize the entire group. Try the interaction in the **Bindings** pane of Shader Studio before using the control on the slide during a show.

## Move a light with a disk

1. In PowerPoint, choose **PptEase → Insert Shader**, then **Examples → Soft light**.
2. Open **Bindings** on the right. Choose **Disk**, set X to `centerX` and Y to `centerY`, and use `0` to `1` for both ranges.
3. Drag the dot in **Try control** and watch the local preview. Only the draft changes. To reach all four corners, choose **Square pad** instead.
4. Choose **Apply to slide**. Return to **Bindings**, check the axes and ranges and choose **Create and bind**. To reuse an existing control of the same type, select the whole group in PowerPoint and choose **Bind selection**.
5. Position the control in PowerPoint. Press Shift+F5 to present the current slide and drag the dot. Exit the show and save the presentation.

In the **Waves** example below, the disk adjusts frequency horizontally and amplitude vertically. The two axes can use different ranges.

![A disk with frequency on X and amplitude on Y](images/shader-control-en.png)

## Choose a control

| Control | Parameters | Use it for |
| --- | --- | --- |
| Slider | One continuous value | Speed, radius or brightness |
| Checkbox | Two endpoints of one value | Switching an effect on and off |
| Disk | Two distinct values | Direction and strength within a circular boundary |
| Square pad | Two distinct values | Independent axes with access to all four corners |

With focus in **Try control**, use the arrow keys to move by 1% of the range or Shift+arrow for 10%. Press Space to toggle a checkbox. These shortcuts apply to the trial area in the properties pane.

## Save and troubleshoot

- If **Create and bind** is unavailable, open the editor from PowerPoint and apply the current parameter declarations to the slide. Choose distinct parameters for the axes and a minimum below the maximum.
- To lay out controls first, use **Insert control**. Select the shader and choose **Edit Shader**, then select the entire control group in PowerPoint to bind it.
- **Apply values** updates playback. **Save values** stores the values of existing parameters. Use **Apply to slide** after changing code, adding or removing parameters or choosing a new poster. Save the PPTX in PowerPoint.
- Removing a binding leaves the shapes in place. Copying across slides, ungrouping or regrouping can change shape IDs. Check the binding and select the group again if it stops responding.
- Load PptEase on the presentation computer for live interaction. Otherwise PowerPoint displays the static poster and control shapes.
