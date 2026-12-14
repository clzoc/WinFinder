using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace WinFinder.Utilities {
    public enum SyntaxTokenKind {
        Plain = 0,
        Keyword,
        String,
        Comment,
        Number,
        TagOrKey
    }

    public struct SyntaxSpan {
        public SyntaxTokenKind Kind;
        public string Text;
    }

    /// <summary>
    /// Ultra-lightweight syntax tokenizer and FlowDocument builder for Quick Look Pro code previews.
    /// Zero external dependencies, theme-aware colors for both Light and Dark modes.
    /// </summary>
    public static class CodeSyntaxHighlighter {
        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal) {
            "using", "namespace", "class", "struct", "enum", "interface", "public", "private", "protected",
            "internal", "static", "readonly", "sealed", "override", "virtual", "async", "await", "return",
            "void", "var", "string", "int", "long", "double", "float", "bool", "byte", "new", "null", "true",
            "false", "if", "else", "switch", "case", "default", "for", "foreach", "while", "try", "catch",
            "finally", "throw", "in", "out", "ref", "get", "set", "partial", "const", "this", "base",
            "def", "import", "from", "as", "pass", "None", "True", "False", "lambda", "with", "yield",
            "function", "let", "export", "extends", "implements", "typeof", "undefined", "fn", "mut", "pub",
            "impl", "match", "SELECT", "FROM", "WHERE", "JOIN", "INSERT", "UPDATE", "DELETE", "CREATE", "TABLE"
        };

        private static readonly Regex TokenPattern = new Regex(
            @"(?<comment>//[^\r\n]*|/\*[\s\S]*?\*/|#[^\r\n]*|<!--[\s\S]*?-->)|" +
            @"(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|" +
            @"(?<tag></?[\w:\.-]+|\b[\w-]+(?=\s*=))|" +
            @"(?<number>\b0x[0-9a-fA-F]+\b|\b\d+(?:\.\d+)?\b)|" +
            @"(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            RegexOptions.Compiled);

        public static List<SyntaxSpan> Tokenize(string code, string extension) {
            var spans = new List<SyntaxSpan>();
            if (string.IsNullOrEmpty(code)) return spans;

            string ext = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
            bool isMarkup = ext == "xml" || ext == "xaml" || ext == "html" || ext == "htm" || ext == "csproj" || ext == "svg";
            bool isJson = ext == "json";
            bool allowHashComment = ext == "py" || ext == "sh" || ext == "ps1" || ext == "yaml" || ext == "yml" || ext == "toml" || ext == "ini" || ext == "rb" || ext == "gitignore";

            int pos = 0;
            foreach (Match m in TokenPattern.Matches(code)) {
                if (m.Index > pos) {
                    spans.Add(new SyntaxSpan { Kind = SyntaxTokenKind.Plain, Text = code.Substring(pos, m.Index - pos) });
                }

                SyntaxTokenKind kind = SyntaxTokenKind.Plain;
                if (m.Groups["comment"].Success) {
                    string txt = m.Value;
                    kind = (txt.StartsWith("#", StringComparison.Ordinal) && !allowHashComment)
                        ? SyntaxTokenKind.Plain
                        : SyntaxTokenKind.Comment;
                } else if (m.Groups["string"].Success) {
                    if (isJson) {
                        int after = m.Index + m.Length;
                        while (after < code.Length && (code[after] == ' ' || code[after] == '\t')) after++;
                        kind = (after < code.Length && code[after] == ':') ? SyntaxTokenKind.TagOrKey : SyntaxTokenKind.String;
                    } else {
                        kind = SyntaxTokenKind.String;
                    }
                } else if (m.Groups["tag"].Success && isMarkup) {
                    kind = SyntaxTokenKind.TagOrKey;
                } else if (m.Groups["number"].Success) {
                    kind = SyntaxTokenKind.Number;
                } else if (m.Groups["word"].Success && !isMarkup && !isJson) {
                    if (Keywords.Contains(m.Value)) {
                        kind = SyntaxTokenKind.Keyword;
                    }
                }

                spans.Add(new SyntaxSpan { Kind = kind, Text = m.Value });
                pos = m.Index + m.Length;
            }

            if (pos < code.Length) {
                spans.Add(new SyntaxSpan { Kind = SyntaxTokenKind.Plain, Text = code.Substring(pos) });
            }

            return spans;
        }

        public static FlowDocument BuildFlowDocument(string code, string extension, ThemePalette palette) {
            bool dark = palette != null && palette.Mode == ThemeMode.Dark;
            Brush plainBrush = palette?.PrimaryText ?? (dark ? Brushes.WhiteSmoke : Brushes.Black);
            Brush kwBrush = FreezeBrush(dark ? "#7CC4FA" : "#2563EB");
            Brush strBrush = FreezeBrush(dark ? "#F4A261" : "#B45309");
            Brush cmtBrush = FreezeBrush(dark ? "#6A9955" : "#15803D");
            Brush numBrush = FreezeBrush(dark ? "#C4B5FD" : "#7C3AED");
            Brush tagBrush = FreezeBrush(dark ? "#38BDF8" : "#0369A1");

            // Cap preview to 12 KB for instantaneous UI layout
            string snippet = code != null && code.Length > 12000
                ? code.Substring(0, 12000) + "\n…"
                : (code ?? string.Empty);

            var para = new Paragraph {
                Margin = new Thickness(0),
                LineHeight = 17.5
            };

            List<SyntaxSpan> tokens = Tokenize(snippet, extension);
            foreach (SyntaxSpan span in tokens) {
                Brush fg;
                switch (span.Kind) {
                    case SyntaxTokenKind.Keyword: fg = kwBrush; break;
                    case SyntaxTokenKind.String: fg = strBrush; break;
                    case SyntaxTokenKind.Comment: fg = cmtBrush; break;
                    case SyntaxTokenKind.Number: fg = numBrush; break;
                    case SyntaxTokenKind.TagOrKey: fg = tagBrush; break;
                    default: fg = plainBrush; break;
                }
                para.Inlines.Add(new Run(span.Text) { Foreground = fg });
            }

            return new FlowDocument(para) {
                FontFamily = new FontFamily("Consolas, Cascadia Mono, Microsoft YaHei UI"),
                FontSize = 11.5,
                PagePadding = new Thickness(2),
                PageWidth = 1400
            };
        }

        private static SolidColorBrush FreezeBrush(string hex) {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
