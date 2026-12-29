using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PptEase.Localization;

namespace PptEase;

public sealed partial class SetupWindow
{
    internal static async Task<Dictionary<string, bool>> TestAsync(string path)
    {
        var checks = new Dictionary<string, bool>();
        // Simulate a host that applies an edit but disconnects before the reply.
        // The other host must not receive that edit. Only unconnected targets may be skipped.
        var prefix = "PptEaseTest-" + Guid.NewGuid().ToString("N");
        var client = new HostClient(prefix);
        using (var dropped = new NamedPipeServerStream(prefix + "-1", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
        using (var other = new NamedPipeServerStream(prefix + "-2", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
        using (var timeout = new CancellationTokenSource(5000))
        {
            var accepting = dropped.WaitForConnectionAsync(timeout.Token);
            var second = other.WaitForConnectionAsync(timeout.Token);
            var edit = client.RequestProcessesAsync([1, 2], "lock", null, 1500);
            await accepting;
            var line = await new StreamReader(dropped, leaveOpen: true).ReadLineAsync(timeout.Token);
            dropped.Disconnect();
            try { await edit; checks["no-replay"] = false; }
            catch (IOException) { checks["no-replay"] = line?.Contains("lock") == true && !second.IsCompleted; }
            var query = client.RequestProcessesAsync([3, 2], "status", null, 1500);
            await second;
            await new StreamReader(other, leaveOpen: true).ReadLineAsync(timeout.Token);
            using var writer = new StreamWriter(other, leaveOpen: true) { AutoFlush = true };
            await writer.WriteLineAsync("""{"ok":true,"result":"ready"}""");
            checks["skip-unavailable"] = (await query).GetString() == "ready";
        }
        var window = new SetupWindow(new IntegrationInstaller(), new HostClient(), true)
        {
            Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        async Task Layout()
        {
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }
        static bool Within(FrameworkElement child, FrameworkElement container)
        {
            var origin = child.TranslatePoint(new Point(), container);
            return origin.X >= -1 && origin.X + child.ActualWidth < container.ActualWidth + 1;
        }

        const string build = "0.2.9811.10527";
        var start = new SetupState(Registration.None, false, false, "", build);
        var ok = new SetupState(Registration.Current, true, true, build, build);
        try
        {
            window.Present(start);
            window.Show();
            await Layout();
            checks["logo"] = window.Mark.Source.Width >= 128 && window.VersionText.Text == "v" + SetupState.VersionLabel;
            checks["first-run"] = window.primaryAction == SetupAction.Install && !window.Tools.IsVisible &&
                !window.RequestClose.IsVisible && !window.Remove.IsVisible;
            App.RenderWindow(window, path);
            window.Present(ok);
            await Layout();
            checks["connected"] = window.ReadyIcon.IsVisible && window.primaryAction == SetupAction.Return;
            window.MoreClicked(window.More, new RoutedEventArgs());
            await Layout();
            checks["maintenance"] = window.Repair.IsVisible && window.RequestClose.IsVisible &&
                window.Disable.IsVisible && window.Remove.IsVisible && !window.ForceClose.IsVisible;
            checks["diagnostics"] = !ok.Diagnostics().Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) &&
                !ok.Diagnostics().Contains(@":\");
            App.RenderWindow(window, Path.ChangeExtension(path, "connected.png"));
            foreach (Registration registration in Enum.GetValues<Registration>())
            {
                var sample = ok with { Registration = registration };
                window.Present(sample);
                await Layout();
                checks[registration.ToString()] = Within(window.Primary, window.Panel) && Within(window.Heading, window.Panel)
                    && window.Primary.IsEnabled && window.ForceClose.Visibility == Visibility.Collapsed &&
                    (L.Language != "en" || !(window.Heading.Text + window.Detail.Text + window.Primary.Content).Any(c => c >= 0x4e00 && c <= 0x9fff));
                if (registration is Registration.Unknown or Registration.Conflict or Registration.Newer)
                    checks[registration + "-protected"] = !window.Repair.IsVisible && !window.Remove.IsVisible &&
                        !window.Disable.IsVisible && window.primaryAction != SetupAction.Install;
            }
            var old = ok with { HostBuild = "" };
            window.Present(old);
            checks["old-host"] = old.NeedsRestart && !window.ReadyIcon.IsVisible;
            window.Present(ok with { Running = false, Connected = false, HostBuild = "" });
            checks["ppt-closed"] = !window.RequestClose.IsVisible && window.primaryAction == SetupAction.Open;
            window.Present(ok);
            window.Width = window.MinWidth;
            await Layout();
            checks["narrow"] = window.Actions.Children.OfType<Button>().Where(b => b.IsVisible).All(b => Within(b, window.Panel))
                && Within(window.OpenStudio, window.Panel) && Within(window.Heading, window.Panel);
            App.RenderWindow(window, Path.ChangeExtension(path, "narrow.png"));
        }
        finally { window.Close(); }
        return checks;
    }
}
