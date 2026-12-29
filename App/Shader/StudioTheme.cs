using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using PptEase.Localization;

namespace PptEase.Shader;

internal static class StudioColors
{
    private static Brush Color(string value)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromInvariantString(value)!;
        brush.Freeze();
        return brush;
    }
    internal static readonly Brush Ink = Color("#242424"), Muted = Color("#5C6065"),
        Accent = Color("#B5391D"), Frame = Color("#E9EAED"), Rule = Color("#DEDFE2"),
        LineNumber = Color("#687587"), CurrentLine = Color("#F2F6FC"), Selection = Color("#BAD8FA"),
        ErrorLine = Color("#FFE1DF"), Match = Color("#FFEB99"), Error = Color("#A4262C"),
        Valid = Color("#146C40");
}

public sealed partial class ShaderComponentWindow
{
    private static readonly Brush Ink = StudioColors.Ink, Muted = StudioColors.Muted, Accent = StudioColors.Accent;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private void InstallStudioTheme()
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Shader/StudioStyles.xaml")
        });
    }

    private static TextBlock Glyph(string symbol, double size=16, Brush? foreground=null) =>
        new() { Text=symbol, FontFamily=IconFont, FontSize=size, Foreground=foreground??Ink,
                VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };

    private static Button Tool(string symbol, string title, Action action, string? shortcut=null)
    {
        string hint = shortcut == null ? title : $"{title} ({shortcut})";
        var button = new Button { Content=Glyph(symbol), ToolTip=hint, Width=30, Height=29,
            Padding=new Thickness(0), BorderThickness=new Thickness(0), Background=Brushes.Transparent };
        AutomationProperties.SetName(button, title);
        button.Click += (_,_) => action();
        return button;
    }

    private Button WorkspaceButton(string label, Func<Task> action)
    {
        var button = new Button { Content=label, Margin=new Thickness(0,4,6,4), Padding=new Thickness(9,5,9,5) };
        button.Click += async (_,_) => await Run(action);
        return button;
    }
}
