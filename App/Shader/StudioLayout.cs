using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private readonly TextBlock backendLabel = new() { FontWeight=FontWeights.SemiBold, VerticalAlignment=VerticalAlignment.Center };
    private readonly TextBlock caretLabel = new() { VerticalAlignment=VerticalAlignment.Center, Foreground=Muted };
    private readonly TabControl propertiesTabs = new();
    private readonly List<Button> hostCommands = [];
    private readonly DockPanel root = new() { Background=StudioColors.Frame };
    private readonly Grid workspace = new() { Margin=new Thickness(8,7,8,0) };
    private FrameworkElement ribbon = null!;
    private Button issueCommand = null!, undoCommand = null!, redoCommand = null!;
    private readonly ColumnDefinition railColumn = new() { Width=new GridLength(302), MinWidth=280, MaxWidth=490 };
    private readonly ColumnDefinition splitterColumn = new() { Width=new GridLength(7) };
    private readonly GridSplitter railDivider = new() { HorizontalAlignment=HorizontalAlignment.Stretch, ResizeDirection=GridResizeDirection.Columns };
    private readonly Border propertyPane = new() { Background=Brushes.White, Padding=new Thickness(14,10,14,8) };
    private readonly CheckBox autoPreview = new() { Content=L.T("自动编译"), IsChecked=true, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(10,0,6,0) };
    private GridLength openWidth = new(302), openHeight;
    private readonly List<TextBlock> smallCaptions = [], largeCaptions = [];
    private Button paneButton = null!;
    private bool compact, compactProperties, wideProperties=true;
    private readonly Grid split = new();
    private readonly DockPanel source = new() { Background=Brushes.White };
    private readonly GridSplitter divider = new() { HorizontalAlignment=HorizontalAlignment.Stretch, ResizeDirection=GridResizeDirection.Rows };
    private Button expandPreview = null!;
    private bool previewExpanded;

    private void BuildWorkspace()
    {
        Title = localOnly ? L.T("Shader Studio（本地草稿）") : "Shader Studio (PowerPoint)";
        // WPF reports the usable desktop in device-independent pixels, excluding the taskbar.
        var area=SystemParameters.WorkArea;
        MinWidth=Math.Min(500,area.Width); MinHeight=Math.Min(520,area.Height);
        Width=Math.Clamp(area.Width-24,MinWidth,1220);
        Height=Math.Clamp(area.Height-24,MinHeight,808);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=StudioColors.Frame; Foreground=Ink;
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"); FontSize=13;
        UseLayoutRounding = true;
        InstallStudioTheme();
        Content = root;
        ribbon = BuildCommandBar();
        DockPanel.SetDock(ribbon, Dock.Top);
        root.Children.Add(ribbon);
        var footer = new DockPanel { Margin=new Thickness(12,4,10,4), MinHeight=24 };
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);
        var zoom = new StackPanel { Orientation=Orientation.Horizontal };
        DockPanel.SetDock(zoom,Dock.Right);
        zoom.Children.Add(caretLabel);
        zoom.Children.Add(Tool("\uE738",L.T("缩小代码"),()=>code.Zoom(-1)));
        var zoomLabel = new Button { Background=Brushes.Transparent, BorderThickness=new Thickness(0), Width=44, Padding=new Thickness(0), ToolTip=L.T("重置缩放") };
        void UpdateZoom() => zoomLabel.Content = $"{code.FontSize/14:P0}";
        zoomLabel.Click += (_,_) => code.Zoom(0);
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(FontSizeProperty,typeof(ShaderCodeEditor))
            .AddValueChanged(code,UpdateOnZoom);
        void UpdateOnZoom(object? sender, EventArgs args) => UpdateZoom();
        Closed += (_,_) => System.ComponentModel.DependencyPropertyDescriptor.FromProperty(FontSizeProperty,typeof(ShaderCodeEditor))
            .RemoveValueChanged(code,UpdateOnZoom);
        UpdateZoom();
        zoom.Children.Add(zoomLabel);
        zoom.Children.Add(Tool("\uE710",L.T("放大代码"),()=>code.Zoom(1)));
        footer.Children.Add(zoom);
        retryLoad=WorkspaceButton(L.T("重新读取"),OpenTarget);
        retryLoad.Visibility=Visibility.Collapsed;
        footer.Children.Add(retryLoad);
        status.Foreground=Muted;
        status.Text = localOnly ? L.T("本地模式。可导出源码，或从 PowerPoint 恢复草稿。") : L.T("草稿保存在本机。选择“写入幻灯片”才会应用源码。");
        footer.Children.Add(new ScrollViewer { Content=status, MaxHeight=68, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,10,0) });

        workspace.Children.Add(coverHost);
        root.Children.Add(workspace);
        workspace.ColumnDefinitions.Add(new ColumnDefinition { MinWidth=465 });
        workspace.SizeChanged+=(_,_)=>AdaptWorkspace();
        workspace.ColumnDefinitions.Add(splitterColumn);
        workspace.ColumnDefinitions.Add(railColumn);
        split.RowDefinitions.Add(new RowDefinition { Height=new GridLength(56,GridUnitType.Star), MinHeight=170 });
        split.RowDefinitions.Add(new RowDefinition { Height=new GridLength(7) });
        split.RowDefinitions.Add(new RowDefinition { Height=new GridLength(44,GridUnitType.Star), MinHeight=146 });
        workspace.Children.Add(split);
        split.Children.Add(source);
        var sourceBar = new DockPanel { Margin=new Thickness(12,3,6,3) };
        var tools = new StackPanel { Orientation=Orientation.Horizontal };
        tools.Children.Add(sliderCommand);
        tools.Children.Add(autoPreview);
        tools.Children.Add(Tool("\uE721",L.T("查找"),()=>OpenSearch(SearchMode.Find),"Ctrl+F"));
        tools.Children.Add(Tool("\uE8AB",L.T("替换"),()=>OpenSearch(SearchMode.Replace),"Ctrl+H"));
        tools.Children.Add(Tool("\uE8A7",L.T("转到行"),()=>OpenSearch(SearchMode.GoTo),"Ctrl+G"));
        DockPanel.SetDock(tools,Dock.Right); sourceBar.Children.Add(tools);
        backendLabel.Text=component.Backend;
        sourceBar.Children.Add(backendLabel);
        var header = new Border { Child=sourceBar, BorderBrush=StudioColors.Rule, BorderThickness=new Thickness(0,0,0,1) };
        DockPanel.SetDock(header,Dock.Top);
        source.Children.Add(header);
        SetupSearch(source);
        SetupSliderCommand(source);
        source.Children.Add(code);
        Grid.SetRow(divider,1);
        split.Children.Add(divider);
        SetupDraftPreview(split);
        SetupEditorTools();
        Grid.SetColumn(railDivider,1);
        workspace.Children.Add(railDivider);
        Grid.SetColumn(propertyPane,2);
        workspace.Children.Add(propertyPane);
        BuildProperties();
        UpdatePanes();
        RefreshParameterPanel(true);
        RefreshTextures();
        UpdateHostCommands();
        baselineDraft=CaptureDraft();
    }

    private void TogglePreviewSize()
    {
        var row = split.RowDefinitions[0];
        if (!previewExpanded)
        {
            CancelSlider();
            if (searchBar.Visibility==Visibility.Visible) CloseSearch();
            openHeight=row.Height;
        }
        previewExpanded=!previewExpanded;
        row.MinHeight=previewExpanded?0:170;
        row.Height=previewExpanded?new GridLength(0):openHeight;
        split.RowDefinitions[1].Height=new GridLength(previewExpanded?0:7);
        divider.Visibility=previewExpanded?Visibility.Collapsed:Visibility.Visible;
        UpdatePanes();
        expandPreview.Content=Glyph(previewExpanded?"\uE73F":"\uE740");
        string label=previewExpanded?L.T("还原分栏"):L.T("放大预览");
        expandPreview.ToolTip=label+" (F11)";
        AutomationProperties.SetName(expandPreview,label);
        if (!previewExpanded && source.Visibility==Visibility.Visible) code.TextArea.Focus();
    }

    private void AdaptWorkspace()
    {
        double width=workspace.ActualWidth;
        if (width<1) return;
        bool narrow=width<770;
        railColumn.MaxWidth=Math.Clamp(width-475,280,490);
        if (compact==narrow) return;
        // Move the properties only. The preview's native GPU window must stay attached.
        compact=narrow;
        if (compact)
        {
            if (wideProperties) openWidth=railColumn.Width;
            compactProperties=propertyPane.IsKeyboardFocusWithin;
            workspace.Children.Remove(propertyPane);
            Grid.SetColumn(propertyPane,0);
            split.Children.Add(propertyPane);
        }
        else
        {
            split.Children.Remove(propertyPane);
            Grid.SetColumn(propertyPane,2);
            workspace.Children.Add(propertyPane);
        }
        UpdatePanes();
    }

    private void UpdatePanes()
    {
        bool side=!compact && wideProperties;
        railColumn.MinWidth=side?280:0;
        if (!side) railColumn.Width=new GridLength(0);
        else if (railColumn.Width.Value==0) railColumn.Width=openWidth;
        splitterColumn.Width=new GridLength(side?7:0);
        railDivider.Visibility=side?Visibility.Visible:Visibility.Collapsed;
        bool showAbove=compact && compactProperties && !previewExpanded;
        propertyPane.Visibility=side || showAbove ? Visibility.Visible : Visibility.Collapsed;
        source.Visibility=previewExpanded || showAbove ? Visibility.Collapsed : Visibility.Visible;
        paneButton.Width=compact ? double.NaN : 30;
        paneButton.Padding=compact ? new Thickness(8,0,8,0) : new Thickness(0);
        paneButton.Content=compact ? (showAbove?L.T("代码"):L.T("属性"))+"  F4" : Glyph("\uE8A0");
    }

    private void ToggleProperties()
    {
        if (compact)
        {
            if (previewExpanded) { compactProperties=false; TogglePreviewSize(); }
            compactProperties=!compactProperties;
        }
        else
        {
            if (wideProperties) openWidth=railColumn.Width;
            wideProperties=!wideProperties;
        }
        UpdatePanes();
        if (propertyPane.Visibility==Visibility.Collapsed && !previewExpanded) code.TextArea.Focus();
    }

    private void ShowCode()
    {
        if (previewExpanded) TogglePreviewSize();
        if (!compact || !compactProperties) return;
        compactProperties=false;
        UpdatePanes();
    }

    private Task ApplyHistory(bool redo)
    {
        ShowCode();
        if (redo) code.Redo(); else code.Undo();
        code.TextArea.Focus();
        return Task.CompletedTask;
    }

    private void UpdateHostCommands()
    {
        workspace.IsEnabled=ribbon.IsEnabled=targetReady;
        workspace.Visibility=targetReady?Visibility.Visible:Visibility.Hidden;
        foreach (var command in hostCommands) command.IsEnabled=key!=null && !localOnly && targetReady;
    }

    private FrameworkElement BuildCommandBar()
    {
        var groups = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(3,4,3,3) };
        void Group(string title, params UIElement[] buttons)
        {
            var group = new StackPanel { Margin=new Thickness(5,0,5,0) };
            var body = new StackPanel { Orientation=Orientation.Horizontal, Height=56, HorizontalAlignment=HorizontalAlignment.Center };
            foreach (var button in buttons) body.Children.Add(button);
            group.Children.Add(body);
            group.Children.Add(new TextBlock { Text=title, Foreground=Muted, FontSize=11.5, HorizontalAlignment=HorizontalAlignment.Center, Margin=new Thickness(0,2,0,0) });
            if (groups.Children.Count>0) groups.Children.Add(new Border { Width=1, Margin=new Thickness(0,4,0,2), Background=StudioColors.Rule });
            groups.Children.Add(group);
        }
        Button Command(string icon,string label,Func<Task> run,string? hint=null,bool small=false,bool needsTarget=false,Brush? tint=null)
        {
            var body = new StackPanel { Orientation=small?Orientation.Horizontal:Orientation.Vertical, VerticalAlignment=VerticalAlignment.Center };
            body.Children.Add(Glyph(icon,small?15:21,tint??Ink));
            var caption=new TextBlock { Text=label, FontSize=12.5, VerticalAlignment=VerticalAlignment.Center, Margin=small?new Thickness(6,0,0,0):new Thickness(0,5,0,0) };
            (small ? smallCaptions : largeCaptions).Add(caption);
            body.Children.Add(caption);
            var button = new Button { Content=body, Padding=new Thickness(5,1,5,1), Background=Brushes.Transparent, BorderThickness=new Thickness(0),
                HorizontalContentAlignment=small?HorizontalAlignment.Left:HorizontalAlignment.Center, Height=small?27:55,
                ToolTip=hint?.StartsWith("Ctrl+") == true || hint=="F8" ? $"{label} ({hint})" : hint??label };
            AutomationProperties.SetName(button,label);
            button.Click += async (_,_)=>await Run(run);
            if (needsTarget) hostCommands.Add(button);
            return button;
        }
        static StackPanel Pair(Button a, Button b) => new() { Children={a,b} };
        Group(L.T("草稿"),
            Command("\uE74E",L.T("保存草稿"),SaveDraftCommand,"Ctrl+S",tint:Brushes.SlateBlue),
            restoreButton=Command("\uE81C",L.T("恢复")+" ▾",ShowRecentDrafts,L.T("恢复草稿")),
            exampleButton=Command("\uE8B9",L.T("示例")+" ▾",ShowExamples,L.T("从示例开始")),
            Pair(Command("\uE8E5",L.T("打开源码"),OpenSource,"Ctrl+O",small:true),
                 Command("\uE792",L.T("导出源码"),ExportSource,"Ctrl+Shift+S",small:true)));
        Group(L.T("代码编辑"),
            Pair(undoCommand=Command("\uE7A7",L.T("撤销"),()=>ApplyHistory(false),"Ctrl+Z",small:true),
                 redoCommand=Command("\uE7A6",L.T("重做"),()=>ApplyHistory(true),"Ctrl+Y",small:true)),
            Pair(Command("\uE90A",L.T("注释"),()=>{code.ToggleComment();code.TextArea.Focus();return Task.CompletedTask;},"Ctrl+/",small:true),
                 Command("\uE8D2",L.T("自动换行"),()=>{code.WordWrap=!code.WordWrap;return Task.CompletedTask;},small:true)));
        Group(L.T("本地预览"),
            Command("\uE768",L.T("编译预览"),CompileDraft,"Ctrl+Enter",tint:StudioColors.Valid),
            issueCommand=Command("\uEA39",L.T("定位错误"),()=>{NextIssue();return Task.CompletedTask;},"F8",tint:StudioColors.Error));
        issueCommand.IsEnabled=false;
        void HistoryChanged()
        {
            undoCommand.IsEnabled=code.CanUndo;
            redoCommand.IsEnabled=code.CanRedo;
        }
        code.Document.UndoStack.PropertyChanged+=(_,_)=>HistoryChanged();
        HistoryChanged();
        if (!localOnly)
        {
            Group("PowerPoint",
                Command("\uE8A5",L.T("写入幻灯片"),CompileAndApply,L.T("编译并写入幻灯片"),tint:Accent),
                Pair(Command("\uE768",L.T("播放"),()=>SetPlayback(true),L.T("PPT 播放"),small:true,needsTarget:true),
                     Command("\uE769",L.T("暂停"),()=>SetPlayback(false),L.T("PPT 暂停"),small:true,needsTarget:true)),
                Pair(Command("\uE9E9",L.T("应用参数"),ApplyLiveParameters,L.T("应用参数到 PPT"),true,true),
                     Command("\uE74E",L.T("写入参数"),SaveParameters,L.T("写入组件参数"),true,true)));
        }
        Group(L.T("工具"),
            Pair(Command("\uE8AB",L.T("切换后端"),SwitchBackend,L.T("切换后端并重置源码"),true),
                 localOnly ? Command("\uE946",L.T("快捷键"),ShowKeys,small:true)
                           : Command("\uE9D9",L.T("诊断"),ReadPlaybackStatus,L.T("播放诊断"),small:true,needsTarget:true)));
        var bar=new Border { Background=Brushes.White, BorderBrush=StudioColors.Rule, BorderThickness=new Thickness(0,0,0,1),
            Child=new ScrollViewer { Content=groups, VerticalScrollBarVisibility=ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility=ScrollBarVisibility.Auto } };
        bar.SizeChanged+=(_,_)=>{
            foreach (var caption in smallCaptions)
                caption.Visibility=bar.ActualWidth<(localOnly?770:1000)?Visibility.Collapsed:Visibility.Visible;
            foreach (var caption in largeCaptions)
                caption.Visibility=bar.ActualWidth<(localOnly?505:690)?Visibility.Collapsed:Visibility.Visible;
        };
        return bar;
    }

    private void BuildProperties()
    {
        var rail = new DockPanel();
        propertyPane.Child=rail;
        var title = new DockPanel();
        var close = Tool("\uE711",L.T("隐藏属性窗格"),ToggleProperties);
        DockPanel.SetDock(close,Dock.Right);
        title.Children.Add(close);
        title.Children.Add(new TextBlock { Text=L.T("Shader 属性"), FontWeight=FontWeights.SemiBold, FontSize=16, VerticalAlignment=VerticalAlignment.Center });
        DockPanel.SetDock(title,Dock.Top);
        rail.Children.Add(title);
        rail.Children.Add(propertiesTabs);
        void Page(string caption, StackPanel content) => propertiesTabs.Items.Add(new TabItem
        {
            Header=new TextBlock { Text=caption, Margin=new Thickness(2,0,2,0), FontSize=12.5 },Content=new ScrollViewer { Content=content, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, Padding=new Thickness(0,0,5,0) }
        });
        var settings = new StackPanel();
        Page(L.T("参数"),settings);
        Page(L.T("绑定"),bindingPanel);
        var textures = new StackPanel();
        Page(L.T("纹理"),textures);
        var output = new StackPanel();
        Page(L.T("输出"),output);

        settings.Children.Add(parameterRows);
        settings.Children.Add(WorkspaceButton(L.T("从源码刷新参数"),()=>{RefreshParameterPanel(true);ScheduleDraftPreview();return Task.CompletedTask;}));
        parameters.VerticalContentAlignment=VerticalAlignment.Top;
        parameters.TextWrapping=TextWrapping.Wrap;
        parameters.FontFamily=new FontFamily("Consolas");
        parameters.MaxHeight=140;
        settings.Children.Add(new Expander { Header=L.T("参数 JSON"), Content=parameters, Margin=new Thickness(0,12,0,0) });
        textures.Children.Add(new TextBlock { Text=L.T("输入槽名，然后导入图片。纹理随组件保存。"), Foreground=Muted, TextWrapping=TextWrapping.Wrap });
        textureName.Width=double.NaN;
        textureName.Margin=new Thickness(0,10,0,4);
        textures.Children.Add(textureName);
        textures.Children.Add(new WrapPanel { Children={WorkspaceButton(L.T("导入纹理"),ImportTexture),WorkspaceButton(L.T("移除该纹理"),RemoveTexture)} });
        textures.Children.Add(textureRows);
        void Field(string name, Control field)
        {
            output.Children.Add(new TextBlock { Text=name, Margin=new Thickness(0,10,0,4) });
            AutomationProperties.SetName(field,name);
            field.Width=double.NaN; field.Margin=new Thickness(0,0,0,5);
            output.Children.Add(field);
        }
        BuildDimensions(output);
        Field(L.T("目标 FPS"),frameRate);
        Field(L.T("重新进入幻灯片"),reentry);
        BuildCoverSettings(output);
        output.Children.Add(WorkspaceButton(L.T("快捷键"),ShowKeys));
    }
}
