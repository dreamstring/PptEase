using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private readonly StackPanel parameterRows=new();
    private readonly StackPanel textureRows=new();
    private bool updatingPanel;
    private Action? refreshBindingAvailability;
    private static bool TryRange(TextBox low, TextBox high, out (double Low, double High) range)
    {
        range=default;
        if (!float.TryParse(low.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float a) ||
            !float.TryParse(high.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float b) ||
            !float.IsFinite(a) || !float.IsFinite(b) || a>=b) return false;
        range=(a,b);
        return true;
    }
    private readonly StackPanel bindingPanel = new() { Margin = new Thickness(0,8,0,0) };
    private string parameterLayout = "", panelValues = "";
    private HashSet<string> declaredParameters = new(StringComparer.Ordinal);
    private static readonly Regex FloatUniform = new(@"\buniform\s+(?:(?:highp|mediump|lowp)\s+)?float\s+(\w+)\s*;", RegexOptions.Compiled);

    private string[] activeParameters = [];
    private string? selectedParameter, selectedParameterY;

    private void RefreshTextures()
    {
        code.SetBindings(activeParameters,component.Textures.Select(t=>t.Name));
        textureRows.Children.Clear();
        foreach(var texture in component.Textures){
            var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,6,0,6)};
            try{using var stream=new MemoryStream(Convert.FromBase64String(texture.Data));var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();row.Children.Add(new Image{Source=image,Width=44,Height=44,Stretch=Stretch.UniformToFill});}catch{}
            row.Children.Add(new TextBlock{Text=texture.Name,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            var select=new Button {Content=row, HorizontalContentAlignment=HorizontalAlignment.Left, BorderThickness=new Thickness(0), ToolTip=texture.Name};
            select.Click+=(_,_)=>textureName.Text=texture.Name;
            textureRows.Children.Add(select);
        }
    }
    private async Task RequireSavedParameters(params string[] names)
    {
        if(key==null)throw new InvalidOperationException(L.T("请先编译并写入组件，再创建放映控件。"));
        var reply=await request("shaderGet",new{key});
        var saved=reply.GetProperty("Component").Deserialize<ShaderComponent>()??throw new InvalidDataException(L.T("文稿组件已不存在，请重新选择组件。"));
        if(names.Any(name=>!saved.Parameters.ContainsKey(name)))throw new InvalidOperationException(L.T("选中的参数尚未写入文稿组件。请先编译并写入幻灯片，再绑定控件。"));
    }
    private void LocateParameter(string name)
    {
        ShowCode();
        int start=-1;
        foreach (var (offset,text) in ShaderLanguage.ParameterComments(code.Text))
            if (ShaderLanguage.ParameterName(text)==name)
            {
                start=code.Text.IndexOf(name,code.Text.IndexOf("@param",offset,StringComparison.Ordinal)+6,StringComparison.Ordinal);
                break;
            }
        if (start<0)
        {
            string clean=ShaderLanguage.StripComments(code.Text);
            var uniform=FloatUniform.Matches(clean).FirstOrDefault(m => m.Groups[1].Value==name);
            var use=Regex.Match(clean,@"\b"+Regex.Escape(name)+@"\b");
            start=uniform?.Groups[1].Index ?? (use.Success?use.Index:-1);
        }
        if (start<0) {status.Text=L.F("源码中找不到 {0}。",name);return;}
        code.TextArea.Focus();
        code.Reveal(start,name.Length);
    }

    private void ResetParameterPanel()
    {
        activeParameters=[];
        parameterLayout=panelValues="";
        parameterRows.Children.Clear();
        bindingPanel.Children.Clear();
        refreshBindingAvailability=null;
        code.SetBindings(activeParameters,component.Textures.Select(t=>t.Name));
    }

    private void RefreshParameterPanel(bool force=false)
    {
        if(updatingPanel)return;updatingPanel=true;
        try{
            var values=JsonSerializer.Deserialize<Dictionary<string,float>>(parameters.Text)
                ?? throw new InvalidDataException(L.T("参数必须是 JSON 对象。"));
            var defaults=new Dictionary<string,float>();
            var ranges=new Dictionary<string,(double Min,double Max)>();
            var declared=new HashSet<string>(StringComparer.Ordinal);
            string sourceText=code.Text;
            foreach (var (_,comment) in ShaderLanguage.ParameterComments(sourceText))
            {
                string[] parts=comment.Split((char[]?)null,6,StringSplitOptions.RemoveEmptyEntries);
                string name=parts.Length>1 ? parts[1] : "@param";
                if (name is "time" or "resolution" or "roughness") continue;
                static bool Scalar(string s, out float v) =>
                    float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out v) && float.IsFinite(v);
                if (parts.Length<5 || !Scalar(parts[2],out var min) || !Scalar(parts[3],out var max)
                    || !Scalar(parts[4],out var initial) || min>=max || initial<min || initial>max)
                    throw new InvalidDataException(L.T("参数范围无效：")+name);
                ranges[name]=(min,max);
                defaults[name]=initial;
                declared.Add(name);
                values.TryAdd(name,initial);
            }
            if(component.Backend=="GLSL")
                foreach(Match match in FloatUniform.Matches(ShaderLanguage.StripComments(sourceText)))
                {
                    string name=match.Groups[1].Value;
                    if (name is "time" or "roughness" or "resolution") continue;
                    declared.Add(name);
                    values.TryAdd(name,0);
                }
            // Remove floats owned by deleted declarations, keeping JSON-only values.
            foreach (string old in declaredParameters)
                if (!declared.Contains(old)) values.Remove(old);
            if (values.Count + (values.ContainsKey("roughness")?0:1)>64)
                throw new InvalidDataException(L.T("Shader 参数或纹理数量超出限制。"));
            declaredParameters=declared;
            string json=JsonSerializer.Serialize(values);
            var signature = JsonSerializer.Serialize(new {
                backend=component.Backend, names=values.Keys, defaults, ranges=ranges.Select(pair => new {pair.Key,pair.Value.Min,pair.Value.Max}),
                bindings=component.Bindings
            });
            // Do not tear down a user's active tab, selection or range fields during background compiles.
            if (!force && parameterLayout == signature && panelValues==json && parameters.Text==json) return;
            parameterLayout = signature;
            activeParameters=values.Keys.ToArray();
            code.SetBindings(activeParameters,component.Textures.Select(t=>t.Name));
            parameters.Text=panelValues=json;
            parameterRows.Children.Clear();
            bindingPanel.Children.Clear();
            if (values.Count == 0)
                parameterRows.Children.Add(new TextBlock {Text=L.T("在源码中声明可调参数，例如")+Environment.NewLine+"// @param gain 0 2 1", TextWrapping=TextWrapping.Wrap, Foreground=Muted, Margin=new Thickness(0,6,0,12)});
            var removedBindings=component.Bindings.Where(b=>!values.ContainsKey(b.Parameter)&&b.Parameter!="roughness").Select(b=>b.Parameter).Distinct().ToArray();
            if(removedBindings.Length>0)parameterRows.Children.Add(new TextBlock{Text=L.T("这些参数已从草稿移除，应用时将解除绑定：")+string.Join("、",removedBindings),Foreground=Brushes.DarkOrange,TextWrapping=TextWrapping.Wrap});
            var links=new Dictionary<string,Button>(StringComparer.Ordinal);
            var sliders=new Dictionary<string,Slider>(StringComparer.Ordinal);
            bool rehearsing=false;
            Action? refreshControl=null;
            var names=values.Keys.Where(n=>n!="roughness").ToArray();
            var target=new ComboBox{ItemsSource=names,SelectedIndex=names.Length>0?0:-1,Tag="X"};
            foreach(var pair in values.Where(p=>p.Key!="roughness")){
                string name=pair.Key;var range=ranges.TryGetValue(name,out var found)?found:(Math.Min(0,pair.Value),Math.Max(1,pair.Value));
                var box=new StackPanel{Tag=name,Margin=new Thickness(0,6,0,8)};parameterRows.Children.Add(box);
                var heading=new DockPanel();
                box.Children.Add(heading);
                var slider=new Slider{Minimum=Math.Min(range.Item1,pair.Value),Maximum=Math.Max(range.Item2,pair.Value),Value=pair.Value,Margin=new Thickness(0,3,0,3)};
                sliders.Add(name,slider);
                slider.SmallChange=(slider.Maximum-slider.Minimum)/100;
                slider.LargeChange=slider.SmallChange*10;
                System.Windows.Automation.AutomationProperties.SetName(slider,name);
                if (defaults.TryGetValue(name,out float initial))
                {
                    var reset=Tool("\uE72C",L.F("还原 {0} 的默认值 {1}",name,initial.ToString("G7",CultureInfo.InvariantCulture)),()=>slider.Value=initial);
                    reset.Width=26;reset.Height=reset.MinHeight=22;
                    reset.Content=Glyph("\uE72C",13,Muted);
                    void UpdateReset() => reset.IsEnabled=(float)slider.Value!=initial;
                    slider.ValueChanged+=(_,_)=>UpdateReset();
                    UpdateReset();
                    DockPanel.SetDock(reset,Dock.Right);
                    heading.Children.Add(reset);
                }
                if (!localOnly)
                {
                    var link=Tool("\uE71B",L.F("设置 {0} 的放映控件",name),()=>{
                        target.SelectedItem=name;
                        propertiesTabs.SelectedIndex=1;
                        target.BringIntoView();
                    });
                    link.Width=26;link.Height=link.MinHeight=22;
                    links.Add(name,link);
                    DockPanel.SetDock(link,Dock.Right);
                    heading.Children.Add(link);
                }
                var label=new Button
                {
                    Content=new TextBlock{Text=name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis},
                    HorizontalAlignment=HorizontalAlignment.Left,ToolTip=L.F("在源码中定位 {0}",name),
                    Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(1,0,5,0),MinHeight=22
                };
                label.Click+=(_,_)=>LocateParameter(name);
                heading.Children.Add(label);
                string Display() => ((float)slider.Value).ToString("G7",CultureInfo.InvariantCulture);
                var valueBox=new TextBox{Tag=slider,Text=Display(),Width=78,ToolTip=L.T("用 ↑ ↓ 微调，按住 Shift 加大步长。"),Margin=new Thickness(10,2,0,2),VerticalContentAlignment=VerticalAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(valueBox,name);
                var valueRow=new DockPanel();DockPanel.SetDock(valueBox,Dock.Right);valueRow.Children.Add(valueBox);valueRow.Children.Add(slider);box.Children.Add(valueRow);
                void CommitValue()
                {
                    if (valueBox.Text!=Display() && float.TryParse(valueBox.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var v) && float.IsFinite(v))
                        slider.Value=Math.Clamp(v,slider.Minimum,slider.Maximum);
                    valueBox.Text=Display();
                }
                valueBox.LostKeyboardFocus+=(_,_)=>CommitValue();
                valueBox.GotKeyboardFocus+=(_,_)=>valueBox.SelectAll();
                valueBox.PreviewMouseLeftButtonDown+=(_,e)=>{if (!valueBox.IsKeyboardFocusWithin){e.Handled=true;valueBox.Focus();}};
                valueBox.PreviewKeyDown+=(_,e)=>{
                    if (e.Key==Key.Enter) CommitValue();
                    else if (e.Key==Key.Escape) valueBox.Text=Display();
                    else if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
                    {
                        CommitValue();
                        double delta=Keyboard.Modifiers==ModifierKeys.Shift?slider.LargeChange:slider.SmallChange;
                        slider.Value=Math.Clamp(slider.Value+(e.Key==Key.Up?delta:-delta),slider.Minimum,slider.Maximum);
                    }
                    else return;
                    valueBox.SelectAll();
                    e.Handled=true;
                };
                slider.ValueChanged+=(_,_)=>{
                    if (rehearsing) { valueBox.Text=Display(); return; }
                    try {
                        var current=ReadParameters();
                        current.Remove("roughness");
                        current[name]=(float)slider.Value;
                        parameters.Text=panelValues=JsonSerializer.Serialize(current);
                        valueBox.Text=Display();
                        refreshControl?.Invoke();
                        ScheduleParameterUpdate();
                    } catch (Exception ex) { status.Text=ex.Message; }
                };
            }
            var type = new ComboBox { ItemsSource=new[]{L.T("滑块"),L.T("圆盘"),L.T("复选框"),L.T("方形坐标")}, SelectedIndex=0 };
            var targetY = new ComboBox { ItemsSource=names,SelectedIndex=names.Length>1?1:-1 };
            var appearance = new ComboBox { ItemsSource=new[]{L.T("深色蓝"),L.T("浅色蓝"),L.T("石墨银"),L.T("琥珀")}, SelectedIndex=0 };
            if (selectedParameter != null && names.Contains(selectedParameter)) target.SelectedItem=selectedParameter;
            if (selectedParameterY != null && names.Contains(selectedParameterY) && selectedParameterY!=target.SelectedItem as string) targetY.SelectedItem=selectedParameterY;
            (DockPanel Row,TextBlock Label) Field(string text, FrameworkElement content)
            {
                var line = new DockPanel { Margin=new Thickness(0,0,0,8) };
                var label = new TextBlock { Text=text,Foreground=Muted,Width=92,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap };
                line.Children.Add(label);
                content.Margin=default;
                line.Children.Add(content);
                bindingPanel.Children.Add(line);
                return (line,label);
            }
            Field(L.T("控件类型"),type);
            var xLabel=Field(L.T("目标参数"),target).Label;
            var yField=Field(L.T("Y 轴参数"),targetY).Row;
            Field(L.T("外观"),appearance);
            var example=new ControlPreview {Margin=new Thickness(0,3,0,0)};
            var readout=new TextBlock {Foreground=Muted,FontFamily=new FontFamily("Consolas"),TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            var previewLabel=new DockPanel { Margin=new Thickness(0,4,0,3) };
            previewLabel.Children.Add(new TextBlock { Text=L.T("试用控件"),Foreground=Muted,Margin=new Thickness(0,0,5,0) });
            previewLabel.Children.Add(readout);
            bindingPanel.Children.Add(previewLabel);
            bindingPanel.Children.Add(example);
            var low=new TextBox{Tag="xmin"}; var high=new TextBox();
            var lowY=new TextBox(); var highY=new TextBox();
            static Grid Range(TextBox a, TextBox b)
            {
                var row=new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(16) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var separator=new TextBlock {Text="–",Foreground=Muted,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                Grid.SetColumn(separator,1); Grid.SetColumn(b,2);
                row.Children.Add(a);row.Children.Add(separator);row.Children.Add(b);
                return row;
            }
            var rangeField=Field(L.T("取值范围"),Range(low,high));
            rangeField.Row.Margin=new Thickness(0,12,0,8);
            var rangeLabel=rangeField.Label;
            var yRow=Field(L.T("Y 轴范围"),Range(lowY,highY)).Row;
            void LoadRanges(bool onlyY=false){
                var px=target.SelectedItem as string;var py=targetY.SelectedItem as string;
                var x=px!=null&&ranges.TryGetValue(px,out var r)?r:(0d,1d);
                var y=py!=null&&ranges.TryGetValue(py,out var r2)?r2:(0d,1d);
                var savedX=component.Bindings.FirstOrDefault(b=>b.Parameter==px);var savedY=component.Bindings.FirstOrDefault(b=>b.Parameter==py);
                if(savedX!=null)x=(savedX.Minimum,savedX.Maximum);if(savedY!=null)y=(savedY.Minimum,savedY.Maximum);
                if (!onlyY)
                {
                    low.Text=((float)x.Item1).ToString("R",CultureInfo.InvariantCulture);
                    high.Text=((float)x.Item2).ToString("R",CultureInfo.InvariantCulture);
                }
                lowY.Text=((float)y.Item1).ToString("R",CultureInfo.InvariantCulture);highY.Text=((float)y.Item2).ToString("R",CultureInfo.InvariantCulture);
            }
            var state=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)};
            var fields=new Control[]{type,target,targetY,appearance,low,high,lowY,highY};
            var labels=new[]{L.T("控件类型"),L.T("目标参数"),L.T("Y 轴参数"),L.T("外观预设"),L.T("最小值"),L.T("最大值"),L.T("Y 轴最小值"),L.T("Y 轴最大值")};
            for (int i=0;i<fields.Length;i++) System.Windows.Automation.AutomationProperties.SetName(fields[i],labels[i]);
            bool Pair() => type.SelectedIndex is 1 or 3;
            string? RangeError()
            {
                if (Pair() && (targetY.SelectedItem == null || Equals(target.SelectedItem,targetY.SelectedItem)))
                    return L.T("二维控件需要两个不同参数。");
                if (!TryRange(low,high,out _) || (Pair() && !TryRange(lowY,highY,out _)))
                    return L.T("请输入有效范围，最大值必须大于最小值。");
                return null;
            }
            void UpdatePreview()
            {
                double Fraction(ComboBox axis, TextBox min, TextBox max)
                {
                    if (axis.SelectedItem is not string name || !TryRange(min,max,out var r)) return .5;
                    return (sliders[name].Value-r.Low)/(r.High-r.Low);
                }
                bool valid=target.SelectedItem!=null && RangeError()==null;
                example.IsEnabled=valid;
                example.Configure(type.SelectedIndex,appearance.SelectedIndex,Fraction(target,low,high),Fraction(targetY,lowY,highY));
                string Number(ComboBox axis) => ((float)sliders[(string)axis.SelectedItem].Value).ToString("G5",CultureInfo.InvariantCulture);
                readout.Text=!valid ? "" : Pair() ? $"X {Number(target)}   Y {Number(targetY)}" : Number(target);
            }
            refreshControl=UpdatePreview;
            example.Adjusted+=(x,y)=>{
                if (!example.IsEnabled || !bindingPanel.Children.Contains(example)) return;
                // Both axes belong to one draft update. Slider events may refresh
                // their labels but cannot feed a second change back to the handle.
                try
                {
                    var current=ReadParameters();
                    current.Remove("roughness");
                    void Apply(ComboBox axis,TextBox min,TextBox max,double fraction)
                    {
                        if (axis.SelectedItem is not string name || !TryRange(min,max,out var r)) return;
                        float next=(float)(r.Low+(r.High-r.Low)*fraction);
                        current[name]=next;
                        var targetSlider=sliders[name];
                        targetSlider.Minimum=Math.Min(targetSlider.Minimum,next);
                        targetSlider.Maximum=Math.Max(targetSlider.Maximum,next);
                        targetSlider.Value=next;
                    }
                    rehearsing=true;
                    Apply(target,low,high,x);
                    if (y is double other) Apply(targetY,lowY,highY,other);
                    parameters.Text=panelValues=JsonSerializer.Serialize(current);
                    UpdatePreview();
                    ScheduleParameterUpdate();
                    if (!hasCompileError && !localOnly) status.Text=L.T("正在试用控件，幻灯片上的参数保持不变。");
                }
                catch (Exception ex) { status.Text=ex.Message; }
                finally { rehearsing=false; }
            };
            bindingPanel.Children.Add(state);
            Action? updateButtons=null;
            void UpdateBindingState(){
                selectedParameter=target.SelectedItem as string;
                selectedParameterY=targetY.SelectedItem as string;
                string? name=target.SelectedItem as string;
                var binding=component.Bindings.FirstOrDefault(b=>b.Parameter==name);
                var error=RangeError();
                state.Foreground=error==null ? Muted : StudioColors.Error;
                state.Text=error ?? (name==null ? L.T("尚无可绑定参数。请声明参数并编译写入组件。") :
                    localOnly ? L.T("试用只修改本地草稿。从 PowerPoint 打开编辑器即可绑定。") :
                    binding!=null ? L.T("已绑定 ")+name+L.T("（控件值优先）") :
                    key==null || !component.Parameters.ContainsKey(name) || (Pair() && (selectedParameterY==null ||
                        !component.Parameters.ContainsKey(selectedParameterY))) ? L.T("先写入幻灯片，再绑定控件。") :
                    L.T("可新建控件，或绑定幻灯片上已有的控件。"));
                UpdatePreview();
                yField.Visibility=yRow.Visibility=(type.SelectedIndex==1||type.SelectedIndex==3)?Visibility.Visible:Visibility.Collapsed;
                xLabel.Text=(type.SelectedIndex==1||type.SelectedIndex==3)?L.T("X 轴参数"):L.T("目标参数");
                rangeLabel.Text=type.SelectedIndex==2?L.T("关 / 开"):Pair()?L.T("X 轴范围"):L.T("取值范围");
                updateButtons?.Invoke();
            }
            bool loadingBinding=false;
            void LoadBinding(){
                if(loadingBinding)return;loadingBinding=true;
                try{
                    var binding=component.Bindings.FirstOrDefault(b=>b.Parameter==target.SelectedItem as string);
                    if(binding!=null){
                        type.SelectedIndex=binding.Checkbox?2:binding.Circular?1:binding.Kind=="ShapePadX"||binding.Kind=="ShapePadY"?3:0;
                        appearance.SelectedIndex=Math.Clamp(binding.StylePreset,0,3);
                        if(binding.Kind=="ShapePadX"||binding.Kind=="ShapePadY"){
                            var x=component.Bindings.FirstOrDefault(b=>b.ShapeId==binding.ShapeId&&b.Kind=="ShapePadX");
                            var y=component.Bindings.FirstOrDefault(b=>b.ShapeId==binding.ShapeId&&b.Kind=="ShapePadY");
                            if(x!=null)
                            {
                                target.SelectedItem=x.Parameter;
                                // A two-axis control stores its appearance on the X binding.
                                appearance.SelectedIndex=Math.Clamp(x.StylePreset,0,3);
                            }
                            if(y!=null)targetY.SelectedItem=y.Parameter;
                        }
                    }
                    if (names.Length>1 && Equals(target.SelectedItem,targetY.SelectedItem))
                        targetY.SelectedItem=names.First(n=>n!=target.SelectedItem as string);
                    LoadRanges();UpdateBindingState();
                }finally{loadingBinding=false;}
            }
            type.SelectionChanged+=(_,_)=>{if (!loadingBinding) UpdateBindingState();};
            target.SelectionChanged+=(_,_)=>LoadBinding();
            targetY.SelectionChanged+=(_,_)=>{
                if (loadingBinding) return;
                LoadRanges(onlyY:true);
                UpdateBindingState();
            };
            LoadBinding();
            foreach (var input in new[] {low,high,lowY,highY})
                input.TextChanged+=(_,_)=>{ if (!loadingBinding) UpdateBindingState(); };
            appearance.SelectionChanged+=(_,_)=>{ if (!loadingBinding) UpdatePreview(); };
            async Task Bind(bool selected){
                string? px=target.SelectedItem as string,py=(type.SelectedIndex==1||type.SelectedIndex==3)?targetY.SelectedItem as string:null;
                if(px==null)throw new InvalidOperationException(L.T("请先声明并选择参数。"));
                if (RangeError() is string problem) throw new InvalidOperationException(problem);
                TryRange(low,high,out var rx);
                TryRange(lowY,highY,out var ry);
                var change=new {key,parameter=px,parameterY=py,minimum=rx.Item1,maximum=rx.Item2,minimumY=ry.Item1,maximumY=ry.Item2,
                    selected,checkbox=type.SelectedIndex==2,square=type.SelectedIndex==3,stylePreset=appearance.SelectedIndex,showValue=false};
                await RequireSavedParameters(py==null?new[]{px}:new[]{px,py});
                if (closed) return;
                var result=await request("shaderShapeSlider",change);
                component.Bindings=result.GetProperty("Component").Deserialize<ShaderComponent>()!.Bindings;
                UpdateBindingState();status.Text=L.T("控件已绑定。保存文稿后保留绑定。");
            }
            var bindSelected=WorkspaceButton(L.T("绑定所选"),()=>Bind(true));
            var bindNew=WorkspaceButton(L.T("新建并绑定"),()=>Bind(false));
            var bindRow=new System.Windows.Controls.Primitives.UniformGrid {Columns=2,Margin=new Thickness(0,2,-6,0)};
            bindRow.Children.Add(bindSelected); bindRow.Children.Add(bindNew);
            bindingPanel.Children.Add(bindRow);
            var unbind=WorkspaceButton(L.T("解除当前参数绑定"),async()=>{
                if(key==null||target.SelectedItem is not string name)throw new InvalidOperationException(L.T("请选择已保存组件的参数。"));
                var result=await request("shaderBindSlider",new{key,parameter=name,remove=true});
                component.Bindings=result.GetProperty("Component").Deserialize<ShaderComponent>()!.Bindings;UpdateBindingState();status.Text=L.T("绑定已解除，保留 PPT 控件。");
            });
            bindingPanel.Children.Add(unbind);
            refreshBindingAvailability=UpdateBindingState;
            updateButtons=()=>{
                bool saved=!localOnly && key!=null && targetReady;
                string? px=target.SelectedItem as string, py=targetY.SelectedItem as string;
                bool pad=type.SelectedIndex is 1 or 3;
                var rangeError=RangeError();
                bool canBind=saved && px!=null && component.Parameters.ContainsKey(px)
                    && (!pad || (py!=null && component.Parameters.ContainsKey(py)));
                bindSelected.IsEnabled=bindNew.IsEnabled=canBind && rangeError==null;
                string hint=localOnly ? L.T("请从 PowerPoint 打开编辑器来绑定控件。") :
                    rangeError != null ? rangeError :
                    !canBind ? L.T("选中的参数尚未写入文稿组件。请先编译并写入幻灯片，再绑定控件。") :
                    L.T("选择控件类型及参数后绑定。");
                bindSelected.ToolTip=bindSelected.IsEnabled?L.T("绑定选中控件"):hint;
                bindNew.ToolTip=bindNew.IsEnabled?L.T("新建并绑定控件"):hint;
                ToolTipService.SetShowOnDisabled(bindSelected,true);
                ToolTipService.SetShowOnDisabled(bindNew,true);
                unbind.IsEnabled=saved && component.Bindings.Any(b=>b.Parameter==px);
                unbind.Visibility=unbind.IsEnabled?Visibility.Visible:Visibility.Collapsed;
                foreach(var (name,link) in links)
                {
                    bool bound=component.Bindings.Any(b=>b.Parameter==name);
                    link.Content=Glyph("\uE71B",14,bound?Accent:Muted);
                    link.Background=bound?Brushes.SeaShell:Brushes.Transparent;
                    link.ToolTip=bound ? L.F("查看 {0} 已绑定的控件",name) : L.F("设置 {0} 的放映控件",name);
                    System.Windows.Automation.AutomationProperties.SetName(link,(string)link.ToolTip);
                }
            };
            refreshBindingAvailability();
            if (localOnly) bindRow.Visibility=Visibility.Collapsed;
        }finally{updatingPanel=false;}
    }
}
