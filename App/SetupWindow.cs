using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PptEase.Localization;
using PptEase.Models;
using PptEase.Shader;
using Target = PptEase.PowerPointProcessControl.Target;

namespace PptEase;

public sealed partial class SetupWindow : Window
{
    private readonly IntegrationInstaller installer;
    private readonly HostClient host;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private SetupState? state;
    private Target[] closing = [];
    private SetupAction primaryAction;
    private bool busy, closed, refreshing, refreshAgain, refreshManual, expanded;
    private int revision;
    private readonly bool testing;

    public SetupWindow(IntegrationInstaller installer, HostClient host) : this(installer, host, false) { }

    private SetupWindow(IntegrationInstaller installer, HostClient host, bool testing)
    {
        this.installer = installer;
        this.host = host;
        this.testing = testing;
        InitializeComponent();
        // WPF's default ImageSource converter may choose the 16 px ICO frame at high DPI.
        using (var icon = Application.GetResourceStream(new Uri("pack://application:,,,/PptEase.ico")).Stream)
            Mark.Source = new IconBitmapDecoder(icon, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
                .Frames.OrderByDescending(f => f.PixelWidth).First();
        VersionText.Text = "v" + SetupState.VersionLabel;
        if (testing) return;
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width);
        Width = Math.Min(Width, area.Width);
        MaxHeight = area.Height;
        timer.Tick += async (_, _) => { if (IsActive && !busy) await RefreshAsync(); };
        Loaded += async (_, _) =>
        {
            timer.Start();
            await RefreshAsync();
            if (!closed && !IsKeyboardFocusWithin) Primary.Focus();
        };
        Activated += async (_, _) => { if (IsLoaded && !busy && !refreshing) await RefreshAsync(); };
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        Closed += (_, _) => { closed = true; timer.Stop(); };
        SizeChanged += (_, _) => KeepInView();
    }

