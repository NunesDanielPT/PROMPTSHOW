using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using PromptShow.Core;

namespace PromptShow.Engine
{
    /// <summary>
    /// The master prompter page (fixed logical size, e.g. 1920×1080). Every screen output shows this
    /// exact visual through a VisualBrush, so all outputs are always frame-identical.
    /// </summary>
    public sealed class PrompterSurface : Grid
    {
        private readonly Canvas _canvas = new() { ClipToBounds = false };
        private readonly RichTextBox _view;
        private readonly ScaleTransform _scale = new(1, 1);
        private readonly TranslateTransform _translate = new();
        private readonly Path _arrow = new();
        private readonly Rectangle _line = new() { Height = 3, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        private readonly TextBlock _countdown = new()
        {
            FontSize = 320, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed, IsHitTestVisible = false
        };
        private readonly Border _countdownBack = new()
        {
            Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)),
            Visibility = Visibility.Collapsed, IsHitTestVisible = false
        };

        private double _readingY;
        private double _textScale = 1;
        private bool _showMarkers;

        public double PageWidth { get; private set; } = 1920;
        public double PageHeight { get; private set; } = 1080;
        public double ReadingY => _readingY;

        public PrompterSurface()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = false;
            UseLayoutRounding = false;

            _view = new RichTextBox
            {
                IsReadOnly = true,
                IsHitTestVisible = false,
                Focusable = false,
                IsTabStop = false,
                IsUndoEnabled = false,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                RenderTransform = new TransformGroup { Children = { _scale, _translate } }
            };
            _view.Document = new FlowDocument { PagePadding = new Thickness(0) };
            _canvas.Children.Add(_view);

            Children.Add(_canvas);
            Children.Add(_line);
            Children.Add(_arrow);
            Children.Add(_countdownBack);
            Children.Add(_countdown);
        }

        public RichTextBox View => _view;

        public void ApplySettings(AppSettings s)
        {
            PageWidth = s.PageWidth;
            PageHeight = s.PageHeight;
            Width = PageWidth;
            Height = PageHeight;
            _textScale = s.TextScale;
            _showMarkers = s.ShowMarkersOnOutput;

            Background = ParseBrush(s.BackgroundColor, Brushes.Black);

            double margin = PageWidth * s.MarginPercent / 100.0;
            double contentWidth = Math.Max(100, PageWidth - 2 * margin);
            _view.Width = contentWidth / _textScale;
            Canvas.SetLeft(_view, margin);
            Canvas.SetTop(_view, 0);
            _scale.ScaleX = _scale.ScaleY = _textScale;

            _readingY = PageHeight * s.ReadingLinePercent / 100.0;

            var accent = ParseBrush(s.ReadingLineColor, Brushes.Orange);
            var lineBrush = accent.Clone();
            lineBrush.Opacity = 0.35;
            _line.Fill = lineBrush;
            _line.Margin = new Thickness(0, _readingY - 1.5, 0, 0);
            _line.Visibility = s.ShowReadingLine ? Visibility.Visible : Visibility.Collapsed;

            double h = Math.Max(18, PageHeight * 0.03);
            _arrow.Data = Geometry.Parse(FormattableString.Invariant($"M 0,{-h} L {h * 1.3},0 L 0,{h} Z"));
            _arrow.Fill = accent;
            _arrow.HorizontalAlignment = HorizontalAlignment.Left;
            _arrow.VerticalAlignment = VerticalAlignment.Top;
            _arrow.Margin = new Thickness(Math.Max(6, margin * 0.25), _readingY - h, 0, 0);
            _arrow.RenderTransform = new TranslateTransform(0, h);
            _arrow.Visibility = s.ShowReadingArrow ? Visibility.Visible : Visibility.Collapsed;

            _countdown.FontSize = PageHeight * 0.3;
        }

        public void SetDocument(FlowDocument doc)
        {
            doc.ClearValue(FlowDocument.PageWidthProperty);
            doc.PagePadding = new Thickness(0);
            DocUtil.PrepareForOutput(doc, _showMarkers);
            _view.Document = doc;
            _view.InvalidateMeasure();
        }

        /// <summary>Total scrollable height in page pixels (valid after layout).</summary>
        public double DocumentHeight
        {
            get
            {
                _view.UpdateLayout();
                return _view.ActualHeight * _textScale;
            }
        }

        public void SetPosition(double pos)
        {
            _translate.Y = _readingY - pos;
        }

        /// <summary>Page-pixel position that puts paragraph #index on the reading line.</summary>
        public double? ParagraphPosition(int index)
        {
            var p = DocUtil.At(_view.Document, index);
            if (p == null) return null;
            _view.UpdateLayout();
            var r = p.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            if (r.IsEmpty || double.IsInfinity(r.Top)) return null;
            double top = (r.Top + r.Height * 0.5) * _textScale;
            return Math.Max(0, top - r.Height * 0.5 * _textScale);
        }

        /// <summary>Every word shown on the prompter, in order: accent-free form (for matching), lower-case form (for the recogniser vocabulary) and its position in the text.</summary>
        public (string[] norm, string[] raw, TextPointer[] ptrs) CollectWords()
        {
            var norm = new System.Collections.Generic.List<string>();
            var raw = new System.Collections.Generic.List<string>();
            var ptrs = new System.Collections.Generic.List<TextPointer>();
            var rx = new System.Text.RegularExpressions.Regex(@"[\p{L}\p{N}]+");
            foreach (var p in DocUtil.PromptParagraphs(_view.Document))
            {
                var nav = p.ContentStart;
                while (nav != null && nav.CompareTo(p.ContentEnd) < 0)
                {
                    if (nav.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                    {
                        var run = nav.GetTextInRun(LogicalDirection.Forward);
                        foreach (System.Text.RegularExpressions.Match m in rx.Matches(run))
                        {
                            var ptr = nav.GetPositionAtOffset(m.Index);
                            if (ptr == null) continue;
                            raw.Add(m.Value.ToLowerInvariant());
                            norm.Add(Voice.VoiceFollower.Normalize(m.Value));
                            ptrs.Add(ptr);
                        }
                    }
                    nav = nav.GetNextContextPosition(LogicalDirection.Forward);
                }
            }
            return (norm.ToArray(), raw.ToArray(), ptrs.ToArray());
        }

        /// <summary>Page-pixel position that puts the line containing <paramref name="p"/> on the reading line.</summary>
        public double? PointerPosition(TextPointer p)
        {
            try
            {
                var r = p.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty || double.IsInfinity(r.Top)) return null;
                return Math.Max(0, r.Top * _textScale);
            }
            catch { return null; }
        }

        public void SetBlackout(bool on)
        {
            _canvas.Opacity = on ? 0 : 1;
        }

        public void ShowCountdown(int? n)
        {
            if (n is null or <= 0)
            {
                _countdown.Visibility = Visibility.Collapsed;
                _countdownBack.Visibility = Visibility.Collapsed;
                return;
            }
            _countdown.Text = n.Value.ToString();
            _countdown.Visibility = Visibility.Visible;
            _countdownBack.Visibility = Visibility.Visible;
        }

        public static SolidColorBrush ParseBrush(string? hex, SolidColorBrush fallback)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            }
            catch { }
            return fallback.Clone();
        }
    }
}
