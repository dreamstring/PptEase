using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using PptEase.Localization;

namespace PptEase.Shader;

// The code field and the completion list use the same backend-specific vocabulary.
internal sealed class ShaderLanguage
{
    private const string Keywords = "if else for while do break continue switch case default return discard const in out inout true false struct void";
    private const string Types = "bool int uint float";
    private const string Functions = "abs acos asin atan ceil clamp cos cosh cross degrees determinant distance dot exp exp2 floor isinf isnan length log log2 max min normalize pow radians reflect refract round sign sin sinh smoothstep sqrt step tan tanh transpose trunc";
    private const string Builtins = "time resolution roughness";
    private static readonly Regex Symbols = new(@"[A-Za-z_][A-Za-z_0-9]*", RegexOptions.Compiled);
    private static readonly Regex Blocks = new("""//[^\r\n]*|/\*[\s\S]*?(?:\*/|\z)|"(?:\\.|[^"\\\r\n])*"?|[{}]""", RegexOptions.Compiled);
    private static readonly Dictionary<string, ShaderLanguage> Languages = new();
    internal static ShaderLanguage For(string backend) =>
        Languages.TryGetValue(backend, out var language) ? language : Languages[backend] = new ShaderLanguage(backend);
    internal IHighlightingDefinition Highlighting { get; }
    private readonly Dictionary<string,string> vocabulary = new(StringComparer.Ordinal);

