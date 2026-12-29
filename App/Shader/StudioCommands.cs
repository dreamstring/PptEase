using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private Button exampleButton = null!;
    private Task ShowExamples()
    {
        var menu = new ContextMenu { PlacementTarget=exampleButton, Placement=PlacementMode.Bottom, FontFamily=FontFamily, FontSize=FontSize };
        var entries=StudioExample.All();
        for (int i=0;i<entries.Length;i++)
        {
            var entry=entries[i];
            var line = new DockPanel { Margin=new Thickness(0,3,8,3) };
            line.Children.Add(new Image { Width=64, Height=40, Margin=new Thickness(0,0,12,0), Source=Thumbnail(i) });
            var text = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text=entry.Title, FontWeight=FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text=entry.Hint, Foreground=Muted, Margin=new Thickness(0,2,0,0) });
            line.Children.Add(text);
            var item = new MenuItem { Header=line };
            AutomationProperties.SetName(item,entry.Title);
            item.Click+=async (_,_)=>await Run(()=>OpenExample(entry));
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
        return Task.CompletedTask;
    }

    private Task OpenExample(StudioExample.Starter entry)
    {
        if ((key!=null || CaptureDraft()!=baselineDraft) &&
            !ConfirmReplace(L.T("载入示例会替换当前源码和参数。当前草稿将保存在本机。继续？")))
            return Task.CompletedTask;
        LoadSource(component.Backend,entry.Source(component.Backend));
        ShowCode();
        propertiesTabs.SelectedIndex=0;
        status.Text=entry.Title+"   "+entry.Hint;
        code.TextArea.Focus();
        return Task.CompletedTask;
    }

    // Small vector swatches keep the menu independent of the active GPU backend.
    private static DrawingImage Thumbnail(int index)
    {
        var image=new DrawingGroup();
        var dark=Color.FromRgb(10,15,39);
        using (var dc=image.Open())
        {
            Brush fill=new SolidColorBrush(dark);
            if (index==1)
            {
                var center=new Point(.62,.42);
                fill=new RadialGradientBrush
                {
                    Center=center, GradientOrigin=center, RadiusX=.22, RadiusY=.35,
                    GradientStops={ new(Colors.LemonChiffon,0),new(Colors.Coral,.24),new(dark,1) }
                };
            }
            else if (index==2)
                fill=new LinearGradientBrush(Color.FromRgb(31,61,145),Color.FromRgb(255,196,156),90);
            dc.DrawRoundedRectangle(fill,null,new Rect(0,0,64,40),2,2);
            if (index==0)
            {
                for (int i=0;i<6;i++)
                {
                    var pen=new Pen(new SolidColorBrush(Color.FromRgb((byte)(50+41*i),(byte)(180-23*i),(byte)(255-42*i))),.8);
                    Point At(int x)=>new(x,17+6*Math.Sin(x/12d+i*.28)+i);
                    for (int x=1;x<63;x++) dc.DrawLine(pen,At(x),At(x+1));
                }
            }
        }
        image.Freeze();
        return new DrawingImage(image);
    }

    private void BuildDimensions(StackPanel output)
    {
        output.Children.Add(new TextBlock { Text=L.T("输出像素"), Margin=new Thickness(0,10,0,4) });
        var size=new DockPanel();
        var presets=new Button { Content=L.T("常用尺寸")+" ▾", Margin=new Thickness(5,0,0,0), Padding=new Thickness(7,3,7,3) };
        presets.Click+=(_,_)=>{
            var menu=new ContextMenu { PlacementTarget=presets, Placement=PlacementMode.Bottom };
            foreach (var (width,height,format) in new[] {
                (800,600,"4:3"),(960,540,"16:9"),(1280,720,"16:9"),(1920,1080,"16:9"),
                (1080,1080,"1:1"),(1080,1920,"9:16") })
            {
                var item=new MenuItem { Header=$"{width} × {height}", InputGestureText=format,
                    IsChecked=dimensions.Text.Replace('×','x').ToLowerInvariant()==$"{width}x{height}" };
                item.Click+=(_,_)=>dimensions.Text=$"{width}x{height}";
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        };
        DockPanel.SetDock(presets,Dock.Right);
        size.Children.Add(presets);
        var swap=Tool("\uE8AB",L.T("交换宽高"),SwapDimensions);
        DockPanel.SetDock(swap,Dock.Right);
        size.Children.Add(swap);
        AutomationProperties.SetName(dimensions,L.T("输出像素"));
        dimensions.Width=double.NaN;
        dimensions.Margin=new Thickness(0,0,3,0);
        dimensions.ToolTip=L.T("宽和高均为 16 到 2048 像素，例如 960x540。");
        size.Children.Add(dimensions);
        output.Children.Add(size);
    }

    private void SwapDimensions()
    {
        var values=dimensions.Text.ToLowerInvariant().Split('x','×');
        if (values.Length==2 && int.TryParse(values[0],out var w) && int.TryParse(values[1],out var h))
            dimensions.Text=$"{h}x{w}";
        else { dimensions.Focus(); dimensions.SelectAll(); }
    }

    private Task ShowKeys()
    {
        var dialog=BuildShortcutWindow();
        dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private Window BuildShortcutWindow()
    {
        var body = new DockPanel();
        var dialog=new Window
        {
            Owner=this, Title=L.T("快捷键")+" - Shader Studio", ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner, FontSize=13, FontFamily=FontFamily,
            SizeToContent=SizeToContent.Height, Width=Math.Min(505,ActualWidth-12),
            MaxHeight=Math.Min(SystemParameters.WorkArea.Height-12, Math.Max(412,ActualHeight-10)),
            Background=Brushes.White, Foreground=Ink, ResizeMode=ResizeMode.NoResize,
            Content=new Border { Background=Brushes.White, Padding=new Thickness(22,12,22,16), Child=body }
        };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source=new Uri("pack://application:,,,/Shader/StudioStyles.xaml") });
        var close=new Button { Content=L.T("关闭"), MinWidth=78, Margin=new Thickness(0,12,0,0), IsCancel=true, HorizontalAlignment=HorizontalAlignment.Right };
        DockPanel.SetDock(close,Dock.Bottom);
        body.Children.Add(close);
        var rows=new StackPanel();
        body.Children.Add(new ScrollViewer { Content=rows, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        void Group(string title, params (string Action, string Keys)[] items)
        {
            rows.Children.Add(new TextBlock { Text=title, Foreground=Accent, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,10,0,4) });
            foreach (var (action,keys) in items)
            {
                var row=new DockPanel { Margin=new Thickness(0,3,10,3), LastChildFill=true };
                var keycap=new Border { CornerRadius=new CornerRadius(3), Background=StudioColors.Frame, Padding=new Thickness(7,2,7,2),
                    Child=new TextBlock { Text=keys, FontFamily=new FontFamily("Consolas, Segoe UI"), FontSize=12.5 } };
                DockPanel.SetDock(keycap,Dock.Right);
                row.Children.Add(keycap);
                row.Children.Add(new TextBlock { Text=action, TextWrapping=TextWrapping.Wrap, VerticalAlignment=VerticalAlignment.Center });
                rows.Children.Add(row);
            }
        }
        Group(L.T("草稿"),(L.T("打开源码"),"Ctrl+O"),(L.T("保存草稿"),"Ctrl+S"),(L.T("导出源码"),"Ctrl+Shift+S"));
        Group(L.T("代码编辑"),(L.T("代码补全"),"Ctrl+J / Ctrl+Space"),(L.T("切换行注释"),"Ctrl+/"),
            (L.T("将数值转为滑块"),"Ctrl+Shift+P"),(L.T("查找与替换"),"Ctrl+F / Ctrl+H"),
            (L.T("下一处 / 上一处"),"F3 / Shift+F3"),(L.T("转到行"),"Ctrl+G"),(L.T("重置缩放"),"Ctrl+0"));
        Group(L.T("本地预览"),(L.T("编译预览"),"Ctrl+Enter"),(L.T("下一个错误 / 上一个错误"),"F8 / Shift+F8"),
            (L.T("播放或暂停预览"),"F6"),(L.T("上一帧 / 下一帧"),"Alt+← / Alt+→"),
            (L.T("显示或隐藏属性窗格"),"F4"),(L.T("放大预览"),"F11"));
        return dialog;
    }
}
