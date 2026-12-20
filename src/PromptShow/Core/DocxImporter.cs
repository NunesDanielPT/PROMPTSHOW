using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Xml.Linq;

namespace PromptShow.Core
{
    /// <summary>Lightweight .docx reader (no external dependencies): paragraphs, alignment, bold, italic, underline, size, colour.</summary>
    public static class DocxImporter
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        public static FlowDocument Load(string path, AppSettings s)
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException(Loc.L("Ficheiro .docx inválido (sem word/document.xml).", "Invalid .docx file (no word/document.xml)."));
            XDocument xml;
            using (var st = entry.Open()) xml = XDocument.Load(st);

            var doc = DocUtil.CreateEmpty(s);
            doc.Blocks.Clear();

            var body = xml.Root?.Element(W + "body");
            if (body == null) return DocUtil.CreateEmpty(s);

            foreach (var wp in body.Descendants(W + "p"))
            {
                var para = new Paragraph();
                var pPr = wp.Element(W + "pPr");
                var jc = pPr?.Element(W + "jc")?.Attribute(W + "val")?.Value;
                para.TextAlignment = jc switch
                {
                    "center" => TextAlignment.Center,
                    "right" or "end" => TextAlignment.Right,
                    "both" or "distribute" => TextAlignment.Justify,
                    _ => TextAlignment.Left
                };

                foreach (var wr in wp.Elements().Where(e => e.Name == W + "r" || e.Name == W + "hyperlink").SelectMany(e => e.Name == W + "r" ? new[] { e } : e.Elements(W + "r").ToArray()))
                {
                    var rPr = wr.Element(W + "rPr");
                    foreach (var child in wr.Elements())
                    {
                        if (child.Name == W + "t")
                        {
                            var run = new Run(child.Value);
                            ApplyRunProps(run, rPr);
                            para.Inlines.Add(run);
                        }
                        else if (child.Name == W + "tab")
                        {
                            var run = new Run("\t");
                            ApplyRunProps(run, rPr);
                            para.Inlines.Add(run);
                        }
                        else if (child.Name == W + "br" || child.Name == W + "cr")
                        {
                            para.Inlines.Add(new LineBreak());
                        }
                    }
                }
                doc.Blocks.Add(para);
            }

            if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
            return doc;
        }

        private static bool On(XElement? e)
        {
            if (e == null) return false;
            var v = e.Attribute(W + "val")?.Value;
            return v == null || (v != "0" && v != "false" && v != "none");
        }

        private static void ApplyRunProps(Run run, XElement? rPr)
        {
            if (rPr == null) return;
            if (On(rPr.Element(W + "b"))) run.FontWeight = FontWeights.Bold;
            if (On(rPr.Element(W + "i"))) run.FontStyle = FontStyles.Italic;
            if (On(rPr.Element(W + "u"))) run.TextDecorations = TextDecorations.Underline;
            if (On(rPr.Element(W + "strike"))) run.TextDecorations = TextDecorations.Strikethrough;

            var sz = rPr.Element(W + "sz")?.Attribute(W + "val")?.Value;
            if (double.TryParse(sz, out var halfPoints) && halfPoints > 0)
                run.FontSize = halfPoints / 2.0 * 96.0 / 72.0;

            var color = rPr.Element(W + "color")?.Attribute(W + "val")?.Value;
            if (!string.IsNullOrEmpty(color) && color != "auto" && color.Length == 6)
            {
                try { run.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + color)); } catch { }
            }

            var hl = rPr.Element(W + "highlight")?.Attribute(W + "val")?.Value;
            if (!string.IsNullOrEmpty(hl) && hl != "none")
            {
                try
                {
                    var c = (Color)ColorConverter.ConvertFromString(hl switch
                    {
                        "darkBlue" => "DarkBlue", "darkCyan" => "DarkCyan", "darkGreen" => "DarkGreen",
                        "darkMagenta" => "DarkMagenta", "darkRed" => "DarkRed", "darkYellow" => "Olive",
                        "darkGray" => "DarkGray", "lightGray" => "LightGray",
                        _ => char.ToUpperInvariant(hl[0]) + hl.Substring(1)
                    });
                    run.Background = new SolidColorBrush(c);
                }
                catch { }
            }

            var font = rPr.Element(W + "rFonts")?.Attribute(W + "ascii")?.Value;
            if (!string.IsNullOrEmpty(font)) run.FontFamily = new FontFamily(font);
        }
    }
}
