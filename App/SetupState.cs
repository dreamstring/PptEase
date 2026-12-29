using System.IO;
using System.Reflection;
using Microsoft.Win32;
using PptEase.Localization;

namespace PptEase;

internal enum Registration { None, Disabled, Incomplete, Older, Newer, Current, Conflict, Unknown }
internal enum SetupAction { None, Install, Open, Return, Refresh }

internal sealed record SetupState(Registration Registration, bool Running, bool Connected, string HostBuild, string PackageBuild)
{
    internal static string VersionLabel => typeof(SetupState).Assembly.GetName().Version!.ToString(3);
    internal bool Owned => Registration is Registration.Disabled or Registration.Incomplete or
        Registration.Older or Registration.Newer or Registration.Current;
    internal bool NeedsRestart => Registration == Registration.Current && Running &&
        (Connected && HostBuild != PackageBuild);
    internal bool Ready => Registration == Registration.Current && Running && Connected && !NeedsRestart;

    internal (string Heading, string Detail, SetupAction Action, string Caption) Describe() => Registration switch
    {
        Registration.None => (L.T("安装 PowerPoint 加载项"), L.T("安装后，工具会出现在 PowerPoint 的“PPT 增强”选项卡。"),
            SetupAction.Install, L.T("安装加载项")),
        Registration.Disabled => (L.T("加载项已停用"), L.T("启用后，PowerPoint 启动时会自动加载“PPT 增强”选项卡。"),
            SetupAction.Install, L.T("重新启用")),
        Registration.Older => (L.F("更新到 PptEase {0}", VersionLabel), L.T("此电脑已安装较早的版本。更新会保留本地草稿和演示文稿。"),
            SetupAction.Install, L.T("更新加载项")),
        Registration.Newer => (L.T("已安装更高版本"), L.T("请从 PowerPoint 的“PPT 增强”选项卡打开新版维护窗口。"),
            Running ? SetupAction.Return : SetupAction.Open, Running ? L.T("返回 PowerPoint") : L.T("打开 PowerPoint")),
        Registration.Incomplete => (L.T("需要修复加载项"), L.T("安装文件或启动设置不完整。修复后，请重新打开 PowerPoint。"),
            SetupAction.Install, L.T("修复加载项")),
        Registration.Conflict => (L.T("安装位置已被占用"), L.T("已存在同名注册项，无法确认归属。PptEase 未更改这些设置。"),
            SetupAction.Refresh, L.T("重新检查")),
        Registration.Unknown => (L.T("无法读取安装状态"), L.T("请检查当前账户的访问权限，然后重新检查。"),
            SetupAction.Refresh, L.T("重新检查")),
        _ when !Running => (L.T("加载项已安装"), L.T("打开 PowerPoint，选择“PPT 增强”选项卡。可以直接关闭此窗口。"),
            SetupAction.Open, L.T("打开 PowerPoint")),
        _ when NeedsRestart => (L.T("请重新打开 PowerPoint"), L.T("当前窗口仍在使用旧版。请保存文稿，退出所有 PowerPoint 窗口后重新打开。"),
            SetupAction.Return, L.T("返回 PowerPoint")),
        _ when Ready => (L.T("已连接到 PowerPoint"), L.T("工具在“PPT 增强”选项卡。关闭此窗口不会停用加载项。"),
            SetupAction.Return, L.T("返回 PowerPoint")),
        _ => (L.T("正在等待 PowerPoint 连接"), L.T("如果功能区没有出现“PPT 增强”，请保存文稿并重启 PowerPoint。"),
            SetupAction.Refresh, L.T("重新检查"))
    };

    // Omit document names, filesystem paths, runtime logs and process IDs.
    internal string Diagnostics() => $"PptEase {VersionLabel} ({L.Language})\n" +
        $"Windows {Environment.OSVersion.Version} / {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}\n" +
        $"Registration = {Registration}\nPowerPoint = {(Running ? "Running" : "Closed")}\n" +
        $"Connected = {Connected}\nHost = {(HostBuild.Length == 0 ? "-" : HostBuild)}\nPackage = {PackageBuild}";
}

public sealed partial class IntegrationInstaller
{
    private static readonly Lazy<Version> PackageVersion = new(() =>
        AssemblyName.GetAssemblyName(Path.Combine(AppContext.BaseDirectory, "Host", "PptEase.Host.dll")).Version!);

    internal static string PackageBuild => PackageVersion.Value.ToString();

    internal static Registration ReadRegistration()
    {
        try
        {
            using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var prog = user.OpenSubKey(Keys[0]);
            using var cls = user.OpenSubKey(Keys[1]);
            using var addin = user.OpenSubKey(Keys[2]);
            foreach (var key in new[] { prog, cls, addin })
                if (key != null && Convert.ToInt32(key.GetValue("PptEaseOwned", 0)) != 1) return Registration.Conflict;
            if (prog == null && cls == null && addin == null) return Registration.None;
            if (prog == null || cls == null || addin == null) return Registration.Incomplete;
            using var server = cls.OpenSubKey("InprocServer32");
            using var config = user.OpenSubKey(@"Software\PptEase");
            if (server?.GetValue("Assembly") is not string identity ||
                !Uri.TryCreate(server.GetValue("CodeBase") as string, UriKind.Absolute, out var uri) ||
                !uri.IsFile || uri.IsUnc || !File.Exists(uri.LocalPath) ||
                !File.Exists(config?.GetValue("ManagerPath") as string)) return Registration.Incomplete;
            var installed = new AssemblyName(identity).Version;
            if (installed == null) return Registration.Incomplete;
            if (installed > PackageVersion.Value) return Registration.Newer;
            int behavior = Convert.ToInt32(addin.GetValue("LoadBehavior", 0));
            if (behavior == 0) return Registration.Disabled;
            if (installed < PackageVersion.Value) return Registration.Older;
            return (behavior & 2) == 0 ? Registration.Incomplete : Registration.Current;
        }
        catch (Exception) { return Registration.Unknown; }
    }
}
