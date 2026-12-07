using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace GhostCodeOverlay.Services;

public enum GhostTheme
{
    CyberCyan = 0,
    CopilotGhost = 1,
    MatrixNeon = 2,
    WarmAmber = 3
}

public sealed record GhostPalette(
    string DisplayName,
    Brush LineNum,
    Brush ActiveLineNum,
    Brush Default,
    Brush Keyword,
    Brush String,
    Brush Comment,
    Brush Number,
    Brush Function,
    Brush Type,
    Brush Operator,
    Brush Caret,
    Brush WaitCue,
    Color PillBaseColor);

/// <summary>
/// Fast zero-dependency multi-language syntax highlighter with 4 selectable themes
/// (Cyber Cyan, Copilot Ghost, Matrix Neon, Warm Amber) and real-time overlap-free suffix erasing.
/// </summary>
public static class SyntaxHighlighter
{
    private static readonly Dictionary<GhostTheme, GhostPalette> Palettes = new()
    {
        [GhostTheme.CyberCyan] = new(
            "Cyber Cyan",
            Freeze("#94A3B8"), Freeze("#38BDF8"), Freeze("#FFFFFF"),
            Freeze("#F0ABFC"), Freeze("#4ADE80"), Freeze("#CBD5E1"),
            Freeze("#FB923C"), Freeze("#38BDF8"), Freeze("#FDE047"),
            Freeze("#5EEAD4"), Freeze("#38BDF8"), Freeze("#38BDF8"),
            Color.FromRgb(7, 13, 25)),

        [GhostTheme.CopilotGhost] = new(
            "Copilot Ghost",
            Freeze("#64748B"), Freeze("#94A3B8"), Freeze("#CBD5E1"),
            Freeze("#94A3B8"), Freeze("#94A3B8"), Freeze("#64748B"),
            Freeze("#94A3B8"), Freeze("#E2E8F0"), Freeze("#CBD5E1"),
            Freeze("#94A3B8"), Freeze("#94A3B8"), Freeze("#7DD3FC"),
            Color.FromRgb(10, 14, 24)),

        [GhostTheme.MatrixNeon] = new(
            "Matrix Neon",
            Freeze("#15803D"), Freeze("#4ADE80"), Freeze("#86EFAC"),
            Freeze("#4ADE80"), Freeze("#BBF7D0"), Freeze("#22C55E"),
            Freeze("#34D399"), Freeze("#ECFDF5"), Freeze("#A7F3D0"),
            Freeze("#2DD4BF"), Freeze("#4ADE80"), Freeze("#4ADE80"),
            Color.FromRgb(4, 18, 10)),

        [GhostTheme.WarmAmber] = new(
            "Warm Amber",
            Freeze("#92400E"), Freeze("#FBBF24"), Freeze("#FEF3C7"),
            Freeze("#F59E0B"), Freeze("#FDE68A"), Freeze("#D97706"),
            Freeze("#FB923C"), Freeze("#FDE047"), Freeze("#FDBA74"),
            Freeze("#FBBF24"), Freeze("#F59E0B"), Freeze("#FBBF24"),
            Color.FromRgb(22, 13, 6))
    };

    public static GhostPalette GetPalette(GhostTheme theme) =>
        Palettes.TryGetValue(theme, out var p) ? p : Palettes[GhostTheme.CyberCyan];