    private ShaderLanguage(string backend)
    {
        bool gl = backend == "GLSL";
        var keywords = Keywords + (gl ? " uniform precision highp mediump lowp layout flat smooth centroid invariant" :
            " cbuffer register packoffset static inline uniform row_major column_major groupshared unroll loop branch flatten");
        var types = Types + (gl ? " vec2 vec3 vec4 ivec2 ivec3 ivec4 uvec2 uvec3 uvec4 bvec2 bvec3 bvec4 mat2 mat3 mat4 sampler2D samplerCube" :
            " float2 float3 float4 float2x2 float3x3 float4x4 half half2 half3 half4 int2 int3 int4 uint2 uint3 uint4 bool2 bool3 bool4 double Texture2D TextureCube SamplerState");
        var functions = Functions + (gl ? " mix mod fract inversesqrt dFdx dFdy fwidth texture textureLod textureSize texelFetch matrixCompMult faceforward" :
            " lerp saturate frac fmod rsqrt ddx ddy fwidth mul atan2 sincos clip mad asint asfloat asuint rcp Sample SampleLevel Load GetDimensions");
        var builtins = Builtins + (gl ? " gl_FragCoord gl_FrontFacing gl_FragDepth previewTexture" : " SV_POSITION SV_TARGET SV_Target SV_Position peSampler");
        string Words(string names,string category)
        {
            var words = names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (string word in words) vocabulary[word] = category;
            return string.Join("", words.Select(word => $"<Word>{word}</Word>"));
        }

        string xshd = $"""
            <SyntaxDefinition name="{backend}" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="Comment" foreground="#397744" />
              <Color name="Directive" foreground="#87542B" />
              <Color name="Param" foreground="#985016" fontWeight="bold" />
              <Color name="String" foreground="#A31515" />
              <Color name="Keyword" foreground="#7634A3" />
              <Color name="Type" foreground="#035DA7" />
              <Color name="Function" foreground="#755113" />
              <Color name="Builtin" foreground="#096862" />
              <Color name="Number" foreground="#176556" />
              <RuleSet>
                <Span color="Comment" begin="/\*" end="\*/" multiline="true" />
                <Span color="Param" begin="//\s*@param\b" />
                <Span color="Comment" begin="//" />
                <Span color="String" begin="&quot;" end="&quot;" />
                <Rule color="Directive">\#\s*\w+</Rule>
                <Keywords color="Keyword">{Words(keywords,"关键字")}</Keywords>
                <Keywords color="Type">{Words(types,"类型")}</Keywords>
                <Keywords color="Builtin">{Words(builtins,"内置变量")}</Keywords>
                <Keywords color="Function">{Words(functions,"内置函数")}</Keywords>
                <Rule color="Number">(?&lt;!\w)(?:0[xX][\da-fA-F]+|(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)[fFuUhH]?\b</Rule>
                <Rule color="Function">\b[A-Za-z_]\w*(?=\s*\()</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var reader = XmlReader.Create(new StringReader(xshd));
        Highlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }

    internal bool Reserved(string word) => vocabulary.ContainsKey(word) ||
        word is "main" or "peSampler" or "PptEaseCustomParameters" || word.StartsWith("gl_",StringComparison.Ordinal);
    internal static bool InsideCommentOrString(string source,int offset)
    {
        foreach (Match m in Blocks.Matches(source))
        {
            if (m.Index >= offset) break;
            if (m.Length > 1 && (offset < m.Index + m.Length ||
                offset == m.Index + m.Length && (m.Value.StartsWith("//") ||
                m.Value.StartsWith("/*") && !m.Value.EndsWith("*/")))) return true;
        }
        return false;
    }
    // Match actual line comments only, never a quoted string, /* ... */ or // // @param.
    internal static IEnumerable<(int Offset,string Declaration)> ParameterComments(string source)
    {
        foreach (Match m in Blocks.Matches(source))
        {
            if (!m.Value.StartsWith("//",StringComparison.Ordinal)) continue;
            string text=m.Value[2..].TrimStart();
            if (text.StartsWith("@param",StringComparison.Ordinal) && text.Length>6 && char.IsWhiteSpace(text[6]))
                yield return (m.Index,text);
        }
    }

    // An autosaved comment may end at "@param " before a name has been entered.
    internal static string? ParameterName(string declaration) =>
        declaration.Split((char[]?)null,3,StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);

    internal static string StripComments(string source) => Blocks.Replace(source,
        m => m.Length==1 ? m.Value : new string(' ',m.Length));

    internal static bool IdentifierCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    internal IEnumerable<(string Name,string Kind)> Completions(string source, int offset, string prefix,
        IEnumerable<string> parameters, IEnumerable<string> textures)
    {
        // Ignore identifiers in comments and strings. An explicit invocation also works at column one.
        var candidates = new Dictionary<string,string>(vocabulary, StringComparer.Ordinal);
        int start = offset - prefix.Length;
        if (InsideCommentOrString(source,offset)) yield break;
        string plain = StripComments(source);
        foreach (Match m in Symbols.Matches(plain))
            if (m.Index != start && m.Length <= 100) candidates.TryAdd(m.Value, "源码标识符");
        foreach (string p in parameters) candidates[p] = "参数";
        foreach (string t in textures) candidates[t] = "贴图资源";
        foreach (var item in candidates.Where(kv => kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(kv => kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                     .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Take(200))
            yield return (item.Key, L.T(item.Value));
    }

    internal static IEnumerable<NewFolding> Foldings(string source)
    {
        var opens = new Stack<int>();
        var regions = new List<NewFolding>();
        foreach (Match match in Blocks.Matches(source))
        {
            if (match.Value == "{") opens.Push(match.Index);
            else if (match.Value == "}" && opens.TryPop(out int open) &&
                     source.AsSpan(open, match.Index-open).Contains('\n'))
                regions.Add(new NewFolding(open, match.Index+1) { Name = "{ … }" });
        }
        return regions.OrderBy(r => r.StartOffset);
    }
}

internal readonly record struct ShaderIssue(int Line, int Column, string Message)
{
    private static readonly Regex Location = new(
        @"\((?<line>\d+),(?<col>\d+)(?:-\d+)?\)\s*:\s*(?:fatal\s+)?error\b|ERROR:\s*\d+:(?<line>\d+)(?::(?<col>\d+))?:",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    internal static string Display(string message) => Regex.Replace(message,
        @"(?im)^[^\r\n]*?PptEase-preview(?=\(\d+,)", "");
    internal static List<ShaderIssue> Parse(string message, int lineCount)
    {
        var items = new List<ShaderIssue>();
        foreach (string row in message.Split('\n'))
        {
            var location = Location.Match(row);
            if (!int.TryParse(location.Groups["line"].Value, out int line) || line < 1 || line > lineCount) continue;
            int.TryParse(location.Groups["col"].Value, out int column);
            items.Add(new ShaderIssue(line, Math.Max(1,column), row.Trim('\r','\0',' ')));
        }
        return items;
    }
}
