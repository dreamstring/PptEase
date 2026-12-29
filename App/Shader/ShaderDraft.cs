using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private readonly DraftPreviewHost draftPreview = new();
    private readonly Border previewSurface = new() { Background=StudioColors.Frame };
    private readonly DispatcherTimer draftDebounce = new() { Interval=TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer positionTimer = new() { Interval=TimeSpan.FromMilliseconds(60) };
    private readonly TextBlock draftState = new() { Text=L.T("在本地预览草稿"), Foreground=Muted, VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
    private readonly TextBox timeLabel = new() { Width=86, Padding=new Thickness(3,1,3,1), Margin=new Thickness(5,0,0,0),
        IsUndoEnabled=false, TextAlignment=TextAlignment.Right, FontFamily=new FontFamily("Consolas"), VerticalAlignment=VerticalAlignment.Center };
    private readonly Slider timeline = new() { Minimum=0, Maximum=10, Margin=new Thickness(10,0,4,0), SmallChange=1.0/60, LargeChange=1 };
    private Button playPreview = null!;
    private bool draftCompiling, draftAgain, draftPaused, updatingPosition, seeking, hasCompileError;
    private double? pendingSeek;
    private int issueIndex=-1;
    private long draftRevision;

    private ShaderComponent ReadDraft()
    {
        var draft=JsonSerializer.Deserialize<ShaderComponent>(JsonSerializer.Serialize(component))!;
        draft.Source=code.Text.TrimStart('\uFEFF');draft.Parameters=ReadParameters();draft.Bindings.Clear();
        draft.CoverTimeSeconds=coverTime;
        string[] size=dimensions.Text.ToLowerInvariant().Split('x','×');
        if(size.Length!=2||!int.TryParse(size[0],out int w)||!int.TryParse(size[1],out int h))throw new InvalidDataException(L.T("尺寸格式应为 960x600。"));
        draft.Width=w;draft.Height=h;draft.Validate();return draft;
    }

    private void ScheduleDraftPreview()
    {
        if (closed) return;
        draftRevision++;
        parameterTimer.Stop();
        coverCommand.IsEnabled=false;
        draftAgain=false;
        draftPreview.InvalidateCompilation();
        ClearIssues();
        draftState.Text=autoPreview.IsChecked==true ? L.T("正在更新预览…") : L.T("按 Ctrl+Enter 预览修改");
        draftDebounce.Stop();
        draftDebounce.Start();
    }

    private async Task CompileDraft()
    {
        if (closed || !targetReady) return;
        draftDebounce.Stop();
        if (draftCompiling) { draftAgain=true; return; }
        draftCompiling=true;
        try
        {
            do
            {
                draftAgain=false;
                long revision=draftRevision;
                try
                {
                    try { RefreshParameterPanel(); }
                    finally { SaveLocalDraft(); }
                    draftState.Text=L.T("正在编译草稿…原预览继续保留");
                    if (await draftPreview.CompileAsync(ReadDraft()) && !closed && revision==draftRevision)
                    {
                        ClearIssues();
                        coverCommand.IsEnabled=true;
                        compiledRevision=revision;
                        draftState.Text=L.T("预览已更新");
                        draftState.Foreground=StudioColors.Valid;
                        // A slider can change while a GPU program is being built.
                        await draftPreview.UpdateParametersAsync(ReadParameters());
                    }
                }
                catch (Exception ex)
                {
                    if (!closed && revision==draftRevision) SetCompileError(ex.Message);
                }
            } while (draftAgain && !closed);
        }
        finally { draftCompiling=false; }
    }

    private void ClearIssues()
    {
        if (hasCompileError) status.Text="";
        if (code.Issues.Count!=0) code.SetIssues([]);
        hasCompileError=false;
        issueCommand.IsEnabled=false;
        issueIndex=-1;
        draftState.Foreground=Muted;
        draftState.ToolTip=null;
    }

    private void SetCompileError(string message)
    {
        hasCompileError=true;
        coverCommand.IsEnabled=false;
        message=ShaderIssue.Display(message);
        var issues=ShaderIssue.Parse(message,code.LineCount);
        code.SetIssues(issues);
        issueCommand.IsEnabled=issues.Count>0;
        issueIndex=-1;
        draftState.Foreground=StudioColors.Error;
        draftState.Text=issues.Count>0 ? L.F("第 {0} 行有错误，按 F8 定位",issues[0].Line) : L.T("预览失败，保留上次画面");
        draftState.ToolTip=message;
        status.Text=message;
    }

    private void NextIssue(bool reverse=false)
    {
        int count=code.Issues.Count;
        if (count==0)
        {
            if (!hasCompileError) status.Text=L.T("当前没有可定位的编译错误。");
            return;
        }
        issueIndex=reverse ? (issueIndex<=0?count-1:issueIndex-1) : (issueIndex+1)%count;
        ShowCode();
        var issue=code.Issues[issueIndex];
        code.GoTo(issue.Line,issue.Column);
        status.Text=$"{issueIndex+1}/{count}   {issue.Message}";
    }

    private void SetupDraftPreview(Grid split)
    {
        var pane = new DockPanel { Background=Brushes.White };
        Grid.SetRow(pane,2);
        split.Children.Add(pane);
        var header = new DockPanel { Margin=new Thickness(10,3,10,3),MinHeight=26 };
        DockPanel.SetDock(header,Dock.Top);
        expandPreview=Tool("\uE740",L.T("放大预览"),TogglePreviewSize,"F11");
        DockPanel.SetDock(expandPreview,Dock.Right);
        header.Children.Add(expandPreview);
        paneButton=Tool("\uE8A0",L.T("显示或隐藏属性窗格"),ToggleProperties,"F4");
        DockPanel.SetDock(paneButton,Dock.Right);
        header.Children.Add(paneButton);
        DockPanel.SetDock(coverCommand,Dock.Right);
        header.Children.Add(coverCommand);
        coverCommand.Click+=async(_,_)=>await Run(ChooseCover);
        header.Children.Add(new TextBlock { Text=L.T("本地预览"), FontWeight=FontWeights.SemiBold, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,15,0) });
        header.Children.Add(draftState);
        draftState.MouseLeftButtonUp += (_,_)=>{ if (code.Issues.Count>0) NextIssue(); };
        pane.Children.Add(header);
        var controls = new DockPanel { Margin=new Thickness(6,3,10,3) };
        DockPanel.SetDock(controls,Dock.Bottom);
        playPreview=Tool("\uE769",L.T("暂停预览"),async()=>await Run(TogglePlayback),"F6");
        controls.Children.Add(Tool("\uE72C",L.T("回到开头"),async()=>await Seek(0)));
        controls.Children.Add(Tool("\uE892",L.T("上一帧"),async()=>await Run(()=>StepFrame(-1)),"Alt+←"));
        controls.Children.Add(playPreview);
        controls.Children.Add(Tool("\uE893",L.T("下一帧"),async()=>await Run(()=>StepFrame(1)),"Alt+→"));
        timeLabel.ToolTip=L.T("输入秒数并按 Enter 定位，按 Esc 取消。");
        AutomationProperties.SetName(timeLabel,L.T("预览时间（秒）"));
        timeLabel.PreviewMouseLeftButtonDown+=(_,e)=>{ if(!timeLabel.IsKeyboardFocusWithin) { e.Handled=true; timeLabel.Focus(); } };
        timeLabel.GotKeyboardFocus+=(_,_)=>timeLabel.SelectAll();
        timeLabel.LostKeyboardFocus+=(_,_)=>{
            if (status.Text==L.T("请输入非负秒数，例如 1.25。")) status.Text="";
            UpdatePosition();
        };
        timeLabel.KeyDown+=async (_,e)=>{
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled=true;
            if (e.Key==Key.Enter)
            {
                if (!TrySeconds(timeLabel.Text,out double time))
                {
                    timeLabel.SelectAll();
                    if (!hasCompileError) status.Text=L.T("请输入非负秒数，例如 1.25。");
                    return;
                }
                await Seek(time);
            }
            if (timeLabel.IsKeyboardFocusWithin) timeline.Focus();
            UpdatePosition();
        };
        DockPanel.SetDock(timeLabel,Dock.Right);
        controls.Children.Add(timeLabel);
        AutomationProperties.SetName(timeline,L.T("预览时间（秒）"));
        timeline.ToolTip=L.T("拖动时间轴会暂停预览，按 F6 继续。");
        timeline.ValueChanged+=async(_,e)=>{if (!updatingPosition) await Seek(e.NewValue);};
        controls.Children.Add(timeline);
        pane.Children.Add(controls);
        previewSurface.Child=draftPreview;
        pane.Children.Add(previewSurface);
        draftPreview.Error += message=>draftState.Text=L.T("预览异常：")+message;
        code.TextChanged += (_,_)=>{ CancelSlider(); ScheduleDraftPreview(); };
        dimensions.TextChanged += (_,_)=>ScheduleDraftPreview();
        autoPreview.Checked += (_,_)=>ScheduleDraftPreview();
        autoPreview.Unchecked += (_,_)=>ScheduleDraftPreview();
        draftDebounce.Tick += async (_,_) =>
        {
            draftDebounce.Stop();
            if (autoPreview.IsChecked==true) await CompileDraft();
            else
            {
                try { RefreshParameterPanel(); }
                catch (Exception ex) { status.Text=ex.Message; }
                try { SaveLocalDraft(); }
                catch (Exception ex) { status.Text=L.T("本地草稿保存失败：")+ex.Message; }
            }
        };
        StateChanged+=async(_,_)=>await UpdatePlayback();
        positionTimer.Tick+=(_,_)=>UpdatePosition();
        Loaded+=(_,_)=>{ if (targetReady) draftDebounce.Start();positionTimer.Start();UpdatePosition(); };
        Closed+=(_,_)=>{ closed=true; draftDebounce.Stop();positionTimer.Stop();draftPreview.Dispose(); };
    }

    private static bool TrySeconds(string input, out double time)
    {
        string text=input.Trim();
        if (text.EndsWith("s",StringComparison.OrdinalIgnoreCase)) text=text[..^1].Trim();
        const NumberStyles format=NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint;
        return (double.TryParse(text,format,CultureInfo.InvariantCulture,out time) ||
                double.TryParse(text,format,CultureInfo.CurrentCulture,out time)) &&
            double.IsFinite(time) && time>=0 && time<=float.MaxValue;
    }

    private void UpdatePosition()
    {
        if (closed) return;
        updatingPosition=true;
        try
        {
            double time=pendingSeek??draftPreview.Position;
            if (time>=timeline.Maximum && !draftPaused) timeline.Maximum=Math.Max(timeline.Maximum*2,time+5);
            if (time>timeline.Maximum) timeline.Maximum=time+5;
            timeline.Value=time;
            if (!timeLabel.IsKeyboardFocusWithin)
                timeLabel.Text=time.ToString("0.000",CultureInfo.InvariantCulture)+" s";
        }
        finally { updatingPosition=false; }
    }

    private void SyncPlayButton()
    {
        string label=draftPaused?L.T("继续预览"):L.T("暂停预览");
        playPreview.Content=Glyph(draftPaused?"\uE768":"\uE769");
        playPreview.ToolTip=label+" (F6)";
        AutomationProperties.SetName(playPreview,label);
    }

    private async Task UpdatePlayback()
    {
        if (closed) return;
        SyncPlayButton();
        bool hidden=WindowState==WindowState.Minimized;
        if (draftPaused || hidden) positionTimer.Stop(); else positionTimer.Start();
        try { await draftPreview.SetPlaybackAsync(draftPaused,hidden);UpdatePosition(); }
        catch(Exception ex) {if (!closed) draftState.Text=L.T("预览状态更新失败：")+ex.Message;}
    }

    private Task TogglePlayback()
    {
        draftPaused=!draftPaused;
        pendingSeek=null;
        return UpdatePlayback();
    }

    private Task StepFrame(int direction)
    {
        if (!int.TryParse(frameRate.Text,out int fps) || fps is <1 or >60)
            throw new InvalidDataException(L.T("请输入 1 到 60 之间的目标 FPS。"));
        return Seek(Math.Max(0,(pendingSeek??draftPreview.Position)+(double)direction/fps));
    }

    private async Task Seek(double time)
    {
        if (closed) return;
        draftPaused=true;
        positionTimer.Stop();
        pendingSeek=time;
        SyncPlayButton();
        UpdatePosition();
        // A slow WebView must not queue every intermediate position of a drag.
        if (seeking) return;
        seeking=true;
        try
        {
            while (!closed && pendingSeek is double next)
            {
                pendingSeek=null;
                await draftPreview.SeekAsync(next);
            }
            UpdatePosition();
        }
        catch(Exception ex) {if (!closed) status.Text=ex.Message;}
        finally {seeking=false;}
    }
}
