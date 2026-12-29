using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private double coverTime;
    private readonly Button coverCommand = new()
    {
        Content=L.T("设为封面"), ToolTip=L.T("暂停并记住当前帧。写入幻灯片时用此帧作为静态封面。"),
        Padding=new Thickness(8,2,8,2), Margin=new Thickness(4,0,3,0), BorderThickness=new Thickness(0),
        IsEnabled=false
    };
    private readonly TextBlock coverLabel = new() { Margin=new Thickness(0,12,0,4), Foreground=Muted };
    private Button resetCover = null!;

    private void BuildCoverSettings(StackPanel output)
    {
        resetCover=WorkspaceButton(L.T("恢复首帧"),()=>{SetCoverTime(0);QueueLocalSave();return Task.CompletedTask;});
        output.Children.Add(coverLabel);
        output.Children.Add(new WrapPanel
        {
            Children={WorkspaceButton(L.T("转到封面"),()=>Seek(coverTime)),resetCover}
        });
        output.Children.Add(WorkspaceButton(L.T("导出当前帧 PNG"),ExportFrame));
        SetCoverTime(0);
    }

    private void SetCoverTime(double seconds)
    {
        coverTime=seconds;
        string time=seconds.ToString("0.000",CultureInfo.InvariantCulture);
        coverLabel.Text=L.F("封面时间 {0} 秒",time);
        resetCover.IsEnabled=seconds!=0;
        coverCommand.Content=seconds==0 ? L.T("设为封面") : L.F("封面 {0} s",time);
    }

    private async Task ChooseCover()
    {
        if (!coverCommand.IsEnabled) return;
        double time=pendingSeek??draftPreview.Position;
        await Seek(time);
        if (closed || !coverCommand.IsEnabled) return;
        SetCoverTime(time);
        QueueLocalSave();
        status.Text=L.F("已选定 {0} 秒的画面。写入幻灯片后更新封面，播放起点不变。",
            time.ToString("0.000",CultureInfo.InvariantCulture));
    }

    private async Task<byte[]> RenderFrame(ShaderComponent snapshot,double time)
    {
        // Use the output resolution, independent of preview size, zoom and DPI.
        using var renderer=new ComponentRenderer(snapshot,coverHost);
        await renderer.InitializeAsync();
        if (closed) return [];
        return Convert.FromBase64String(await renderer.RenderAsync(time));
    }

    private async Task ExportFrame()
    {
        RefreshParameterPanel();
        var snapshot=ReadDraft();
        double time=pendingSeek??draftPreview.Position;
        await Seek(time);
        if (closed) return;
        var dialog=new Microsoft.Win32.SaveFileDialog
        {
            Filter="PNG (*.png)|*.png", DefaultExt=".png", OverwritePrompt=true,
            FileName=FormattableString.Invariant($"Shader-{time:0.000}s.png"),Title=L.T("导出当前帧 PNG")
        };
        if (dialog.ShowDialog(this)!=true) return;
        var bytes=await RenderFrame(snapshot,time);
        if (closed) return;
        await File.WriteAllBytesAsync(dialog.FileName,bytes);
        status.Text=L.F("已导出 {0} × {1} PNG",snapshot.Width,snapshot.Height);
    }
}