    private void KeepInView()
    {
        // Only adjust a growing window on the primary work area. Leave the
        // user's position alone when they move it to another monitor.
        var area = SystemParameters.WorkArea;
        if (area.Contains(new Point(Left, Top)) && Top + ActualHeight > area.Bottom)
            Top = Math.Max(area.Top, area.Bottom - ActualHeight);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void Present(SetupState next)
    {
        state = next;
        var view = next.Describe();
        Heading.Text = view.Heading;
        Detail.Text = view.Detail;
        ReadyIcon.Visibility = VisibleIf(next.Ready);
        primaryAction = view.Action;
        Primary.Content = view.Caption;
        Primary.IsEnabled = view.Action != SetupAction.None;
        Repair.Visibility = VisibleIf(next.Registration == Registration.Current);
        Disable.Visibility = VisibleIf(next.Registration is Registration.Current or Registration.Older);
        Remove.Visibility = VisibleIf(next.Owned && next.Registration != Registration.Newer);
        RequestClose.Visibility = VisibleIf(next.Running);
        ForceClose.Visibility = VisibleIf(closing.Length != 0 && next.Running);
        HostInfo.Text = L.F("随包版本 {0}", next.PackageBuild) + Environment.NewLine +
            (!next.Running ? L.T("PowerPoint 未启动") : !next.Connected ? L.T("尚未连接 PowerPoint") :
             next.HostBuild.Length == 0 ? L.T("无法读取已加载的版本") : L.F("当前加载 {0}", next.HostBuild));
    }

    private async Task RefreshAsync(bool manual = false)
    {
        if (testing || busy || closed) return;
        if (refreshing) { refreshAgain = true; refreshManual |= manual; return; }
        int expected = revision;
        refreshing = true;
        if (manual) { Report(""); Reload.IsEnabled = false; }
        try
        {
            var registration = IntegrationInstaller.ReadRegistration();
            var processes = PowerPointProcessControl.Capture();
            var connected = processes.Length == 0 || registration is Registration.None or Registration.Conflict
                ? new HostSnapshot() : await host.ProbeAsync();
            if (closed || busy || expected != revision) return;
            closing = closing.Intersect(processes).ToArray();
            var next = new SetupState(registration, processes.Length > 0, connected.IntegrationLoaded,
                connected.HostBuild, IntegrationInstaller.PackageBuild);
            if (next != state || manual) Present(next);
            if (Logs.IsExpanded && manual) ReadLastLog();
        }
        catch (Exception ex)
        {
            if (closed || busy || expected != revision) return;
            Present(new(Registration.Unknown, false, false, "", "—"));
            Report(ex.Message, true);
        }
        finally
        {
            refreshing = false;
            Reload.IsEnabled = true;
            if (refreshAgain)
            {
                bool requestedByUser = refreshManual;
                refreshAgain = refreshManual = false;
                await RefreshAsync(requestedByUser);
            }
        }
    }

    private void Report(string text, bool error = false)
    {
        Message.Foreground = error ? StudioColors.Error : StudioColors.Muted;
        Message.Text = text;
        Message.Visibility = VisibleIf(!string.IsNullOrWhiteSpace(text));
    }

    private async Task RunAsync(Func<Task<string>> action, string progress)
    {
        if (busy || testing) return;
        busy = true;
        revision++;
        Panel.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        Report(progress);
        try { Report(await action()); }
        catch (Exception ex) { Report(ex.Message, true); }
        finally
        {
            Progress.Visibility = Visibility.Collapsed;
            Panel.IsEnabled = true;
            busy = false;
            await RefreshAsync();
        }
    }

    private async Task InstallAsync()
    {
        var current = IntegrationInstaller.ReadRegistration();
        if (state == null || current != state.Registration || current is Registration.Newer or Registration.Unknown or Registration.Conflict)
        {
            await RefreshAsync(true);
            return;
        }
        await RunAsync(installer.InstallAsync, L.T("正在配置加载项…"));
    }

    private async void PrimaryClicked(object sender, RoutedEventArgs e)
    {
        if (busy || testing) return;
        switch (primaryAction)
        {
            case SetupAction.Install: await InstallAsync(); break;
            case SetupAction.Open:
                await RunAsync(() => Task.FromResult(PowerPointProcessControl.Open()), L.T("正在打开 PowerPoint…")); break;
            case SetupAction.Return:
                try { Report(PowerPointProcessControl.ReturnToWindow()); }
                catch (Exception ex) { Report(ex.Message, true); }
                break;
            case SetupAction.Refresh: await RefreshAsync(true); break;
        }
    }

    private void StudioClicked(object sender, RoutedEventArgs e)
    {
        if (testing) return;
        try
        {
            var studio = Application.Current.Windows.OfType<ShaderComponentWindow>().FirstOrDefault();
            if (studio == null) { new ShaderComponentWindow(0, null).Show(); return; }
            if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal;
            studio.Activate();
        }
        catch (Exception ex) { Report(ex.Message, true); }
    }

    private void MoreClicked(object sender, RoutedEventArgs e)
    {
        expanded = !expanded;
        Chevron.Text = expanded ? "\uE70E" : "\uE70D";
        Tools.Visibility = VisibleIf(expanded);
        AutomationProperties.SetHelpText(More, expanded ? L.T("已展开") : L.T("已折叠"));
        if (!expanded) Logs.IsExpanded = false;
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e) => await RefreshAsync(true);
    private async void RepairClicked(object sender, RoutedEventArgs e) => await InstallAsync();
    private void DismissClicked(object sender, RoutedEventArgs e) => Close();

    private bool Confirm(string title, string message) =>
        !busy && !testing && MessageBox.Show(this, message, title, MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void DisableClicked(object sender, RoutedEventArgs e)
    {
        if (Confirm(L.T("停用加载项"), L.T("停用“PPT 增强”？以后可以在这里重新启用。")))
            await RunAsync(installer.DisableAsync, L.T("正在停用加载项…"));
    }

    private async void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (Confirm(L.T("卸载加载项"), L.T("移除加载项和 Windows 中的维护入口？本地草稿和演示文稿会保留。")))
            await RunAsync(installer.UninstallAsync, L.T("正在卸载加载项…"));
    }

    private async void CloseClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var targets = PowerPointProcessControl.Capture();
            if (targets.Length == 0) { await RefreshAsync(true); return; }
            if (!Confirm(L.T("退出 PowerPoint"), L.T("请求关闭所有 PowerPoint 窗口？请在 PowerPoint 中确认是否保存文稿。"))) return;
            closing = targets;
            await RunAsync(() => PowerPointProcessControl.RequestCloseAsync(targets), L.T("正在请求关闭 PowerPoint…"));
        }
        catch (Exception ex) { Report(ex.Message, true); }
    }

    private async void ForceClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var targets = closing.Intersect(PowerPointProcessControl.Capture()).ToArray();
            if (targets.Length == 0) { await RefreshAsync(true); return; }
            if (!Confirm(L.T("强制结束 PowerPoint"), L.F("强制结束这 {0} 个 PowerPoint 进程？\nPID：{1}\n\n未保存的文稿修改可能丢失。建议先返回 PPT 保存，或取消此操作。",
                targets.Length, string.Join(", ", targets.Select(t => t.Id))))) return;
            await RunAsync(() => PowerPointProcessControl.ForceCloseAsync(targets), L.T("正在等待 PowerPoint 退出…"));
        }
        catch (Exception ex) { Report(ex.Message, true); }
    }

    private void CopyClicked(object sender, RoutedEventArgs e)
    {
        if (state == null || testing) return;
        try { Clipboard.SetText(state.Diagnostics()); Report(L.T("已复制版本和连接状态。")); }
        catch (Exception ex) { Report(ex.Message, true); }
    }

    private void LogsExpanded(object sender, RoutedEventArgs e) => ReadLastLog();

    private void ReadLastLog()
    {
        try
        {
            var path = Path.Combine(IntegrationInstaller.DataDirectory, "shader-runtime-status.txt");
            LastLog.Text = File.Exists(path) ? File.ReadAllText(path) : L.T("暂无运行日志。");
        }
        catch (Exception ex) { LastLog.Text = ex.Message; }
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (busy || e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.F5) { e.Handled = true; await RefreshAsync(true); }
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (Logs.IsExpanded) Logs.IsExpanded = false;
        else if (expanded) { MoreClicked(More, e); More.Focus(); }
        else Close();
    }
}
