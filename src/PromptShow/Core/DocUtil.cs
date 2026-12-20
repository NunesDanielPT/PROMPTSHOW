using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace PromptShow.Core
{
    public static class DocUtil
    {
        public const double MarkerBorderWidth = 6;
        public const string NoteTag = "note";
        public static readonly Color NoteColor = Color.FromArgb(0x30, 0x3D, 0xA9, 0xFC);

        public static bool IsNote(Paragraph p) => p.Tag as string == NoteTag;

        /// <summary>Paragraphs that are actually shown on the prompter (technical notes excluded).</summary>
        public static IEnumerable<Paragraph> PromptParagraphs(FlowDocument doc) => Paragraphs(doc).Where(p => !IsNote(p));

        public static void ApplyNoteStyle(Paragraph p)
        {
            p.Tag = NoteTag;
            p.ClearValue(Block.BorderBrushProperty);
            p.ClearValue(Block.BorderThicknessProperty);
            p.ClearValue(Block.PaddingProperty);
            p.Background = new SolidColorBrush(NoteColor);
            p.FontStyle = FontStyles.Italic;
        }

        public static void ClearNoteStyle(Paragraph p)
        {
            if (IsNote(p)) p.Tag = null;
            p.ClearValue(TextElement.BackgroundProperty);
            p.ClearValue(TextElement.FontStyleProperty);
        }

        public static bool HasNoteLook(Paragraph p) =>
            p.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush b && b.Color == NoteColor;

        /// <summary>Prepares a document copy for the presenter: drops technical notes and (optionally) the marker bars.</summary>
        public static void PrepareForOutput(FlowDocument doc, bool showMarkers)
        {
            foreach (var p in Paragraphs(doc).Where(IsNote).ToList())
                p.SiblingBlocks?.Remove(p);
            if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
            if (!showMarkers) HideMarkerBars(doc);
        }

        public static FlowDocument CreateEmpty(AppSettings s, string? text = null)
        {
            var doc = new FlowDocument
            {
                FontFamily = new FontFamily(s.DefaultFontFamily),
                FontSize = s.DefaultFontSize,
                Foreground = Brushes.White,
                PagePadding = new Thickness(0),
                TextAlignment = TextAlignment.Left,
            };
            doc.Blocks.Add(new Paragraph(new Run(text ?? "")));
            return doc;
        }

        public static string Serialize(FlowDocument doc) => XamlWriter.Save(doc);

        public static FlowDocument Deserialize(string xaml)
        {
            var obj = XamlReader.Parse(xaml);
            return obj as FlowDocument ?? throw new InvalidDataException("Not a FlowDocument");
        }

        /// <summary>Full-fidelity copy (keeps paragraph tags used by markers).</summary>
        public static FlowDocument Clone(FlowDocument src)
        {
            try
            {
                return Deserialize(Serialize(src));
            }
            catch (Exception ex)
            {
                Log.Error("Clone via XamlWriter failed, falling back to TextRange copy", ex);
                var dst = new FlowDocument
                {
                    FontFamily = src.FontFamily,
                    FontSize = src.FontSize,
                    Foreground = src.Foreground,
                    PagePadding = new Thickness(0)
                };
                using var ms = new MemoryStream();
                new TextRange(src.ContentStart, src.ContentEnd).Save(ms, DataFormats.XamlPackage);
                ms.Position = 0;
                new TextRange(dst.ContentStart, dst.ContentEnd).Load(ms, DataFormats.XamlPackage);
                return dst;
            }
        }

        public static IEnumerable<Paragraph> Paragraphs(FlowDocument doc) => Walk(doc.Blocks);

        private static IEnumerable<Paragraph> Walk(BlockCollection blocks)
        {
            foreach (var b in blocks.ToList())
            {
                switch (b)
                {
                    case Paragraph p: yield return p; break;
                    case List l:
                        foreach (var li in l.ListItems.ToList())
                            foreach (var p in Walk(li.Blocks)) yield return p;
                        break;
                    case Section s:
                        foreach (var p in Walk(s.Blocks)) yield return p;
                        break;
                    case Table t:
                        foreach (var rg in t.RowGroups)
                            foreach (var r in rg.Rows)
                                foreach (var c in r.Cells)
                                    foreach (var p in Walk(c.Blocks)) yield return p;
                        break;
                }
            }
        }

        /// <summary>Index among prompter paragraphs (notes skipped). A note maps to the next shown paragraph.</summary>
        public static int IndexOf(FlowDocument doc, Paragraph? p)
        {
            if (p == null) return -1;
            int i = 0;
            foreach (var x in Paragraphs(doc))
            {
                if (ReferenceEquals(x, p)) return i;
                if (!IsNote(x)) i++;
            }
            return -1;
        }

        public static Paragraph? At(FlowDocument doc, int index) =>
            index < 0 ? null : PromptParagraphs(doc).Skip(index).FirstOrDefault();

        public static int IndexOfTag(FlowDocument doc, string tag)
        {
            int i = 0;
            foreach (var p in Paragraphs(doc))
            {
                if (IsNote(p)) continue;
                if (p.Tag as string == tag) return i;
                i++;
            }
            return -1;
        }

        public static void ApplyMarkerStyle(Paragraph p, MarkerInfo m)
        {
            p.Tag = m.Tag;
            p.BorderBrush = m.Brush;
            p.BorderThickness = new Thickness(MarkerBorderWidth, 0, 0, 0);
            p.Padding = new Thickness(18, 0, 0, 0);
        }

        public static void ClearMarkerStyle(Paragraph p)
        {
            p.Tag = null;
            p.ClearValue(Block.BorderBrushProperty);
            p.ClearValue(Block.BorderThicknessProperty);
            p.ClearValue(Block.PaddingProperty);
        }

        /// <summary>Removes the visible marker bars (keeps tags) for the prompter output.</summary>
        public static void HideMarkerBars(FlowDocument doc)
        {
            foreach (var p in Paragraphs(doc))
            {
                if (p.Tag is string t && t.StartsWith("m:"))
                {
                    p.ClearValue(Block.BorderBrushProperty);
                    p.ClearValue(Block.BorderThicknessProperty);
                    p.ClearValue(Block.PaddingProperty);
                }
            }
        }

        /// <summary>Removes embedded images/controls – a prompter is text only, and they break serialization.</summary>
        public static bool RemoveUiContainers(FlowDocument doc)
        {
            bool changed = false;
            foreach (var p in Paragraphs(doc).ToList())
            {
                foreach (var iuc in p.Inlines.OfType<InlineUIContainer>().ToList())
                {
                    p.Inlines.Remove(iuc);
                    changed = true;
                }
                foreach (var span in AllInlines(p.Inlines).OfType<Span>().ToList())
                    foreach (var iuc in span.Inlines.OfType<InlineUIContainer>().ToList())
                    {
                        span.Inlines.Remove(iuc);
                        changed = true;
                    }
            }
            RemoveBlockUi(doc.Blocks, ref changed);
            return changed;
        }

        private static void RemoveBlockUi(BlockCollection blocks, ref bool changed)
        {
            foreach (var b in blocks.ToList())
            {
                if (b is BlockUIContainer) { blocks.Remove(b); changed = true; }
                else if (b is Section s) RemoveBlockUi(s.Blocks, ref changed);
                else if (b is List l) foreach (var li in l.ListItems) RemoveBlockUi(li.Blocks, ref changed);
            }
        }

        public static IEnumerable<Inline> AllInlines(InlineCollection inlines)
        {
            foreach (var i in inlines.ToList())
            {
                yield return i;
                if (i is Span s)
                    foreach (var c in AllInlines(s.Inlines)) yield return c;
            }
        }

        public static IEnumerable<Run> Runs(FlowDocument doc)
        {
            foreach (var p in Paragraphs(doc))
                foreach (var i in AllInlines(p.Inlines))
                    if (i is Run r) yield return r;
        }

        /// <summary>
        /// Makes imported/pasted content readable on a prompter: removes dark text colours and
        /// paper-white highlights, fixed line heights, and scales fonts to the prompter default size.
        /// </summary>
        public static void NormalizeForPrompter(FlowDocument doc, AppSettings s, bool adaptColors, bool normalizeSize)
        {
            RemoveUiContainers(doc);

            foreach (var p in Paragraphs(doc))
            {
                p.ClearValue(Block.LineHeightProperty);
                p.ClearValue(Block.LineStackingStrategyProperty);
                if (adaptColors) FixColors(p);
            }

            if (adaptColors)
                foreach (var p in Paragraphs(doc))
                    foreach (var i in AllInlines(p.Inlines))
                        FixColors(i);

            if (normalizeSize)
            {
                var runs = Runs(doc).Where(r => !string.IsNullOrWhiteSpace(r.Text)).ToList();
                if (runs.Count > 0)
                {
                    var mode = runs.GroupBy(r => Math.Round(r.FontSize, 1))
                                   .OrderByDescending(g => g.Sum(r => r.Text.Length))
                                   .First().Key;
                    if (mode > 0)
                    {
                        double factor = s.DefaultFontSize / mode;
                        foreach (var r in Runs(doc).ToList())
                            r.FontSize = Math.Clamp(r.FontSize * factor, 8, 600);
                        foreach (var p in Paragraphs(doc))
                        {
                            p.ClearValue(TextElement.FontSizeProperty);
                            p.Margin = new Thickness(0, 0, 0, Math.Round(s.DefaultFontSize * 0.35));
                            if (p.TextIndent > 0) p.TextIndent *= factor;
                        }
                    }
                }
            }
        }

        private static void FixColors(TextElement e)
        {
            if (e.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush fg && Luminance(fg.Color) < 0.35)
                e.ClearValue(TextElement.ForegroundProperty);
            if (e.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush bg && (Luminance(bg.Color) > 0.85 || bg.Color.A == 0))
                e.ClearValue(TextElement.BackgroundProperty);
        }

        public static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

        public static string PlainText(FlowDocument doc) => new TextRange(doc.ContentStart, doc.ContentEnd).Text;

        public static int WordCount(FlowDocument doc)
        {
            var t = PlainText(doc);
            int count = 0;
            bool inWord = false;
            foreach (var ch in t)
            {
                if (char.IsWhiteSpace(ch)) inWord = false;
                else if (!inWord) { inWord = true; count++; }
            }
            return count;
        }

        public static FlowDocument FromPlainText(string text, AppSettings s)
        {
            var doc = CreateEmpty(s);
            doc.Blocks.Clear();
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var line in lines)
                doc.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0, 0, 0, Math.Round(s.DefaultFontSize * 0.35)) });
            if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
            return doc;
        }

        public static FlowDocument FromRtf(string rtf, AppSettings s)
        {
            var doc = CreateEmpty(s);
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            using var ms = new MemoryStream(Encoding.Default.GetBytes(rtf));
            range.Load(ms, DataFormats.Rtf);
            return doc;
        }

        public static FlowDocument FromRtfFile(string path, AppSettings s)
        {
            var doc = CreateEmpty(s);
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            using var fs = File.OpenRead(path);
            range.Load(fs, DataFormats.Rtf);
            return doc;
        }

        /// <summary>Text from a PDF (no images). Blank lines separate paragraphs; wrapped lines are joined.</summary>
        public static FlowDocument FromPdf(string path, AppSettings s)
        {
            var sb = new StringBuilder();
            using (var pdf = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in pdf.GetPages())
                {
                    string text;
                    try { text = UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page); }
                    catch { text = page.Text; }
                    sb.Append(text.Replace("\r\n", "\n")).Append("\n\n");
                }
            }
            var blocks = System.Text.RegularExpressions.Regex.Split(sb.ToString(), @"\n[ \t]*\n");
            var paras = blocks.Select(b => System.Text.RegularExpressions.Regex.Replace(b.Trim(), @"\s*\n\s*", " "))
                              .Where(b => b.Length > 0);
            return FromPlainText(string.Join("\n", paras), s);
        }

        /// <summary>Inserts all blocks of <paramref name="src"/> at the selection of the target document.</summary>
        public static void InsertDocument(TextSelection selection, FlowDocument src)
        {
            using var ms = new MemoryStream();
            new TextRange(src.ContentStart, src.ContentEnd).Save(ms, DataFormats.XamlPackage);
            ms.Position = 0;
            selection.Load(ms, DataFormats.XamlPackage);
        }
    }
}
