using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PptEase.Localization;
using System.Windows.Threading;

namespace PptEase.Shader;

// Stores a native cover once. Live playback is handled by the GPU runtime.
public sealed partial class ShaderComponentWindow : Window
{
    private readonly Func<string,object?,Task<JsonElement>> request;
    private readonly Grid coverHost = new() { Width=1, Height=1, IsHitTestVisible=false,
        HorizontalAlignment=HorizontalAlignment.Left, VerticalAlignment=VerticalAlignment.Top };
    private bool targetReady;
    private Button retryLoad = null!;
    private readonly ShaderCodeEditor code = new();
    private readonly bool localOnly;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider roughness = new() { Minimum = 0, Maximum = 1, Value = .3, Width = 120 };
    private readonly TextBox parameters = new() { Text = "{}", MinHeight = 48, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox textureName = new() { Text = "previewTexture", Width = 110, Margin = new Thickness(4) };
    private readonly TextBox dimensions = new() { Text = "800x600", Width=90, Margin=new Thickness(4) };
    private readonly TextBox frameRate = new() { Text="60", Width=40, Margin=new Thickness(4) };
    private readonly DispatcherTimer parameterTimer = new(DispatcherPriority.Render) { Interval=TimeSpan.FromMilliseconds(24) };
    private bool sendingParameters;
    private long compiledRevision=-1;
    private readonly ComboBox reentry = new() { Width=140, Margin=new Thickness(4) };
    private ShaderComponent component = new() { Source = StudioExample.Hlsl, Width=800, Height=600, FramesPerSecond=60 };
    private string? key;
    private bool busy, closed;

    public ShaderComponentWindow(int pid, string? shapeKey) : this(pid,shapeKey,null) { }

    internal ShaderComponentWindow(int pid, string? shapeKey, Func<string,object?,Task<JsonElement>>? transport)
    {
        var host = new HostClient(targetPid: pid);
        request = transport ?? ((operation,payload) => host.RequestAsync(operation,payload));
        key = shapeKey;
        targetReady=shapeKey==null;
        localOnly = pid <= 0;
        reentry.Items.Add(L.T("重新开始"));
        reentry.Items.Add(L.T("继续播放"));
        reentry.SelectedIndex = 0;
        code.Text = component.Source;
        BuildWorkspace();
        roughness.ValueChanged += (_,_) => ScheduleParameterUpdate();
        parameterTimer.Tick += async (_,_) =>
        {
            if (sendingParameters) return;
            parameterTimer.Stop();
            long revision=draftRevision;
            if (closed || revision!=compiledRevision || hasCompileError) return;
            sendingParameters=true;
            try
            {
                await draftPreview.UpdateParametersAsync(ReadParameters());
                if (!closed && revision==draftRevision && !hasCompileError && !draftCompiling)
                    draftState.Text = L.T("参数已更新，仅用于预览");
            }
            catch (Exception ex) { if (!closed && revision==draftRevision && !hasCompileError) draftState.Text = ex.Message; }
            finally { sendingParameters=false; }
        };
        Loaded += async (_,_) =>
        {
            if (key != null) await Run(OpenTarget);
            if (!closed && ShowActivated) code.TextArea.Focus();
        };
        Closed += (_,_) => { closed = true; parameterTimer.Stop(); };
    }

    private void ScheduleParameterUpdate()
    {
        if (closed || updatingPanel || !targetReady) return;
        // Throttle the live view; starting an active timer again on every mouse move would starve it.
        if (!parameterTimer.IsEnabled) parameterTimer.Start();
        QueueLocalSave();
    }

    private Task SwitchBackend()
    {
        if (!ConfirmReplace(L.T("切换会替换当前编辑器中的源码为另一后端示例，文稿中的组件在编译写入前不变。继续？"))) return Task.CompletedTask;
        string backend = component.Backend == "HLSL" ? "GLSL" : "HLSL";
        var starters=StudioExample.All();
        var current=starters.FirstOrDefault(item=>item.Source(component.Backend)==code.Text);
        string source = (current??starters[0]).Source(backend);
        LoadSource(backend, source);
        status.Text = L.T("当前后端：") + backend;
        return Task.CompletedTask;
    }

    private Task ImportTexture()
    {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = global::PptEase.Localization.L.T("纹理|*.png;*.jpg;*.jpeg") };
            if (dialog.ShowDialog(this) == true) {
                var info = new FileInfo(dialog.FileName); if (info.Length > 2 * 1024 * 1024) throw new InvalidDataException(global::PptEase.Localization.L.T("纹理最大 2 MiB。"));
                string name = textureName.Text.Trim();
                var texture = new ShaderTexture { Name = name, Mime = info.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg", Data = Convert.ToBase64String(File.ReadAllBytes(dialog.FileName)) };
                var before = component.Textures.ToList();
                component.Textures.RemoveAll(t => t.Name == name); component.Textures.Add(texture);
                try { component.Validate(); } catch { component.Textures = before; throw; }
                RefreshTextures();ScheduleDraftPreview();status.Text = global::PptEase.Localization.L.T("已载入纹理 ") + name + global::PptEase.Localization.L.T("；正在更新草稿预览，尚未写入文稿。");
            }
            return Task.CompletedTask;
    }

    private Task RemoveTexture()
    {
        if (component.Textures.RemoveAll(t => t.Name == textureName.Text.Trim()) == 0)
            throw new InvalidOperationException(L.T("请选择要移除的纹理。"));
        RefreshTextures();
        ScheduleDraftPreview();
        status.Text = L.T("已移除指定纹理；正在更新草稿预览，尚未写入文稿。");
        return Task.CompletedTask;
    }

    private Dictionary<string,float> ReadParameters()
    {
        var values=JsonSerializer.Deserialize<Dictionary<string,float>>(parameters.Text)??throw new InvalidDataException(global::PptEase.Localization.L.T("参数必须是 JSON 对象。"));
        values["roughness"]=(float)roughness.Value;return values;
    }
    private async Task ApplyLiveParameters()
    {
        if(key==null)throw new InvalidOperationException(global::PptEase.Localization.L.T("请先编译并写入组件。"));
        RefreshParameterPanel();
        await request("shaderSetParameters",new{key,parameters=ReadParameters()});
        status.Text=global::PptEase.Localization.L.T("已更新播放中的参数。要保留这些值，请点“写入参数”并保存文稿。");
    }
    private async Task SaveParameters()
    {
        if(key==null)throw new InvalidOperationException(global::PptEase.Localization.L.T("请先编译并写入组件。"));
        RefreshParameterPanel();
        var values=ReadParameters();
        var reply=await request("shaderGet",new{key});
        var saved=reply.GetProperty("Component").Deserialize<ShaderComponent>()!;
        if (closed) return;
        if (!saved.Parameters.Keys.ToHashSet().SetEquals(values.Keys))
            throw new InvalidOperationException(L.T("参数列表已更改，请先点“写入幻灯片”。"));
        saved.Parameters=values;saved.Validate();
        await request("shaderUpdate",new{key,component=saved});
        component.Parameters=saved.Parameters;
        status.Text=global::PptEase.Localization.L.T("参数已写入组件。保存 PPT 文稿后保留。源码未修改。");
    }

    private async Task Run(Func<Task> action)
    {
        if (busy || closed) return;
        busy = true;
        try { await action(); }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { busy = false; }
    }

    private async Task SetPlayback(bool play)
    {
        if (key == null) throw new InvalidOperationException(global::PptEase.Localization.L.T("请先编译并写入组件。"));
        var reply = await request("shaderGet", new { key });
        var saved = reply.GetProperty("Component").Deserialize<ShaderComponent>() ?? throw new InvalidDataException(global::PptEase.Localization.L.T("组件数据无效。"));
        if (closed) return;
        saved.AutoPlay = play;
        await request("shaderUpdate",new { key, component=saved });
        component.AutoPlay=play;
        if(play)await request("shaderEnsureRuntime",null);
        status.Text=play?global::PptEase.Localization.L.T("GPU 后台播放已启动；离开本页停止，切页期间显示封面。实际状态见安装与维护中的诊断。"):global::PptEase.Localization.L.T("已停止 GPU 播放，显示原生封面。");
        if(play)await ReadPlaybackStatus();
    }
    private async Task ReadPlaybackStatus()
    {
        var state=await request("shaderScene",new{});
        if(!state.TryGetProperty("InteractionVersion",out var interaction)||interaction.GetInt32()<2){status.Text=global::PptEase.Localization.L.T("当前加载项不支持二维控件。请更新加载项，保存文稿后重启 PowerPoint。");return;}
        var item=state.GetProperty("Components").EnumerateArray().FirstOrDefault(i=>i.GetProperty("Key").GetString()==key);
        if(item.ValueKind==JsonValueKind.Undefined){status.Text=global::PptEase.Localization.L.T("当前页面没有匹配的播放组件。请选中组件后重新打开“编辑 Shader”，再点播放。");return;}
        if(!item.TryGetProperty("Placement",out var placement)){status.Text=global::PptEase.Localization.L.T("PPT 仍加载旧版宿主，请安装修复并重启 PPT。");return;}
        status.Text=placement.GetProperty("Visible").GetBoolean()?global::PptEase.Localization.L.T("组件已就位。如未播放，请在“安装与维护”中查看最近的 Shader 日志。"):global::PptEase.Localization.L.T("未进入实时播放：")+placement.GetProperty("Reason").GetString();
    }

    private async Task OpenTarget()
    {
        if (closed || key==null || targetReady) return;
        status.Text=L.T("正在读取 PowerPoint 组件…");
        retryLoad.Visibility=Visibility.Collapsed;
        try
        {
            await LoadComponent();
            if (closed) return;
            targetReady=true;
            UpdateHostCommands();
            refreshBindingAvailability?.Invoke();
        }
        catch (Exception ex)
        {
            if (closed) return;
            retryLoad.Visibility=Visibility.Visible;
            status.Text=L.T("组件读取失败，尚未写入任何内容。")+ex.Message;
        }
    }

    private async Task LoadComponent()
    {
        var reply = await request("shaderGet", new { key });
        if (closed) return;
        var loaded = reply.GetProperty("Component").Deserialize<ShaderComponent>() ?? throw new InvalidDataException(L.T("缺少组件数据。"));
        loaded.Validate();
        component=loaded;
        SetSource(component.Backend, component.Source);
        SetCoverTime(component.CoverTimeSeconds);
        dimensions.Text=component.Width+"x"+component.Height;frameRate.Text=component.FramesPerSecond.ToString();reentry.SelectedIndex=component.Reentry=="resume"?1:0;
        if (component.Parameters.TryGetValue("roughness", out float value)) roughness.Value = value;
        parameters.Text = JsonSerializer.Serialize(component.Parameters.Where(p => p.Key != "roughness").ToDictionary(p => p.Key, p => p.Value));
        RefreshTextures();
        // Even a broken @param should be editable, so let the compiler explain it in the draft.
        try { RefreshParameterPanel(true); }
        catch (InvalidDataException) { ResetParameterPanel(); }
        baselineDraft=CaptureDraft();
        ScheduleDraftPreview();
        status.Text = global::PptEase.Localization.L.T("已从文稿读取组件；修改源码后编译写入。后端：") + component.Backend;
    }

    private async Task CompileAndApply()
    {
        if (!targetReady || localOnly) return;
        RefreshParameterPanel();
        var snapshot=ReadDraft();
        string applyingDraft=CaptureDraft();
        if(!int.TryParse(frameRate.Text,out int fps))throw new InvalidDataException(global::PptEase.Localization.L.T("帧率须为整数。"));
        snapshot.FramesPerSecond=fps;snapshot.Reentry=reentry.SelectedIndex==1?"resume":"restart";
        int originalBindingCount=component.Bindings.Count;
        snapshot.Bindings=component.Bindings.Where(b=>snapshot.Parameters.ContainsKey(b.Parameter)).ToList();snapshot.Validate();
        // Work on an immutable snapshot; failed compilation never mutates the saved component.
        using var candidate=new ComponentRenderer(snapshot,coverHost);
        try { await candidate.InitializeAsync(); }
        catch (Exception ex)
        {
            if (!closed && CaptureDraft() == applyingDraft) SetCompileError(ex.Message);
            return;
        }
        if(closed)return;
        string cover=await candidate.RenderAsync(snapshot.CoverTimeSeconds);
        if(closed)return;
        if (cover.Length>8*1024*1024) throw new InvalidDataException(L.T("帧数据超出限制。"));
        var reply=await request(key==null?"shaderCreate":"shaderUpdate",new{key,component=snapshot,preserveBindings=true});
        key=reply.GetProperty("Key").GetString();snapshot.Bindings=reply.GetProperty("Component").Deserialize<ShaderComponent>()!.Bindings;component=snapshot;
        if(closed)return;
        UpdateHostCommands();
        refreshBindingAvailability?.Invoke();
        try{await request("shaderFrame",new{key,png=cover});}
        catch(Exception ex){status.Text=global::PptEase.Localization.L.T("组件源码已写入，但封面更新失败。请重新编译并写入以刷新封面：")+ex.Message;return;}
        bool editedDuringApply=CaptureDraft()!=applyingDraft;
        if (!editedDuringApply && snapshot.Bindings.Count!=originalBindingCount) RefreshParameterPanel(true);
        if(!editedDuringApply) { baselineDraft=CaptureDraft(); draftState.Text=L.T("已写入幻灯片"); }
        status.Text=global::PptEase.Localization.L.T("已写入幻灯片。请在 PowerPoint 中保存文稿。");
        if(editedDuringApply)status.Text+=global::PptEase.Localization.L.T(" 编译期间的新修改仍是未应用草稿。");
        if(snapshot.Bindings.Count<originalBindingCount)status.Text+=global::PptEase.Localization.L.T(" 已解除 ")+(originalBindingCount-snapshot.Bindings.Count)+global::PptEase.Localization.L.T(" 个已移除参数的绑定，原控件形状仍保留。");
    }

}
