using System.IO;
using System.Text.Json;
using System.Text;
using PptEase.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private string baselineDraft="";
    private readonly System.Windows.Threading.DispatcherTimer saveTimer = new() {Interval=TimeSpan.FromMilliseconds(850)};
    private void QueueLocalSave()
    {
        if (closed || !targetReady || updatingPanel) return;
        saveTimer.Stop();
        saveTimer.Start();
    }
    internal string? DraftTestDirectory { get; set; }
    private sealed record DraftFile(string Source,string Parameters,string Dimensions,string Fps,string Backend,float Roughness,List<ShaderTexture> Textures,string? Reentry=null,double CoverTimeSeconds=0,string[]? DeclaredParameters=null);
    private string DraftDirectory=>DraftTestDirectory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PptEase","ShaderDrafts");
    private string draftSession=NewDraftId();
    private string? lastWrittenDraft;
    private static string NewDraftId() => DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8];
    private string DraftPath=>Path.Combine(DraftDirectory,draftSession+".json");
    private string CaptureDraft()=>JsonSerializer.Serialize(new DraftFile(code.Text.TrimStart('\uFEFF'),parameters.Text,dimensions.Text,frameRate.Text,component.Backend,(float)roughness.Value,component.Textures,reentry.SelectedIndex==1?"resume":"restart",coverTime,declaredParameters.ToArray()));
    private static IEnumerable<FileInfo> Sessions(string directory) => new DirectoryInfo(directory)
        .EnumerateFiles("????????-??????-????????.json")
        .Where(file=>System.Text.RegularExpressions.Regex.IsMatch(file.Name,@"^[0-9]{8}-[0-9]{6}-[a-f0-9]{8}\.json$"))
        .OrderByDescending(file=>file.LastWriteTimeUtc);

    private void SaveLocalDraft(bool force=false)
    {
        saveTimer.Stop();
        if (!targetReady) return;
        // A save can precede the debounce (Ctrl+Z then Ctrl+S). Keep even an unfinished draft recoverable.
        if (draftDebounce.IsEnabled)
            try { RefreshParameterPanel(); }
            catch (Exception e) when (e is JsonException or InvalidDataException) { }
        string text=CaptureDraft();
        // If the user has undone all edits, replace the stale autosave as well.
        if (!force && (text==lastWrittenDraft || text==baselineDraft && !File.Exists(DraftPath))) return;
        Directory.CreateDirectory(DraftDirectory);
        File.WriteAllText(DraftPath+".tmp",text);
        File.Move(DraftPath+".tmp",DraftPath,true);
        lastWrittenDraft=text;
        foreach(var old in Sessions(DraftDirectory).Skip(30))
            if(old.FullName!=DraftPath)try{old.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    private static DraftFile ReadSession(string path)
    {
        if (new FileInfo(path).Length>12*1024*1024) throw new InvalidDataException(L.T("草稿格式无效。"));
        var saved=JsonSerializer.Deserialize<DraftFile>(File.ReadAllText(path))??throw new InvalidDataException(L.T("草稿损坏。"));
        if(saved.Source==null||saved.Parameters==null||saved.Textures==null||saved.Dimensions==null||saved.Fps==null||
           !double.IsFinite(saved.CoverTimeSeconds)||saved.CoverTimeSeconds<0||saved.CoverTimeSeconds>float.MaxValue||
           !float.IsFinite(saved.Roughness)||saved.Textures.Any(t=>t==null)||saved.DeclaredParameters is { Length: >64 }||
           saved.DeclaredParameters?.Any(string.IsNullOrWhiteSpace)==true||saved.Backend is not ("HLSL" or "GLSL"))
            throw new InvalidDataException(L.T("草稿格式无效。"));
        return saved;
    }

    private Button restoreButton = null!;
    private sealed record DraftSummary(string Path,string Title,string Details);
    private static List<DraftSummary> RecentDrafts(string directory)
    {
        var list = new List<DraftSummary>();
        if (!Directory.Exists(directory)) return list;
        foreach (var file in Sessions(directory).Take(30))
        {
            if (list.Count==8) break;
            try
            {
                var draft=ReadSession(file.FullName);
                var labels=ShaderLanguage.ParameterComments(draft.Source)
                    .Select(s=>ShaderLanguage.ParameterName(s.Declaration)).OfType<string>().Take(4).ToArray();
                string details=labels.Length>0 ? string.Join(", ",labels) :
                    draft.Source.Split('\n',4).Select(row=>row.Trim()).FirstOrDefault(row=>row!="")??"";
                string title=$"{draft.Backend}    {draft.Dimensions}    {file.LastWriteTime:yyyy-MM-dd HH:mm:ss}";
                list.Add(new DraftSummary(file.FullName,title,details.Length>60?details[..60]+"…":details));
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        return list;
    }

    private async Task ShowRecentDrafts()
    {
        var entries=await Task.Run(()=>RecentDrafts(DraftDirectory));
        if (closed) return;
        var menu=new ContextMenu { PlacementTarget=restoreButton,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(new MenuItem {Header=entries.Count==0 ? L.T("暂无最近草稿") : L.T("最近的本地草稿"),IsEnabled=false});
        foreach (var entry in entries)
        {
            var label = new StackPanel { Margin=new Thickness(0,2,0,3) };
            label.Children.Add(new TextBlock {Text=entry.Title,FontWeight=FontWeights.SemiBold});
            label.Children.Add(new TextBlock {Text=entry.Details,Foreground=Muted,MaxWidth=330,TextTrimming=TextTrimming.CharacterEllipsis});
            var item = new MenuItem {Header=label, ToolTip=Path.GetFileName(entry.Path)};
            item.Click+=async (_,_)=>await Run(()=>RestoreSession(entry.Path));
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var browse=new MenuItem {Header=L.T("浏览其他草稿…")};
        browse.Click+=async (_,_)=>await Run(RestoreLocalDraft);
        menu.Items.Add(browse);
        menu.IsOpen=true;
    }

    private Task RestoreLocalDraft()
    {
        Directory.CreateDirectory(DraftDirectory);
        var picker=new Microsoft.Win32.OpenFileDialog{Title=L.T("选择要恢复的 Shader 草稿"),InitialDirectory=DraftDirectory,Filter=L.T("Shader 草稿 (*.json)|*.json")};
        return picker.ShowDialog(this)==true ? RestoreSession(picker.FileName) : Task.CompletedTask;
    }

    private Task RestoreSession(string path)
    {
        var saved=ReadSession(path);
        SaveLocalDraft();
        draftSession=NewDraftId();
        lastWrittenDraft=null;
        component.Textures=saved.Textures;parameters.Text=saved.Parameters;reentry.SelectedIndex=saved.Reentry=="resume"?1:0;
        dimensions.Text=saved.Dimensions;frameRate.Text=saved.Fps;roughness.Value=saved.Roughness;
        SetSource(saved.Backend,saved.Source);
        // Keep the last valid source-owned names when restoring half-written declarations.
        if (saved.DeclaredParameters!=null) declaredParameters.UnionWith(saved.DeclaredParameters);
        SetCoverTime(saved.CoverTimeSeconds);
        parameterLayout="";
        RefreshTextures();
        ScheduleDraftPreview();
        // Broken declarations and partially typed JSON must remain editable after a restart.
        try { RefreshParameterPanel(true); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            ResetParameterPanel();
            status.Text=L.T("已恢复本地草稿，尚未写入 PPT。")+" "+ex.Message;
            return Task.CompletedTask;
        }
        status.Text=L.T("已恢复本地草稿，尚未写入 PPT。");
        return Task.CompletedTask;
    }
    private void SetSource(string backend,string text)
    {
        declaredParameters.Clear();
        component.Backend=backend;
        code.SetBackend(backend);
        backendLabel.Text=backend;
        code.Text=text.TrimStart('\uFEFF');
        code.ScrollToHome();
        code.RefreshFolds();
    }

    private bool ConfirmReplace(string message) =>
        MessageBox.Show(this,message,"Shader Studio",MessageBoxButton.YesNo,MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    private void LoadSource(string backend,string text)
    {
        SaveLocalDraft();
        draftSession=NewDraftId();
        lastWrittenDraft=null;
        parameterLayout="";
        parameters.Text="{}";
        SetSource(backend,text);
        SetCoverTime(0);
        ScheduleDraftPreview();
        try { RefreshParameterPanel(true); }
        catch (InvalidDataException) { ResetParameterPanel(); throw; }
    }

    private Task OpenSource()
    {
        var picker=new Microsoft.Win32.OpenFileDialog {
            Title=L.T("打开源码"),Filter="Shader (*.hlsl;*.glsl;*.frag;*.fx)|*.hlsl;*.glsl;*.frag;*.fx"
        };
        if(picker.ShowDialog(this)!=true)return Task.CompletedTask;
        if(new FileInfo(picker.FileName).Length>4*262144+4)throw new InvalidDataException(L.T("Shader 源码为空或超过限制。"));
        string source=File.ReadAllText(picker.FileName,new UTF8Encoding(false,true)).TrimStart('\uFEFF');
        if(string.IsNullOrWhiteSpace(source)||source.Length>262144)throw new InvalidDataException(L.T("Shader 源码为空或超过限制。"));
        if(!ConfirmReplace(L.T("打开文件会替换当前源码和参数。当前草稿将保存在本机。继续？")))return Task.CompletedTask;
        LoadSource(Path.GetExtension(picker.FileName).ToLowerInvariant() is ".glsl" or ".frag" ? "GLSL" : "HLSL",source);
        status.Text=L.T("已打开源码，原文件不会自动更新。");
        return Task.CompletedTask;
    }

    private Task ExportSource()
    {
        string extension="."+component.Backend.ToLowerInvariant();
        var picker=new Microsoft.Win32.SaveFileDialog {
            Title=L.T("导出源码"), DefaultExt=extension, Filter=$"{component.Backend} (*{extension})|*{extension}",
            FileName="Shader"+extension,OverwritePrompt=true
        };
        if(picker.ShowDialog(this)!=true)return Task.CompletedTask;
        File.WriteAllText(picker.FileName,code.Text.TrimStart('\uFEFF'),new UTF8Encoding(false));
        status.Text=L.T("已导出源码。纹理和调参值保存在草稿中。");
        return Task.CompletedTask;
    }

    private Task SaveDraftCommand()
    {
        SaveLocalDraft(true);
        // The next automatic save gets its own file so Ctrl+S remains a recoverable checkpoint.
        draftSession=NewDraftId();
        status.Text=L.T("草稿已保存在本机，未写入 PPT");
        return Task.CompletedTask;
    }

    private void SetupEditorTools()
    {
        saveTimer.Tick+=(_,_)=>{
            saveTimer.Stop();
            try { if (!closed) SaveLocalDraft(); }
            catch(Exception ex) {status.Text=L.T("本地草稿保存失败：")+ex.Message;}
        };
        Closed+=(_,_)=>saveTimer.Stop();
        frameRate.TextChanged+=(_,_)=>QueueLocalSave();
        reentry.SelectionChanged+=(_,_)=>QueueLocalSave();
        parameters.TextChanged+=(_,_)=>QueueLocalSave();
        void UpdatePosition() => caretLabel.Text=L.F("行 {0}，列 {1}",code.TextArea.Caret.Line,code.TextArea.Caret.Column)+"    ";
        UpdatePosition();
        code.TextArea.Caret.PositionChanged+=(_,_)=>UpdatePosition();
        PreviewKeyDown+=async(_,e)=>{
            if (!targetReady) return;
            var modifiers=Keyboard.Modifiers;
            var pressed=e.Key==Key.System?e.SystemKey:e.Key;
            if (Keyboard.FocusedElement is ComboBox combo && (pressed==Key.F4 || pressed==Key.Escape && combo.IsDropDownOpen)) return;
            if (pressed==Key.Escape && Keyboard.FocusedElement is TextBox focused && (focused==timeLabel || focused.Tag is Slider)) return;
            Func<Task>? command=null;
            if(modifiers==ModifierKeys.Control)
            {
                switch(pressed)
                {
                    case Key.Z:
                    case Key.Y:
                        // Preserve the native undo history of focused inputs and the editor.
                        if (code.IsKeyboardFocusWithin || Keyboard.FocusedElement is TextBox) return;
                        command=()=>ApplyHistory(pressed==Key.Y);break;
                    case Key.S: command=SaveDraftCommand;break;
                    case Key.O: command=OpenSource;break;
                    case Key.Enter: command=CompileDraft;break;
                    case Key.F: OpenSearch(SearchMode.Find);break;
                    case Key.H: OpenSearch(SearchMode.Replace);break;
                    case Key.G: OpenSearch(SearchMode.GoTo);break;
                    case Key.D0: code.Zoom(0);break;
                    default:return;
                }
            }
            else if(modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&pressed==Key.S)command=ExportSource;
            else if(modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&pressed==Key.P)BeginSlider();
            else if(modifiers==ModifierKeys.Alt && pressed is Key.Left or Key.Right)
                command=()=>StepFrame(pressed==Key.Left?-1:1);
            else if(modifiers is ModifierKeys.None or ModifierKeys.Shift)
            {
                switch(pressed)
                {
                    case Key.F1:command=ShowKeys;break;
                    case Key.F4:ToggleProperties();break;
                    case Key.F11:TogglePreviewSize();break;
                    case Key.Escape when sliderForm.Visibility==Visibility.Visible:CancelSlider();code.TextArea.Focus();break;
                    case Key.Escape when previewExpanded:TogglePreviewSize();break;
                    case Key.F3:FindNext(modifiers==ModifierKeys.Shift);break;
                    case Key.F6:command=TogglePlayback;break;
                    case Key.F8:NextIssue(modifiers==ModifierKeys.Shift);break;
                    case Key.Escape when searchBar.Visibility==Visibility.Visible:CloseSearch();break;
                    default:return;
                }
            }
            else return;
            e.Handled=true;
            if(command!=null)await Run(command);
        };
        Closing+=(_,e)=>{
            try{SaveLocalDraft();}
            catch(Exception ex){
                status.Text=L.T("本地草稿保存失败：")+ex.Message;
                e.Cancel=true;
                MessageBox.Show(this,L.T("草稿尚未保存，请复制源码备份后重试。\n")+ex.Message,L.T("草稿保存失败"),MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        };
    }
}
