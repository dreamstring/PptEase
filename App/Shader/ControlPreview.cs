using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using PptEase.Localization;

namespace PptEase.Shader;

internal readonly record struct ControlColors(Brush Plate, Brush Line, Brush Accent, Brush Edge, Brush Tick)
{
    private static readonly Brush Blue = Frozen(59,130,246), Carbon = Frozen(39,39,42),
        White = Frozen(244,244,245), Gray = Frozen(82,82,91), Silver = Frozen(212,212,216);
    private static Brush Frozen(byte red,byte green,byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    internal static ControlColors For(int index) => new(
        index==1 ? White : Carbon, index==1 ? Silver : Gray,
        index switch { 2 => Brushes.Silver, 3 => Brushes.Goldenrod, _ => Blue },
        index==1 ? Brushes.White : Silver, index>=2 ? Carbon : Brushes.White);
}

// Local rehearsal uses the same normalized coordinates, disk constraint and
// palette as the slide-show window. No presentation handles or IPC are involved.
internal sealed class ControlPreview : FrameworkElement
{
    private int kind, preset;
    private Point position = new(.5,.5);
    private bool Pad => kind is 1 or 3;
    private bool Check => kind == 2;
    private bool Disk => kind == 1;
    internal Point Position => position;
    internal event Action<double, double?>? Adjusted;

    internal ControlPreview()
    {
        Focusable = true;
        Height = 42;
        Cursor = Cursors.Hand;
        ToolTip = L.T("在这里试用控件，只改变草稿。方向键微调，按住 Shift 加快。");
        AutomationProperties.SetName(this, L.T("试用控件"));
        AutomationProperties.SetHelpText(this, (string)ToolTip);
    }

    internal void Configure(int type, int style, double x, double y)
    {
        kind = type;
        preset = style;
        Height = Pad ? 112 : 42;
        position = Constrain(x,y);
        InvalidateVisual();
    }

    private Point Constrain(double x, double y)
    {
        x = Math.Clamp(x,0,1);
        y = Math.Clamp(y,0,1);
        return Disk ? ShapeSliderWindow.ClampDisk(x,y) : new Point(Check ? (x >= .5 ? 1 : 0) : x, Pad ? y : .5);
    }

    private Rect Bounds
    {
        get
        {
            double w = Math.Max(1, Math.Min(ActualWidth - 18, Pad ? 96 : Check ? 26 : 236));
            double h = Pad || Check ? w : 24;
            return new Rect((ActualWidth-w)/2, (ActualHeight-h)/2, w, h);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var r = Bounds;
        var colors = ControlColors.For(preset);
        var outline = new Pen(colors.Line,1);
        var center = new Point(ActualWidth/2, ActualHeight/2);
        dc.DrawRoundedRectangle(Brushes.White, new Pen(IsKeyboardFocused ? StudioColors.Accent : StudioColors.Rule,1),
            new Rect(.5,.5,Math.Max(0,ActualWidth-1),Math.Max(0,ActualHeight-1)),4,4);
        dc.PushOpacity(IsEnabled ? 1 : .4);
        if (Check)
        {
            bool on = position.X >= .5;
            dc.DrawRoundedRectangle(on ? colors.Accent : colors.Plate,outline,r,3,3);
            if (on)
            {
                var pen = new Pen(colors.Tick,2.3) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
                var corner = new Point(center.X-1,center.Y+5);
                dc.DrawLine(pen,new Point(center.X-6,center.Y),corner);
                dc.DrawLine(pen,corner,new Point(center.X+6,center.Y-6));
            }
        }
        else
        {
            if (Pad)
            {
                if (Disk) dc.DrawEllipse(colors.Plate,outline,center,r.Width/2,r.Height/2);
                else dc.DrawRoundedRectangle(colors.Plate,outline,r,4,4);
                dc.DrawLine(outline,new Point(r.X+r.Width*.15,center.Y),new Point(r.X+r.Width*.85,center.Y));
                dc.DrawLine(outline,new Point(center.X,r.Y+r.Height*.15),new Point(center.X,r.Y+r.Height*.85));
            }
            else dc.DrawRoundedRectangle(colors.Plate,outline,new Rect(r.X,center.Y-2,r.Width,4),2,2);
            double radius = Pad ? 6 : 8;
            var knob = new Point(r.X+radius+position.X*(r.Width-radius*2), r.Y+radius+(1-position.Y)*(r.Height-radius*2));
            dc.DrawEllipse(colors.Accent,new Pen(colors.Edge,1.25),knob,radius,radius);
        }
        dc.Pop();
    }

    private void Adjust(double x, double y)
    {
        position = Constrain(x,y);
        InvalidateVisual();
        Adjusted?.Invoke(position.X, Pad ? position.Y : null);
    }

    internal void PointAt(Point p)
    {
        var r = Bounds;
        if (Check) { Adjust(1-position.X,.5); return; }
        double ratio = (Pad ? 12 : 16) / Math.Max(16,r.Width);
        Adjust(ShapeSliderWindow.PositionFraction(p.X-r.X,r.Width,ratio),
            1-ShapeSliderWindow.PositionFraction(p.Y-r.Y,r.Height,ratio));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p=e.GetPosition(this);
        var r=Bounds;
        r.Inflate(6,6);
        if (!r.Contains(p)) return;
        Focus();
        if (!Check) CaptureMouse();
        PointAt(p);
        e.Handled=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured) return;
        if (e.LeftButton==MouseButtonState.Pressed) PointAt(e.GetPosition(this));
        else ReleaseMouseCapture();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture();
        e.Handled=true;
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        InvalidateVisual();
    }

    internal bool Step(Key key, bool large)
    {
        var delta = large ? .1 : .01;
        var p = position;
        switch (key)
        {
            case Key.Space when Check: p.X=1-p.X; break;
            case Key.Home: p.X=0; break;
            case Key.End: p.X=1; break;
            case Key.Left: p.X-=Check?1:delta; break;
            case Key.Right: p.X+=Check?1:delta; break;
            case Key.Up when Pad: p.Y+=delta; break;
            case Key.Down when Pad: p.Y-=delta; break;
            default: return false;
        }
        Adjust(p.X,p.Y);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
            e.Handled = Step(e.Key,Keyboard.Modifiers==ModifierKeys.Shift);
    }
}
