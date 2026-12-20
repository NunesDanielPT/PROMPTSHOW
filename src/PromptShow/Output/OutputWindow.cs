using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using PromptShow.Core;
using PromptShow.Engine;

namespace PromptShow.Output
{
    /// <summary>Full-screen (or windowed) output showing the master surface via a VisualBrush, with mirror/rotation/safe area.</summary>
    public sealed class OutputWindow : Window
    {
        private readonly Grid _root = new() { Background = Brushes.Black };
        private readonly Border _frame = new();
        private readonly Grid _rotator = new();
        private readonly Rectangle _picture = new();
        private readonly VisualBrush _brush;
        private OutputConfig _cfg;
        private System.Drawing.Rectangle? _screenBounds;

        public event Action<KeyEventArgs>? KeyForward;

        public OutputWindow(PrompterSurface surface, OutputConfig cfg)
        {
            _cfg = cfg;
            Title = "PROMPTSHOW — " + cfg.Name;
            Background = Brushes.Black;
            ShowActivated = false;
            UseLayoutRounding = false;

            try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/promptshow.ico")); } catch { }

            _brush = new VisualBrush(surface)
            {
                Stretch = Stretch.Uniform,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, surface.PageWidth, surface.PageHeight),
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            RenderOptions.SetCachingHint(_brush, CachingHint.Unspecified);

            _picture.Fill = _brush;
            _picture.RenderTransformOrigin = new Point(0.5, 0.5);
            _rotator.Children.Add(_picture);
            _frame.Child = _rotator;
            _root.Children.Add(_frame);
            Content = _root;

            SizeChanged += (_, _) => UpdateArea();
            PreviewKeyDown += (_, e) => KeyForward?.Invoke(e);
            SourceInitialized += (_, _) => PlaceOnScreen();
            Loaded += (_, _) => PlaceOnScreen();
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(PlaceOnScreen));

            ApplyConfig(cfg, surface);
        }

        public void ApplyConfig(OutputConfig cfg, PrompterSurface surface)
        {
            _cfg = cfg;
            _brush.Viewbox = new Rect(0, 0, surface.PageWidth, surface.PageHeight);

            bool fullscreen = cfg.Kind == OutputKind.Screen;
            WindowStyle = fullscreen ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            ResizeMode = fullscreen ? ResizeMode.NoResize : ResizeMode.CanResize;
            ShowInTaskbar = !fullscreen;
            Topmost = fullscreen && cfg.Topmost;
            Cursor = fullscreen ? Cursors.None : Cursors.Arrow;
            if (!fullscreen && Width is double.NaN or 0) { Width = 960; Height = 540; }

            _picture.RenderTransform = new ScaleTransform(cfg.MirrorHorizontal ? -1 : 1, cfg.MirrorVertical ? -1 : 1);
            _rotator.LayoutTransform = new RotateTransform(cfg.Rotation);

            _screenBounds = null;
            if (fullscreen)
            {
                foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                    if (string.Equals(sc.DeviceName, cfg.ScreenDevice, StringComparison.OrdinalIgnoreCase))
                        _screenBounds = sc.Bounds;
            }
            UpdateArea();
            if (IsLoaded) PlaceOnScreen();
        }

        /// <summary>True when the configured screen exists (fullscreen outputs only).</summary>
        public bool ScreenFound => _cfg.Kind != OutputKind.Screen || _screenBounds != null;

        private void UpdateArea()
        {
            double w = _root.ActualWidth, h = _root.ActualHeight;
            if (w <= 0 || h <= 0) return;
            _frame.Margin = new Thickness(w * _cfg.AreaLeft / 100, h * _cfg.AreaTop / 100, w * _cfg.AreaRight / 100, h * _cfg.AreaBottom / 100);
        }

        private void PlaceOnScreen()
        {
            if (_cfg.Kind != OutputKind.Screen || _screenBounds == null) return;
            PlaceWindow(this, _screenBounds.Value, _cfg.Topmost);
        }

        /// <summary>Places a window exactly over a monitor, in physical pixels (DPI-safe).</summary>
        public static void PlaceWindow(Window w, System.Drawing.Rectangle b, bool topmost)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            SetWindowPos(hwnd, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, b.X, b.Y, b.Width, b.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new(-2);
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    }
}
