using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private readonly WrapPanel sliderForm = new() { Visibility=Visibility.Collapsed, Margin=new Thickness(10,5,8,5) };
    private readonly TextBox sliderName = new() { Width=108, MaxLength=64 };
    private readonly TextBox sliderLow = new() { Width=62 }, sliderHigh = new() { Width=62 };
    private readonly Button sliderCommand = new() { Content=L.T("数值转滑块"), ToolTip=L.T("选中代码里的数值，再创建参数滑块。")+" (Ctrl+Shift+P)",
        Padding=new Thickness(8,2,8,2), Margin=new Thickness(4,0,4,0), BorderThickness=new Thickness(0) };
    private int literalStart, literalLength;
    private float literalValue;
    private string? sliderNotice;
    private void SetSliderNotice(string message)
    {
        sliderNotice=message;
        status.Text=message;
    }
    private void ClearSliderNotice()
    {
        if (sliderNotice!=null && status.Text==sliderNotice) status.Text="";
        sliderNotice=null;
    }

    private void SetupSliderCommand(DockPanel owner)
    {
        DockPanel.SetDock(sliderForm,Dock.Top);
        owner.Children.Add(sliderForm);
        void Field(string label,TextBox box)
        {
            sliderForm.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)});
            AutomationProperties.SetName(box,label);
            box.Margin=new Thickness(0,2,9,2);
            sliderForm.Children.Add(box);
        }
        Field(L.T("参数名"),sliderName);
        Field(L.T("最小值"),sliderLow);
        Field(L.T("最大值"),sliderHigh);
        var add=new Button {Content=L.T("创建"), Margin=new Thickness(0,2,5,2)};
        add.Click+=(_,_)=>ApplySlider();
        sliderForm.Children.Add(add);
        sliderForm.Children.Add(Tool("\uE711",L.T("取消"),()=>{CancelSlider();code.TextArea.Focus();},"Esc"));
        sliderForm.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;ApplySlider();}};
        sliderCommand.Click+=(_,_)=>BeginSlider();
        var menu=new ContextMenu();
        var create=new MenuItem {Header=L.T("将数值转为滑块"),InputGestureText="Ctrl+Shift+P"};
        create.Click+=(_,_)=>BeginSlider();
        menu.Items.Add(create);
        menu.Items.Add(new Separator());
        foreach (var (text,command) in new[] {("剪切",ApplicationCommands.Cut),("复制",ApplicationCommands.Copy),
                    ("粘贴",ApplicationCommands.Paste),("全选",ApplicationCommands.SelectAll)})
            menu.Items.Add(new MenuItem { Header=L.T(text), Command=command, CommandTarget=code.TextArea });
        menu.Items.Add(new Separator());
        var comment=new MenuItem {Header=L.T("切换行注释"),InputGestureText="Ctrl+/"};
        comment.Click+=(_,_)=>code.ToggleComment();
        menu.Items.Add(comment);
        menu.Opened+=(_,_)=>create.IsEnabled=TryLiteral(out _);
        code.TextArea.ContextMenu=menu;
    }

    private bool TryLiteral(out float value)
    {
        value=0;
        int start=code.SelectionStart,end=start+code.SelectionLength;
        if (code.SelectionLength is 0 or >48) return false;
        string text=code.Text, token=code.SelectedText;
        static bool TouchesNumber(char c) => c=='.' || ShaderLanguage.IdentifierCharacter(c);
        if (start>0 && TouchesNumber(text[start-1]) || end<text.Length && TouchesNumber(text[end])) return false;
        int lineStart=start==0 ? 0 : text.LastIndexOf('\n',start-1)+1;
        if (text.AsSpan(lineStart,start-lineStart).TrimStart().StartsWith("#") ||
            ShaderLanguage.InsideCommentOrString(text,start)) return false;
        if (token[0] is '+' or '-' && start>0)
        {
            var before=text.AsSpan(0,start).TrimEnd();
            if (!before.IsEmpty && (TouchesNumber(before[^1]) || before[^1] is ')' or ']')) return false;
        }
        return Regex.IsMatch(token,@"^[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fF]?\z") &&
            float.TryParse(token.TrimEnd('f','F'),NumberStyles.Float,CultureInfo.InvariantCulture,out value) && float.IsFinite(value);
    }

    private void BeginSlider()
    {
        ShowCode();
        if (!TryLiteral(out literalValue))
        {
            SetSliderNotice(L.T("选中代码里的数值，再创建参数滑块。"));
            return;
        }
        CloseSearch();
        literalStart=code.SelectionStart;
        literalLength=code.SelectionLength;
        var names=Regex.Matches(code.Text,@"\b\w+\b").Select(m=>m.Value).Concat(activeParameters)
            .Concat(component.Textures.Select(t=>t.Name)).ToHashSet();
        int id=1;
        while (names.Contains("value"+id)) id++;
        sliderName.Text="value"+id;
        float scale=(float)Math.Min(float.MaxValue,Math.Max(1.0,2.0*Math.Abs(literalValue)));
        sliderLow.Text=(literalValue<0?-scale:0).ToString("R",CultureInfo.InvariantCulture);
        sliderHigh.Text=scale.ToString("R",CultureInfo.InvariantCulture);
        sliderForm.Visibility=Visibility.Visible;
        SetSliderNotice(L.F("默认值为 {0}。按 Enter 创建滑块，按 Esc 取消。",literalValue.ToString("R",CultureInfo.InvariantCulture)));
        sliderName.Focus(); sliderName.SelectAll();
    }
    private void CancelSlider()
    {
        sliderForm.Visibility=Visibility.Collapsed;
        ClearSliderNotice();
    }
    private void ApplySlider()
    {
        if (sliderForm.Visibility!=Visibility.Visible) return;
        try
        {
            string name=sliderName.Text.Trim();
            if (!Regex.IsMatch(name,@"^[A-Za-z_][A-Za-z0-9_]{0,63}\z") || ShaderLanguage.For(code.Backend).Reserved(name) ||
                Regex.IsMatch(code.Text,@"\b"+Regex.Escape(name)+@"\b") || ReadParameters().ContainsKey(name) ||
                component.Textures.Any(t=>t.Name==name))
            {
                SetSliderNotice(L.T("请用不重复的英文参数名，可包含数字和下划线，不能以数字开头。"));
                sliderName.Focus();return;
            }
            if (!float.TryParse(sliderLow.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out float min) ||
                !float.TryParse(sliderHigh.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out float max) ||
                !float.IsFinite(min)||!float.IsFinite(max)||min>=max||literalValue<min||literalValue>max)
            {
                SetSliderNotice(L.T("请填写有效范围，并包含选中的数值。"));return;
            }
            if (ReadParameters().Count>=64) {status.Text=L.T("Shader 参数或纹理数量超出限制。");return;}
            string sourceText=code.Text;
            string nl=sourceText.Contains("\r\n") ? "\r\n" : "\n";
            int insert=0;
            string declaration=FormattableString.Invariant($"// @param {name} {min:R} {max:R} {literalValue:R}")+nl;
            if (code.Backend=="GLSL")
            {
                // Leave #version, extensions and default precision directives at the top of GLSL ES files.
                string preamble=Regex.Replace(sourceText[..literalStart],@"/\*[\s\S]*?\*/|//[^\r\n]*",
                    m=>Regex.Replace(m.Value,@"[^\r\n]"," "));
                foreach (Match line in Regex.Matches(preamble,@"[^\n]*\n"))
                {
                    string trimmed=line.Value.Trim();
                    if (trimmed!="" && !trimmed.StartsWith("#version") && !trimmed.StartsWith("#extension") &&
                        !Regex.IsMatch(trimmed,@"^precision\s+\w+\s+\w+\s*;$")) break;
                    insert=line.Index+line.Length;
                }
                declaration+="uniform highp float "+name+";"+nl;
            }
            if (sourceText.Length+declaration.Length+name.Length-literalLength>262144)
            {status.Text=L.T("Shader 源码为空或超过限制。");return;}
            using (code.Document.RunUpdate())
            {
                code.Document.Replace(literalStart,literalLength,name);
                code.Document.Insert(insert,declaration);
            }
            CancelSlider();
            RefreshParameterPanel(true);
            if (propertyPane.Visibility!=Visibility.Visible) ToggleProperties();
            propertiesTabs.SelectedIndex=0;
            code.Reveal(literalStart+declaration.Length,name.Length);
            if (compact) propertiesTabs.Focus();
            else code.TextArea.Focus();
            // Run after tab selection and layout so a long parameter list reveals the new slider.
            Dispatcher.InvokeAsync(()=>{
                if (closed || !parameterRows.IsVisible) return;
                parameterRows.Children.OfType<StackPanel>().FirstOrDefault(row=>Equals(row.Tag,name))?.BringIntoView();
            },System.Windows.Threading.DispatcherPriority.Loaded);
            SetSliderNotice(L.F("已创建参数 {0}。按 Ctrl+Z 撤销。",name));
        }
        catch (Exception ex) { status.Text=ex.Message; }
    }
}
