using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PromptShow.Core;
using PromptShow.Engine;

namespace PromptShow.Output
{
    /// <summary>Immutable set of rendered strip tiles for one document version (read by the sender thread).</summary>
    public sealed class TileSet
    {
        public const int TileHeight = 512;
        public int DocRows;
        public int Width;
        public readonly ConcurrentDictionary<int, byte[]> Tiles = new();
    }

    /// <summary>
    /// Renders the script as a tall vertical strip, in tiles, at the output's resolution (UI thread).
    /// The sender thread then only copies rows — so NDI/SDI frames cost almost nothing per frame
    /// and scrolling stays perfectly smooth regardless of script length.
    /// </summary>
    public sealed class StripRenderer
    {
        private readonly Border _container = new() { ClipToBounds = true };
        private readonly Canvas _canvas = new();
        private readonly RichTextBox _rtb;
        private readonly ScaleTransform _scale = new();
        private readonly TranslateTransform _translate = new();
        private readonly ConcurrentDictionary<int, byte> _requests = new();
        private TileSet _current = new();
        private double _s = 1;
        private double _textScale = 1;

        public int ContentWidth { get; private set; }
        public int ContentHeight { get; private set; }
        public int ReadingRow { get; private set; }
        public double OutputScale => _s;
        public uint BackgroundBgra { get; private set; } = 0xFF000000;
        public uint AccentBgra { get; private set; } = 0xFF20B0FF;
        public bool ShowArrow { get; private set; }
        public bool ShowLine { get; private set; }
        public TileSet Current => _current;

        public StripRenderer()
        {
            _rtb = new RichTextBox
            {
                IsReadOnly = true,
                IsUndoEnabled = false,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                RenderTransform = new TransformGroup { Children = { _scale, _translate } }
            };
            _rtb.Document = new FlowDocument { PagePadding = new Thickness(0) };
            _canvas.Children.Add(_rtb);
            _container.Child = _canvas;
        }

        public void Configure(AppSettings s, int outW, int outH)
        {
            _s = Math.Min(outW / s.PageWidth, outH / s.PageHeight);
            _textScale = s.TextScale;
            ContentWidth = Math.Max(16, (int)Math.Round(s.PageWidth * _s));
            ContentHeight = Math.Max(16, (int)Math.Round(s.PageHeight * _s));
            ReadingRow = (int)Math.Round(s.PageHeight * s.ReadingLinePercent / 100.0 * _s);
            ShowArrow = s.ShowReadingArrow;
            ShowLine = s.ShowReadingLine;

            var bg = PrompterSurface.ParseBrush(s.BackgroundColor, Brushes.Black);
            _container.Background = bg;
            BackgroundBgra = ToBgra(bg.Color);
            AccentBgra = ToBgra(PrompterSurface.ParseBrush(s.ReadingLineColor, Brushes.Orange).Color);

            double margin = s.PageWidth * s.MarginPercent / 100.0;
            double contentWidthPage = Math.Max(100, s.PageWidth - 2 * margin);
            _rtb.Width = contentWidthPage / _textScale;
            Canvas.SetLeft(_rtb, margin * _s);
            _scale.ScaleX = _scale.ScaleY = _textScale * _s;

            _container.Width = ContentWidth;
            _container.Height = TileSet.TileHeight;
        }

        /// <summary>Loads a new document copy and pre-renders the tiles visible at <paramref name="position"/>.</summary>
        public void SetDocument(FlowDocument doc, bool showMarkers, double position)
        {
            doc.ClearValue(FlowDocument.PageWidthProperty);
            doc.PagePadding = new Thickness(0);
            if (!showMarkers) DocUtil.HideMarkerBars(doc);
            _rtb.Document = doc;
            Layout();

            var set = new TileSet
            {
                Width = ContentWidth,
                DocRows = (int)Math.Ceiling(_rtb.ActualHeight * _textScale * _s)
            };
            foreach (var k in VisibleTiles(position, set.DocRows, 1))
                RenderInto(set, k);
            _requests.Clear();
            _current = set;
        }

        /// <summary>Called by the sender thread when a tile is missing.</summary>
        public void Request(int tile) => _requests.TryAdd(tile, 0);

        /// <summary>UI thread: render missing tiles around the current position (max a couple per frame).</summary>
        public void Service(double position, int direction)
        {
            var set = _current;
            int budget = 2;
            foreach (var k in VisibleTiles(position, set.DocRows, direction))
            {
                if (budget == 0) break;
                if (set.Tiles.ContainsKey(k)) continue;
                RenderInto(set, k);
                budget--;
            }
            foreach (var k in _requests.Keys.ToList())
            {
                _requests.TryRemove(k, out _);
                if (budget == 0) break;
                if (!set.Tiles.ContainsKey(k) && k >= 0 && k * TileSet.TileHeight < set.DocRows)
                {
                    RenderInto(set, k);
                    budget--;
                }
            }
            // drop tiles far away to keep memory flat
            if (set.Tiles.Count > 24)
            {
                int center = TopRow(position) / TileSet.TileHeight;
                foreach (var k in set.Tiles.Keys.Where(k => Math.Abs(k - center) > 8).ToList())
                    set.Tiles.TryRemove(k, out _);
            }
        }

        public int TopRow(double position) => (int)Math.Round(position * _s) - ReadingRow;

        private IEnumerable<int> VisibleTiles(double position, int docRows, int direction)
        {
            int top = TopRow(position);
            int bottom = top + ContentHeight;
            int ahead = TileSet.TileHeight * 2;
            int from = direction >= 0 ? top - TileSet.TileHeight / 2 : top - ahead;
            int to = direction >= 0 ? bottom + ahead : bottom + TileSet.TileHeight / 2;
            int first = Math.Max(0, (int)Math.Floor(from / (double)TileSet.TileHeight));
            int last = Math.Min((docRows - 1) / TileSet.TileHeight, (int)Math.Floor(to / (double)TileSet.TileHeight));
            // visible tiles first
            int visFirst = Math.Max(0, top / TileSet.TileHeight);
            int visLast = Math.Max(0, bottom / TileSet.TileHeight);
            for (int k = visFirst; k <= Math.Min(visLast, last); k++) yield return k;
            for (int k = first; k <= last; k++)
                if (k < visFirst || k > visLast) yield return k;
        }

        private void Layout()
        {
            _container.Measure(new Size(ContentWidth, TileSet.TileHeight));
            _container.Arrange(new Rect(0, 0, ContentWidth, TileSet.TileHeight));
            _container.UpdateLayout();
        }

        private void RenderInto(TileSet set, int k)
        {
            try
            {
                _translate.Y = -k * TileSet.TileHeight;
                Layout();
                var rtbmp = new RenderTargetBitmap(ContentWidth, TileSet.TileHeight, 96, 96, PixelFormats.Pbgra32);
                rtbmp.Render(_container);
                var bytes = new byte[ContentWidth * TileSet.TileHeight * 4];
                rtbmp.CopyPixels(bytes, ContentWidth * 4, 0);
                set.Tiles[k] = bytes;
            }
            catch (Exception ex)
            {
                Log.Error("Tile render failed", ex);
            }
        }

        private static uint ToBgra(Color c) => (uint)(c.B | (c.G << 8) | (c.R << 16) | (0xFF << 24));
    }
}
