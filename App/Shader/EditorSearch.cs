using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PptEase.Localization;

namespace PptEase.Shader;

public sealed partial class ShaderComponentWindow
{
    private enum SearchMode { Find, Replace, GoTo }
    private SearchMode searchMode;
    private readonly StackPanel searchBar = new() { Visibility=Visibility.Collapsed, Margin=new Thickness(10,4,8,4) };
    private readonly DockPanel replaceRow = new() { Margin=new Thickness(0,4,0,0) };
    private readonly TextBox query = new(), replacement = new();
    private readonly TextBlock queryLabel = new() { MinWidth=62, VerticalAlignment=VerticalAlignment.Center };
    private readonly TextBlock countLabel = new() { Margin=new Thickness(8,0,6,0), VerticalAlignment=VerticalAlignment.Center, Foreground=Muted };
    private readonly CheckBox caseSensitive = new() { Content="Aa", ToolTip=L.T("区分大小写"), Margin=new Thickness(6,0,3,0),VerticalAlignment=VerticalAlignment.Center };
    private readonly StackPanel findControls = new() { Orientation=Orientation.Horizontal };
    private string lastQuery = "";
    private StringComparison Comparison => caseSensitive.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private void SetupSearch(DockPanel source)
    {
        DockPanel.SetDock(searchBar,Dock.Top);
        source.Children.Add(searchBar);
        var top = new DockPanel();
        static void Right(DockPanel box, UIElement item) { DockPanel.SetDock(item,Dock.Right);box.Children.Add(item); }
        Right(top,Tool("\uE711",L.T("关闭"),CloseSearch,"Esc"));
        Right(top,Tool("\uE74B",L.T("下一处或转到行"),()=>FindNext(false),"Enter"));
        Right(top,findControls);
        findControls.Children.Add(caseSensitive);
        findControls.Children.Add(Tool("\uE74A",L.T("上一处"),()=>FindNext(true),"Shift+Enter"));
        Right(top,countLabel);
        top.Children.Add(queryLabel);
        top.Children.Add(query);
        searchBar.Children.Add(top);
        searchBar.Children.Add(replaceRow);
        var replaceAll = new Button {Content=L.T("全部替换"), Margin=new Thickness(6,0,0,0)};
        var replace = new Button {Content=L.T("替换"), Margin=new Thickness(6,0,0,0)};
        replace.Click += (_,_) => ReplaceOne();
        replaceAll.Click += (_,_) => ReplaceAll();
        Right(replaceRow,replaceAll);
        Right(replaceRow,replace);
        replaceRow.Children.Add(new TextBlock { Text=L.T("替换为"), MinWidth=62, VerticalAlignment=VerticalAlignment.Center });
        replaceRow.Children.Add(replacement);
        AutomationProperties.SetName(replacement,L.T("替换为"));
        query.TextChanged += (_,_) => UpdateMatches();
        caseSensitive.Click += (_,_) => UpdateMatches();
        code.TextChanged += (_,_) => { if (searchBar.IsVisible) UpdateMatches(); };
        searchBar.PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Enter) return;
            if (replacement.IsKeyboardFocused) ReplaceOne();
            else FindNext(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled=true;
        };
    }
    private void OpenSearch(SearchMode mode)
    {
        CancelSlider();
        ShowCode();
        if (searchMode != SearchMode.GoTo) lastQuery=query.Text;
        searchMode=mode;
        bool go = mode==SearchMode.GoTo;
        searchBar.Visibility=Visibility.Visible;
        replaceRow.Visibility=mode==SearchMode.Replace ? Visibility.Visible : Visibility.Collapsed;
        findControls.Visibility=go ? Visibility.Collapsed : Visibility.Visible;
        queryLabel.Text=go?L.T("转到行"):L.T("查找");
        AutomationProperties.SetName(query,queryLabel.Text);
        query.Text = go ? code.TextArea.Caret.Line.ToString() :
            code.SelectionLength is >0 and <=256 && !code.SelectedText.Contains('\n') ? code.SelectedText : lastQuery;
        UpdateMatches();
        query.Focus();query.SelectAll();
    }
    private void CloseSearch()
    {
        searchBar.Visibility=Visibility.Collapsed;
        code.MarkMatches("", Comparison);
        code.TextArea.Focus();
    }

    private void UpdateMatches()
    {
        if (searchMode==SearchMode.GoTo)
        {
            code.MarkMatches("",Comparison);
            countLabel.Text=$"1 – {code.LineCount}";
            return;
        }
        code.MarkMatches(query.Text, Comparison);
        countLabel.Text=query.Text.Length==0 ? "" : L.F("{0} 处", CountMatches());
    }

    private int CountMatches()
    {
        string source=code.Text, term=query.Text;
        int count=0;
        if (term.Length==0) return 0;
        for (int offset=0; offset<source.Length;)
        {
            int start=source.IndexOf(term,offset,Comparison);
            if (start<0) break;
            count++;
            offset=start+term.Length;
        }
        return count;
    }

    private void FindNext(bool previous)
    {
        if (searchBar.Visibility!=Visibility.Visible) OpenSearch(SearchMode.Find);
        string text=code.Text,term=query.Text;
        if (searchMode==SearchMode.GoTo)
        {
            if (int.TryParse(term,out int line) && line>0 && line<=code.LineCount)
            {
                code.GoTo(line);
                CloseSearch();
            }
            else {query.SelectAll();query.Focus();}
            return;
        }
        if (term.Length==0) return;
        int offset = code.SelectionStart;
        int found;
        if (previous)
        {
            found=offset>0 ? text.LastIndexOf(term,offset-1,offset,Comparison) : -1;
            if (found<0) found=text.LastIndexOf(term,Comparison);
        }
        else
        {
            found=text.IndexOf(term,offset+code.SelectionLength,Comparison);
            if (found<0) found=text.IndexOf(term,Comparison);
        }
        if (found>=0) code.Reveal(found,term.Length);
    }

    private void ReplaceOne()
    {
        if (query.Text.Length==0) return;
        if (code.SelectedText.Equals(query.Text,Comparison))
        {
            int offset=code.SelectionStart;
            code.Document.Replace(offset,code.SelectionLength,replacement.Text);
            code.Select(offset+replacement.Text.Length,0);
        }
        FindNext(false);
    }
    private void ReplaceAll()
    {
        if (query.Text.Length==0) return;
        string source=code.Text;
        int count=CountMatches();
        if (count==0) return;
        if (source.Length + (long)count*(replacement.Text.Length-query.Text.Length)>262144)
        {
            status.Text=L.T("Shader 源码为空或超过限制。");
            return;
        }
        // Keep replacement and original line endings in a single undo unit.
        code.Document.Replace(0,source.Length,source.Replace(query.Text,replacement.Text,Comparison));
        status.Text=L.F("已替换 {0} 处。按 Ctrl+Z 撤销。",count);
    }
}
