using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Indentation.CSharp;
using ICSharpCode.AvalonEdit.Rendering;
using PptEase.Localization;

namespace PptEase.Shader;

internal sealed class ShaderCodeEditor : TextEditor
{
    private readonly FoldingManager folds;
    private readonly DispatcherTimer foldTimer = new() { Interval = TimeSpan.FromMilliseconds(260) };
    private readonly Markers markers = new();
    private CompletionWindow? completion;
    private string backend = "";
    private string[] parameterNames = [], textureNames = [];
    internal string Backend => backend;
    internal IReadOnlyList<ShaderIssue> Issues => markers.Issues;

    public ShaderCodeEditor()
    {
        FontFamily = new FontFamily("Consolas, Microsoft YaHei UI");
        FontSize = 14;
        Background = Brushes.White;
        Foreground = StudioColors.Ink;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(9, 8, 6, 6);
        ShowLineNumbers = true;
        VerticalScrollBarVisibility = HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        LineNumbersForeground = StudioColors.LineNumber;
        Options.EnableEmailHyperlinks = Options.EnableHyperlinks = false;
        Options.IndentationSize = 4;
        Options.ConvertTabsToSpaces = true;
        Options.HighlightCurrentLine = true;
        Options.EnableImeSupport = true;
        TextArea.IndentationStrategy = new CSharpIndentationStrategy(Options);
        TextArea.SelectionBrush = StudioColors.Selection;
        TextArea.SelectionForeground = StudioColors.Ink;
        TextArea.SelectionBorder = null;
        TextArea.SelectionCornerRadius = 0;
        TextArea.TextView.CurrentLineBackground = StudioColors.CurrentLine;
        TextArea.TextView.CurrentLineBorder = null;
        TextArea.TextView.LineTransformers.Add(markers);
        folds = FoldingManager.Install(TextArea);
        foldTimer.Tick += (_, _) => { foldTimer.Stop(); RefreshFolds(); };
        TextChanged += (_, _) =>
        {
            if (markers.Issues.Count != 0) SetIssues([]);
            foldTimer.Stop();
            foldTimer.Start();
        };
        Unloaded += (_, _) => { foldTimer.Stop(); CloseCompletion(); };
        TextArea.TextEntered += (_, e) =>
        {
            if (completion != null || e.Text.Length != 1 || !ShaderLanguage.IdentifierCharacter(e.Text[0])) return;
            OfferCompletion(false);
        };
        TextArea.TextEntering += (_, e) =>
        {
            if (completion != null && e.Text.Length > 0 && !ShaderLanguage.IdentifierCharacter(e.Text[0]))
                CloseCompletion();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            switch (e.Key)
            {
                case Key.Space:
                case Key.J: OfferCompletion(true); break;
                case Key.OemQuestion:
                case Key.Divide: ToggleComment(); break;
                default: return;
            }
            e.Handled = true;
        };
        PreviewMouseWheel += (_,e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            Zoom(Math.Sign(e.Delta)); e.Handled = true;
        };
        SetBackend("HLSL");
    }

    internal void Zoom(int step) => FontSize = step == 0 ? 14 : Math.Clamp(FontSize + step, 10, 30);

    internal void SetBackend(string value)
    {
        if (backend == value) return;
        CloseCompletion();
        backend = value;
        SyntaxHighlighting = ShaderLanguage.For(value).Highlighting;
    }

    internal void SetBindings(IEnumerable<string> parameters, IEnumerable<string> textures)
    {
        parameterNames = parameters.ToArray();
        textureNames = textures.ToArray();
    }

    internal void SetIssues(List<ShaderIssue> issues)
    {
        markers.Issues = issues;
        markers.ErrorLines = issues.Select(i => i.Line).ToHashSet();
        TextArea.TextView.Redraw();
    }

    internal void MarkMatches(string term, StringComparison comparison)
    {
        markers.Term = term;
        markers.Comparison = comparison;
        TextArea.TextView.Redraw();
    }

    internal void Reveal(int offset, int length)
    {
        foreach (var fold in folds.GetFoldingsContaining(offset).ToArray()) fold.IsFolded = false;
        Select(offset, length);
        var point = Document.GetLocation(offset);
        ScrollTo(point.Line, point.Column);
        TextArea.Caret.BringCaretToView();
    }

    internal void GoTo(int line, int column = 1)
    {
        var row = Document.GetLineByNumber(Math.Clamp(line, 1, LineCount));
        TextArea.Focus();
        Reveal(row.Offset + Math.Clamp(column - 1, 0, row.Length), 0);
    }

