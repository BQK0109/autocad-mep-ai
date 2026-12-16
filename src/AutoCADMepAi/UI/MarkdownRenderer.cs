using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AutoCADMepAi.UI
{
    public static class MarkdownRenderer
    {
        private static readonly Brush TextBrush = Brushes.White;
        private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
        private static readonly Brush HeadingBrush = new SolidColorBrush(Color.FromRgb(147, 197, 253));
        private static readonly Brush CodeBg = new SolidColorBrush(Color.FromRgb(24, 24, 30));
        private static readonly Brush CodeFg = new SolidColorBrush(Color.FromRgb(134, 239, 172));
        private static readonly Brush TableBorderBrush = new SolidColorBrush(Color.FromRgb(75, 85, 99));
        private static readonly Brush TableHeaderBg = new SolidColorBrush(Color.FromRgb(51, 65, 85));
        private static readonly Brush TableAltRowBg = new SolidColorBrush(Color.FromRgb(30, 32, 40));

        private static readonly Regex InlinePattern = new Regex(
            @"(\*\*[^\*]+\*\*|`[^`]+`|\*[^\*]+\*)",
            RegexOptions.Compiled);

        public static RichTextBox CreateRichTextBox(string markdown)
        {
            var doc = BuildFlowDocument(markdown ?? "");
            return new RichTextBox
            {
                Document = doc,
                IsReadOnly = true,
                IsDocumentEnabled = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = TextBrush,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5
            };
        }

        private static FlowDocument BuildFlowDocument(string markdown)
        {
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Foreground = TextBrush
            };

            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            int i = 0;

            while (i < lines.Length)
            {
                var line = lines[i];
                var trimmed = line.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    i++;
                    continue;
                }

                // Kiểm tra bảng Markdown: dòng hiện tại có '|', dòng kế tiếp là separator |---|
                if (trimmed.Contains("|") &&
                    i + 1 < lines.Length &&
                    IsTableSeparator(lines[i + 1]))
                {
                    var tableLines = new List<string> { trimmed };
                    i += 2; // bỏ qua dòng separator
                    while (i < lines.Length && lines[i].Trim().Contains("|"))
                    {
                        tableLines.Add(lines[i].Trim());
                        i++;
                    }
                    doc.Blocks.Add(BuildTable(tableLines));
                    continue;
                }

                // Tiêu đề (#, ##, ###)
                if (trimmed.StartsWith("### ") || trimmed.StartsWith("## ") || trimmed.StartsWith("# "))
                {
                    var headingText = trimmed.TrimStart('#', ' ');
                    var p = new Paragraph { Margin = new Thickness(0, 6, 0, 3) };
                    p.Inlines.Add(new Run(headingText)
                    {
                        FontWeight = FontWeights.Bold,
                        FontSize = trimmed.StartsWith("# ") ? 14 : 13,
                        Foreground = HeadingBrush
                    });
                    doc.Blocks.Add(p);
                    i++;
                    continue;
                }

                // Danh sách bullet (- hoặc * hoặc •)
                if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
                {
                    var p = new Paragraph
                    {
                        Margin = new Thickness(8, 1, 0, 2),
                        TextIndent = -8
                    };
                    p.Inlines.Add(new Run("• ") { Foreground = HeadingBrush, FontWeight = FontWeights.Bold });
                    AppendFormattedInlines(p.Inlines, trimmed.Substring(2));
                    doc.Blocks.Add(p);
                    i++;
                    continue;
                }

                // Đoạn văn thông thường
                var para = new Paragraph { Margin = new Thickness(0, 2, 0, 4) };
                AppendFormattedInlines(para.Inlines, trimmed);
                doc.Blocks.Add(para);
                i++;
            }

            return doc;
        }

        private static bool IsTableSeparator(string line)
        {
            var t = line.Trim();
            if (!t.Contains("-")) return false;
            var stripped = t.Replace("|", "").Replace("-", "").Replace(":", "").Replace(" ", "");
            return stripped.Length == 0;
        }

        private static Table BuildTable(List<string> rows)
        {
            var parsedRows = rows.Select(SplitTableRow).ToList();
            int colCount = parsedRows.Max(r => r.Count);

            var table = new Table
            {
                CellSpacing = 0,
                Margin = new Thickness(0, 4, 0, 6),
                BorderBrush = TableBorderBrush,
                BorderThickness = new Thickness(0.5)
            };

            for (int c = 0; c < colCount; c++)
            {
                table.Columns.Add(new TableColumn());
            }

            var group = new TableRowGroup();
            for (int r = 0; r < parsedRows.Count; r++)
            {
                var row = new TableRow();
                bool isHeader = r == 0;
                row.Background = isHeader
                    ? TableHeaderBg
                    : (r % 2 == 0 ? TableAltRowBg : Brushes.Transparent);

                for (int c = 0; c < colCount; c++)
                {
                    string cellText = c < parsedRows[r].Count ? parsedRows[r][c] : "";
                    var p = new Paragraph { Margin = new Thickness(0), FontSize = 11.5 };
                    if (isHeader)
                    {
                        p.Inlines.Add(new Run(cellText) { FontWeight = FontWeights.Bold, Foreground = Brushes.White });
                    }
                    else
                    {
                        AppendFormattedInlines(p.Inlines, cellText);
                    }

                    var cell = new TableCell(p)
                    {
                        Padding = new Thickness(5, 3, 5, 3),
                        BorderBrush = TableBorderBrush,
                        BorderThickness = new Thickness(0.5)
                    };
                    row.Cells.Add(cell);
                }

                group.Rows.Add(row);
            }

            table.RowGroups.Add(group);
            return table;
        }

        private static List<string> SplitTableRow(string line)
        {
            var trimmed = line.Trim().Trim('|');
            return trimmed.Split('|').Select(s => s.Trim()).ToList();
        }

        private static void AppendFormattedInlines(InlineCollection inlines, string text)
        {
            int lastIndex = 0;
            foreach (Match match in InlinePattern.Matches(text))
            {
                if (match.Index > lastIndex)
                {
                    inlines.Add(new Run(text.Substring(lastIndex, match.Index - lastIndex)));
                }

                var token = match.Value;
                if (token.StartsWith("**") && token.EndsWith("**") && token.Length > 4)
                {
                    inlines.Add(new Run(token.Substring(2, token.Length - 4))
                    {
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White
                    });
                }
                else if (token.StartsWith("`") && token.EndsWith("`") && token.Length > 2)
                {
                    inlines.Add(new Run(" " + token.Substring(1, token.Length - 2) + " ")
                    {
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11.5,
                        Background = CodeBg,
                        Foreground = CodeFg
                    });
                }
                else if (token.StartsWith("*") && token.EndsWith("*") && token.Length > 2)
                {
                    inlines.Add(new Run(token.Substring(1, token.Length - 2))
                    {
                        FontStyle = FontStyles.Italic,
                        Foreground = MutedBrush
                    });
                }
                else
                {
                    inlines.Add(new Run(token));
                }

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                inlines.Add(new Run(text.Substring(lastIndex)));
            }
        }
    }
}
