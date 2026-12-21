using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace VideoKioskSync
{
    public enum MarkdownBlockKind
    {
        Paragraph = 0,
        Heading = 1,
        Bullet = 2,
        Numbered = 3
    }

    public sealed class MarkdownBlock
    {
        public MarkdownBlockKind Kind { get; set; }
        public int Level { get; set; }
        public string Text { get; set; }
        public string Marker { get; set; }
    }

    public enum MarkdownSpanKind
    {
        Plain = 0,
        Bold = 1,
        Code = 2
    }

    public sealed class MarkdownSpan
    {
        public MarkdownSpanKind Kind { get; set; }
        public string Text { get; set; }
    }

    /// <summary>
    /// Janela temática de notas da versão ("Novidades da vX.Y.Z") com renderizador
    /// de Markdown simples (títulos, listas, negrito e código inline).
    /// </summary>
    public static class ReleaseNotesWindow
    {
        public static List<MarkdownBlock> ParseMarkdownBlocks(string markdown)
        {
            var result = new List<MarkdownBlock>();
            if (string.IsNullOrWhiteSpace(markdown)) return result;

            string normalized = markdown.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] lines = normalized.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                string trimmed = raw.Trim();
                if (trimmed.Length == 0) continue;

                // Títulos: #, ##, ###
                if (trimmed.StartsWith("#"))
                {
                    int level = 0;
                    while (level < trimmed.Length && trimmed[level] == '#') level++;
                    if (level >= 1 && level <= 4 && level < trimmed.Length && trimmed[level] == ' ')
                    {
                        result.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.Heading,
                            Level = level,
                            Text = trimmed.Substring(level + 1).Trim()
                        });
                        continue;
                    }
                }

                // Lista com marcador: "- ", "* ", "• "
                if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
                {
                    result.Add(new MarkdownBlock
                    {
                        Kind = MarkdownBlockKind.Bullet,
                        Marker = "•",
                        Text = trimmed.Substring(2).Trim()
                    });
                    continue;
                }

                // Lista numerada: "1. ", "2. "
                int dotIdx = trimmed.IndexOf(". ");
                if (dotIdx > 0 && dotIdx <= 3)
                {
                    bool allDigits = true;
                    for (int d = 0; d < dotIdx; d++)
                    {
                        if (!char.IsDigit(trimmed[d])) { allDigits = false; break; }
                    }
                    if (allDigits)
                    {
                        result.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.Numbered,
                            Marker = trimmed.Substring(0, dotIdx + 1),
                            Text = trimmed.Substring(dotIdx + 2).Trim()
                        });
                        continue;
                    }
                }

                result.Add(new MarkdownBlock
                {
                    Kind = MarkdownBlockKind.Paragraph,
                    Text = trimmed
                });
            }
            return result;
        }

        public static List<MarkdownSpan> ParseInlineSpans(string text)
        {
            var spans = new List<MarkdownSpan>();
            if (string.IsNullOrEmpty(text)) return spans;

            int i = 0;
            var plainBuf = new StringBuilder();
            while (i < text.Length)
            {
                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
                {
                    int close = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (close > i + 2)
                    {
                        if (plainBuf.Length > 0)
                        {
                            spans.Add(new MarkdownSpan { Kind = MarkdownSpanKind.Plain, Text = plainBuf.ToString() });
                            plainBuf.Length = 0;
                        }
                        spans.Add(new MarkdownSpan { Kind = MarkdownSpanKind.Bold, Text = text.Substring(i + 2, close - (i + 2)) });
                        i = close + 2;
                        continue;
                    }
                }

                if (text[i] == '`')
                {
                    int close = text.IndexOf('`', i + 1);
                    if (close > i + 1)
                    {
                        if (plainBuf.Length > 0)
                        {
                            spans.Add(new MarkdownSpan { Kind = MarkdownSpanKind.Plain, Text = plainBuf.ToString() });
                            plainBuf.Length = 0;
                        }
                        spans.Add(new MarkdownSpan { Kind = MarkdownSpanKind.Code, Text = text.Substring(i + 1, close - (i + 1)) });
                        i = close + 1;
                        continue;
                    }
                }

                plainBuf.Append(text[i]);
                i++;
            }

            if (plainBuf.Length > 0)
            {
                spans.Add(new MarkdownSpan { Kind = MarkdownSpanKind.Plain, Text = plainBuf.ToString() });
            }
            return spans;
        }

        /// <summary>
        /// Exibe as notas da versão. Retorna true se o usuário clicou em "Reiniciar e atualizar".
        /// </summary>
        public static bool Show(Window owner, string version, string currentVersion, string markdownNotes, bool canInstall)
        {
            string cleanVer = (version ?? string.Empty).Trim().TrimStart('v', 'V');
            string title = string.IsNullOrEmpty(cleanVer) ? "Novidades da versão" : ("Novidades da v" + cleanVer);

            var dlg = new Window
            {
                Title = title,
                Width = 560,
                Height = 460,
                MinWidth = 440,
                MinHeight = 320,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Owner = owner,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                ResizeMode = ResizeMode.CanResize,
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };

            // Cabeçalho
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            if (!string.IsNullOrEmpty(currentVersion))
            {
                string sub = canInstall
                    ? string.Format("Versão instalada: v{0}  →  Nova versão pronta: v{1}", currentVersion.TrimStart('v', 'V'), cleanVer)
                    : string.Format("Versão instalada: v{0}", currentVersion.TrimStart('v', 'V'));
                header.Children.Add(new TextBlock
                {
                    Text = sub,
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Rodapé de botões
            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };

            if (canInstall)
            {
                var btnLater = UiStyles.CreateGhostButton("Depois", 30);
                btnLater.MinWidth = 90;
                btnLater.Margin = new Thickness(0, 0, 8, 0);
                btnLater.IsCancel = true;
                btnLater.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };

                var btnRestart = UiStyles.CreatePrimaryButton("Reiniciar e atualizar", 30, UiStyles.IconRefresh);
                btnRestart.MinWidth = 160;
                btnRestart.IsDefault = true;
                btnRestart.Click += (s, e) => { dlg.DialogResult = true; dlg.Close(); };

                btnRow.Children.Add(btnLater);
                btnRow.Children.Add(btnRestart);
            }
            else
            {
                var btnClose = UiStyles.CreateGhostButton("Fechar", 30);
                btnClose.MinWidth = 90;
                btnClose.IsCancel = true;
                btnClose.IsDefault = true;
                btnClose.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
                btnRow.Children.Add(btnClose);
            }

            DockPanel.SetDock(btnRow, Dock.Bottom);
            root.Children.Add(btnRow);

            // Corpo com Markdown renderizado
            var bodyCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var contentPanel = new StackPanel();
            var blocks = ParseMarkdownBlocks(markdownNotes);
            if (blocks.Count == 0)
            {
                contentPanel.Children.Add(new TextBlock
                {
                    Text = "Nenhuma nota de versão publicada para esta release.",
                    FontSize = 12.5,
                    FontStyle = FontStyles.Italic,
                    Foreground = Theme.TextMutedBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    var blk = blocks[i];
                    if (blk.Kind == MarkdownBlockKind.Heading)
                    {
                        double fs = blk.Level == 1 ? 15 : (blk.Level == 2 ? 13.5 : 12.5);
                        var tb = BuildInlineTextBlock(blk.Text, fs, FontWeights.SemiBold, Theme.TextPrimary);
                        tb.Margin = new Thickness(0, i == 0 ? 0 : 12, 0, 4);
                        contentPanel.Children.Add(tb);
                    }
                    else if (blk.Kind == MarkdownBlockKind.Bullet || blk.Kind == MarkdownBlockKind.Numbered)
                    {
                        var row = new Grid { Margin = new Thickness(6, 2, 0, 3) };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(blk.Kind == MarkdownBlockKind.Bullet ? 14 : 22) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        var marker = new TextBlock
                        {
                            Text = blk.Marker,
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.AccentLabelBrush,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        Grid.SetColumn(marker, 0);
                        row.Children.Add(marker);

                        var tb = BuildInlineTextBlock(blk.Text, 12, FontWeights.Normal, Theme.TextPrimary);
                        Grid.SetColumn(tb, 1);
                        row.Children.Add(tb);
                        contentPanel.Children.Add(row);
                    }
                    else
                    {
                        var tb = BuildInlineTextBlock(blk.Text, 12, FontWeights.Normal, Theme.TextSecondaryBrush);
                        tb.Margin = new Thickness(0, 2, 0, 6);
                        contentPanel.Children.Add(tb);
                    }
                }
            }

            scroll.Content = contentPanel;
            bodyCard.Child = scroll;
            root.Children.Add(bodyCard);

            UiStyles.ApplyNotionChrome(dlg, title, root, false, false);
            bool? res = dlg.ShowDialog();
            return res == true;
        }

        private static TextBlock BuildInlineTextBlock(string text, double fontSize, FontWeight baseWeight, Brush baseBrush)
        {
            var tb = new TextBlock
            {
                FontSize = fontSize,
                FontWeight = baseWeight,
                Foreground = baseBrush,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = fontSize + 5
            };
            var spans = ParseInlineSpans(text);
            for (int i = 0; i < spans.Count; i++)
            {
                var sp = spans[i];
                if (sp.Kind == MarkdownSpanKind.Bold)
                {
                    tb.Inlines.Add(new Run(sp.Text) { FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                }
                else if (sp.Kind == MarkdownSpanKind.Code)
                {
                    tb.Inlines.Add(new Run(" " + sp.Text + " ")
                    {
                        FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                        FontSize = Math.Max(10.5, fontSize - 0.5),
                        Foreground = Theme.AccentLabelBrush,
                        Background = Theme.NeutralBrush()
                    });
                }
                else
                {
                    tb.Inlines.Add(new Run(sp.Text));
                }
            }
            return tb;
        }
    }
}