    public static IReadOnlyList<(GhostTheme Id, string Name)> AllThemes { get; } = new[]
    {
        (GhostTheme.CyberCyan, "Cyber Cyan"),
        (GhostTheme.CopilotGhost, "Copilot Ghost"),
        (GhostTheme.MatrixNeon, "Matrix Neon"),
        (GhostTheme.WarmAmber, "Warm Amber")
    };

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "def", "class", "import", "from", "as", "return", "yield", "async", "await",
        "if", "elif", "else", "for", "while", "break", "continue", "pass", "try",
        "except", "finally", "raise", "with", "lambda", "in", "is", "not", "and", "or",
        "None", "True", "False", "self",
        "function", "const", "let", "var", "export", "default", "interface", "type",
        "implements", "extends", "new", "this", "super", "typeof", "readonly",
        "null", "undefined", "true", "false", "of", "switch", "case", "throw", "catch",
        "using", "namespace", "public", "private", "protected", "internal", "static",
        "sealed", "override", "virtual", "abstract", "struct", "enum", "record",
        "void", "int", "uint", "long", "ulong", "float", "double", "bool", "byte",
        "char", "string", "out", "ref", "extern", "template", "typename",
        "noexcept", "auto", "nullptr", "include", "pragma", "once",
        // Rust & Go
        "fn", "mut", "pub", "match", "impl", "trait", "mod", "use", "move", "loop", "where",
        "Result", "Option", "Some", "Ok", "Err",
        "func", "range", "select", "make", "map", "go", "defer", "chan", "package"
    };

    private static SolidColorBrush Freeze(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    public static string Render(
        InlineCollection inlines,
        string code,
        bool showLineNumbers,
        bool caretVisible,
        bool isWaitingForNextLine,
        int eraseTypedCharsOnActiveLine = 0,
        bool erasePreviousCompletedLines = false,
        bool stripErasedPrefix = false,
        bool stripLeadingIndentOnActiveLine = false,
        GhostTheme theme = GhostTheme.CyberCyan)
    {
        inlines.Clear();
        var pal = GetPalette(theme);

        string[] lines = code.Split('\n');
        bool inBlockComment = false;
        int lastLineIdx = lines.Length - 1;
        bool activeLineFullyErased = false;
        string visibleActiveSuffix = string.Empty;

        for (int lineIdx = 0; lineIdx < lines.Length; lineIdx++)
        {
            if (lineIdx > 0)
            {
                inlines.Add(new LineBreak());
            }

            bool isActiveLine = lineIdx == lastLineIdx;
            string line = lines[lineIdx];

            if (showLineNumbers)
            {
                inlines.Add(new Run($"{lineIdx + 1,2}  ")
                {
                    Foreground = (!isActiveLine && erasePreviousCompletedLines)
                        ? Brushes.Transparent
                        : (isActiveLine ? pal.ActiveLineNum : pal.LineNum),
                    FontWeight = isActiveLine ? FontWeights.SemiBold : FontWeights.Normal
                });
            }

            if (!isActiveLine && erasePreviousCompletedLines)
            {
                UpdateBlockCommentStateOnly(line, ref inBlockComment);
                inlines.Add(new Run(" ") { Foreground = Brushes.Transparent });
                continue;
            }

            int eraseEnd = 0;
            if (isActiveLine && line.Length > 0)
            {
                int indentEnd = 0;
                while (indentEnd < line.Length && (line[indentEnd] == ' ' || line[indentEnd] == '\t'))
                    indentEnd++;

                if (eraseTypedCharsOnActiveLine > 0)
                {
                    eraseEnd = Math.Min(line.Length, indentEnd + eraseTypedCharsOnActiveLine);
                }
                else if (stripLeadingIndentOnActiveLine)
                {
                    eraseEnd = indentEnd;
                }

                if (eraseEnd >= line.Length)
                    activeLineFullyErased = true;

                visibleActiveSuffix = eraseEnd < line.Length ? line[eraseEnd..] : string.Empty;
            }

            TokenizeLine(inlines, line, ref inBlockComment, eraseEnd, stripErasedPrefix && isActiveLine, pal);
        }

        if (!activeLineFullyErased)
        {
            inlines.Add(new Run("▍")
            {
                Foreground = caretVisible ? pal.Caret : Brushes.Transparent,
                FontWeight = FontWeights.Bold
            });
        }

        if (isWaitingForNextLine)
        {
            inlines.Add(new Run(activeLineFullyErased ? " ↵" : "  ↵")
            {
                Foreground = caretVisible ? pal.WaitCue : pal.LineNum,
                FontWeight = FontWeights.SemiBold
            });
        }

        return visibleActiveSuffix;
    }

    private static void UpdateBlockCommentStateOnly(string line, ref bool inBlockComment)
    {
        int i = 0;
        int len = line.Length;
        while (i < len)
        {
            if (inBlockComment)
            {
                if (i + 1 < len && line[i] == '*' && line[i + 1] == '/')
                {
                    inBlockComment = false;
                    i += 2;
                    continue;
                }
                i++;
                continue;
            }

            char c = line[i];
            if (c == '/' && i + 1 < len && line[i + 1] == '/')
                return;

            if (c == '/' && i + 1 < len && line[i + 1] == '*')
            {
                inBlockComment = true;
                i += 2;
                continue;
            }

            if (c is '"' or '\'' or '`')
            {
                char quote = c;
                i++;
                while (i < len)
                {
                    if (line[i] == '\\' && i + 1 < len) { i += 2; continue; }
                    if (line[i] == quote) { i++; break; }
                    i++;
                }
                continue;
            }

            i++;
        }
    }

    private static void TokenizeLine(
        InlineCollection inlines,
        string line,
        ref bool inBlockComment,
        int eraseEnd,
        bool stripPrefix,
        GhostPalette pal)
    {
        int i = 0;
        int len = line.Length;

        while (i < len)
        {
            if (inBlockComment)
            {
                int endIdx = line.IndexOf("*/", i, StringComparison.Ordinal);
                if (endIdx == -1)
                {
                    AddRunMasked(inlines, line, i, len, eraseEnd, stripPrefix, pal.Comment, italic: true);
                    return;
                }
                AddRunMasked(inlines, line, i, endIdx + 2, eraseEnd, stripPrefix, pal.Comment, italic: true);
                i = endIdx + 2;
                inBlockComment = false;
                continue;
            }

            char c = line[i];

            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < len && char.IsWhiteSpace(line[i])) i++;
                AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, pal.Default);
                continue;
            }

            if (c == '/' && i + 1 < len && line[i + 1] == '*')
            {
                int endIdx = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (endIdx == -1)
                {
                    AddRunMasked(inlines, line, i, len, eraseEnd, stripPrefix, pal.Comment, italic: true);
                    inBlockComment = true;
                    return;
                }
                AddRunMasked(inlines, line, i, endIdx + 2, eraseEnd, stripPrefix, pal.Comment, italic: true);
                i = endIdx + 2;
                continue;
            }

            if (c == '/' && i + 1 < len && line[i + 1] == '/')
            {
                AddRunMasked(inlines, line, i, len, eraseEnd, stripPrefix, pal.Comment, italic: true);
                return;
            }

            if (c == '#')
            {
                // Rust attribute #[derive(...)] or #![allow(...)]
                if ((i + 1 < len && line[i + 1] == '[') || (i + 2 < len && line[i + 1] == '!' && line[i + 2] == '['))
                {
                    int close = line.IndexOf(']', i);
                    int end = close >= 0 ? close + 1 : len;
                    AddRunMasked(inlines, line, i, end, eraseEnd, stripPrefix, pal.Type);
                    i = end;
                    continue;
                }

                // C/C++/C# preprocessor directives
                if (line[i..].StartsWith("#include", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#pragma", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#define", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#region", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#endregion", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#if", StringComparison.Ordinal) ||
                    line[i..].StartsWith("#endif", StringComparison.Ordinal))
                {
                    int start = i;
                    i++;
                    while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                    AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, pal.Keyword);
                    continue;
                }

                AddRunMasked(inlines, line, i, len, eraseEnd, stripPrefix, pal.Comment, italic: true);
                return;
            }

            if (c is '"' or '\'' or '`')
            {
                // Detect Rust lifetimes (&'a str, <'static>, +'a) so single ' doesn't consume the rest of the line as a string
                if (c == '\'' && i + 1 < len && (char.IsLetter(line[i + 1]) || line[i + 1] == '_'))
                {
                    bool isCharLiteral = (i + 2 < len && line[i + 2] == '\'')
                                      || (i + 3 < len && line[i + 1] == '\\' && line[i + 3] == '\'');
                    int prevIdx = i - 1;
                    while (prevIdx >= 0 && line[prevIdx] == ' ') prevIdx--;
                    bool rustLifetimeContext = prevIdx >= 0 && line[prevIdx] is '&' or '<' or '+' or ',';

                    if (!isCharLiteral && rustLifetimeContext)
                    {
                        int ltStart = i;
                        i++;
                        while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                        AddRunMasked(inlines, line, ltStart, i, eraseEnd, stripPrefix, pal.Type);
                        continue;
                    }
                }

                int start = i;
                char quote = c;
                i++;
                while (i < len)
                {
                    if (line[i] == '\\' && i + 1 < len)
                    {
                        i += 2;
                        continue;
                    }
                    if (line[i] == quote)
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, pal.String);
                continue;
            }

            if (c == '@' && i + 1 < len && (char.IsLetter(line[i + 1]) || line[i + 1] == '_'))
            {
                int start = i;
                i++;
                while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '_' || line[i] == '.')) i++;
                AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, pal.Type);
                continue;
            }

            if (char.IsDigit(c))
            {
                int start = i;
                while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '.' || line[i] == '_')) i++;
                AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, pal.Number);
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                string word = line[start..i];

                Brush brush;
                if (Keywords.Contains(word))
                    brush = pal.Keyword;
                else if (i < len && (line[i] == '(' || line[i] == '!'))
                    brush = pal.Function;
                else if (word.Length > 1 && char.IsUpper(word[0]) && word.Any(char.IsLower))
                    brush = pal.Type;
                else
                    brush = pal.Default;

                AddRunMasked(inlines, line, start, i, eraseEnd, stripPrefix, brush);
                continue;
            }

            AddRunMasked(inlines, line, i, i + 1, eraseEnd, stripPrefix, pal.Operator);
            i++;
        }
    }

    private static void AddRunMasked(
        InlineCollection inlines,
        string line,
        int start,
        int end,
        int eraseEnd,
        bool stripPrefix,
        Brush foreground,
        bool italic = false)
    {
        if (end <= start) return;

        if (eraseEnd <= start)
        {
            var run = new Run(line[start..end]) { Foreground = foreground };
            if (italic) run.FontStyle = FontStyles.Italic;
            inlines.Add(run);
            return;
        }

        if (eraseEnd >= end)
        {
            if (!stripPrefix)
                inlines.Add(new Run(line[start..end]) { Foreground = Brushes.Transparent });
            return;
        }

        if (!stripPrefix)
            inlines.Add(new Run(line[start..eraseEnd]) { Foreground = Brushes.Transparent });

        var visibleRun = new Run(line[eraseEnd..end]) { Foreground = foreground };
        if (italic) visibleRun.FontStyle = FontStyles.Italic;
        inlines.Add(visibleRun);
    }
}