    internal void RefreshFolds() => folds.UpdateFoldings(ShaderLanguage.Foldings(Text), -1);

    internal void ToggleComment()
    {
        var first = Document.GetLineByOffset(SelectionStart);
        var last = Document.GetLineByOffset(SelectionStart + Math.Max(0,SelectionLength-1));
        bool selected = SelectionLength != 0;
        var lines = new List<(int Offset, string Content)>();
        for (var row = first; row != null && row.LineNumber <= last.LineNumber; row = row.NextLine)
        {
            string text = Document.GetText(row);
            string trimmed = text.TrimStart(' ', '\t');
            if (trimmed.Length > 0 || !selected) lines.Add((row.EndOffset - trimmed.Length,trimmed));
        }
        bool remove = lines.All(l => l.Content.StartsWith("//", StringComparison.Ordinal));
        using (Document.RunUpdate())
        {
            for (int i=lines.Count-1; i>=0; i--)
            {
                var (offset,content) = lines[i];
                if (remove) Document.Remove(offset,content.StartsWith("// ",StringComparison.Ordinal) ? 3 : 2);
                else Document.Insert(offset,"// ");
            }
            if (selected) Select(first.Offset,last.EndOffset-first.Offset);
        }
    }

    private void CloseCompletion()
    {
        completion?.Close();
        completion = null;
    }

    internal IReadOnlyList<(string Name, string Kind)> Candidates(int offset, string prefix) =>
        ShaderLanguage.For(backend).Completions(Text,offset,prefix,parameterNames,textureNames).ToArray();

    private void OfferCompletion(bool manual)
    {
        if (completion != null || !IsLoaded || !IsKeyboardFocusWithin || SelectionLength != 0) return;
        int end = CaretOffset, start = end;
        while (start > 0 && ShaderLanguage.IdentifierCharacter(Document.GetCharAt(start-1))) start--;
        if ((!manual && end-start != 2) || (end != start && char.IsAsciiDigit(Document.GetCharAt(start)))) return;
        if (start > 0 && Document.GetCharAt(start-1) == '.' && !manual) return;
        string prefix = Document.GetText(start, end-start);
        var matches = Candidates(end,prefix);
        if (matches.Count == 0 || !manual && matches.Count == 1 && matches[0].Name == prefix) return;
        var window = new CompletionWindow(TextArea)
        {
            StartOffset = start, EndOffset = end, Width = 268, MaxHeight = 210,
            CloseWhenCaretAtBeginning = start < end
        };
        completion = window;
        foreach (var match in matches) window.CompletionList.CompletionData.Add(new Suggestion(match.Name, match.Kind));
        window.Closed += (_,_) => { if (completion == window) completion = null; };
        window.Show();
        window.CompletionList.SelectItem(prefix);
    }

    internal sealed class Suggestion(string text, string kind) : ICompletionData
    {
        public ImageSource? Image => null;
        public string Text => text;
        public object Content => new TextBlock
        {
            Inlines = { new System.Windows.Documents.Run(text) { FontFamily = new FontFamily("Consolas") },
                new System.Windows.Documents.Run("   " + kind) { FontSize = 11 } }
        };
        public object? Description => null;
        public double Priority => 0;
        public void Complete(TextArea textArea,ISegment segment,EventArgs e)
        {
            int end = segment.EndOffset;
            while (end < textArea.Document.TextLength && ShaderLanguage.IdentifierCharacter(textArea.Document.GetCharAt(end))) end++;
            textArea.Document.Replace(segment.Offset,end-segment.Offset,text);
        }
    }

    private sealed class Markers : DocumentColorizingTransformer
    {
        internal List<ShaderIssue> Issues = [];
        internal HashSet<int> ErrorLines = [];
        internal string Term = "";
        internal StringComparison Comparison;
        protected override void ColorizeLine(DocumentLine line)
        {
            if (line.Length == 0) return;
            if (ErrorLines.Contains(line.LineNumber))
                ChangeLinePart(line.Offset,line.EndOffset,element =>
                    element.TextRunProperties.SetBackgroundBrush(StudioColors.ErrorLine));
            if (Term.Length == 0) return;
            var text = CurrentContext.Document.GetText(line);
            for (int start = 0; start < text.Length;)
            {
                int index = text.IndexOf(Term,start,Comparison);
                if (index < 0) break;
                ChangeLinePart(line.Offset + index,line.Offset + index + Term.Length,element =>
                    element.TextRunProperties.SetBackgroundBrush(StudioColors.Match));
                start = index + Term.Length;
            }
        }
    }
}
