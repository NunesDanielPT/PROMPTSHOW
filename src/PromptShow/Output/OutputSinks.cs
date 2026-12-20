using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Documents;
using System.Windows.Input;
using PromptShow.Core;
using PromptShow.Engine;

namespace PromptShow.Output
{
    public interface IOutputSink : IDisposable
    {
        OutputConfig Config { get; }
        string Status { get; }
        bool Ok { get; }
        void Apply(AppSettings s, OutputConfig cfg);
        void SetDocument(Func<FlowDocument> cloneFactory, AppSettings s, double position);
        void Tick(double position, int direction, bool blackout);
    }

    public sealed class ScreenOutput : IOutputSink
    {
        private readonly OutputWindow _window;
        private readonly PrompterSurface _surface;

        public OutputConfig Config { get; private set; }
        public string Status => !_window.ScreenFound ? Loc.L("ecrã não encontrado", "screen not found") : Loc.L("ativo", "active");
        public bool Ok => _window.ScreenFound;

        public ScreenOutput(PrompterSurface surface, OutputConfig cfg, Action<KeyEventArgs> keyHandler)
        {
            _surface = surface;
            Config = cfg;
            _window = new OutputWindow(surface, cfg);
            _window.KeyForward += keyHandler;
            if (cfg.Kind == OutputKind.Screen && !_window.ScreenFound)
            {
                // never leave the operator blind: fall back to a movable window
                var fallback = cfg.Clone();
                fallback.Kind = OutputKind.Window;
                _window.ApplyConfig(fallback, surface);
            }
            _window.Show();
        }

        public void Apply(AppSettings s, OutputConfig cfg)
        {
            Config = cfg;
            _window.ApplyConfig(cfg, _surface);
        }

        public void SetDocument(Func<FlowDocument> cloneFactory, AppSettings s, double position) { }
        public void Tick(double position, int direction, bool blackout) { }

        public void Dispose()
        {
            try { _window.Close(); } catch { }
        }
    }

    /// <summary>NDI source. Rendering on the UI thread (tiles), frame assembly + sending on a dedicated thread.</summary>
    public sealed unsafe class NdiOutput : IOutputSink
    {
        private readonly StripRenderer _renderer = new();
        private Thread? _thread;
        private volatile bool _running;
        private double _position;
        private volatile bool _blackout;
        private volatile bool _mirrorH, _mirrorV;
        private volatile int _width, _height, _fps;
        private string _status = Loc.L("a iniciar…", "starting…");
        private volatile bool _ok;
        private volatile bool _reconfigure;

        public OutputConfig Config { get; private set; }
        public string Status => _status;
        public bool Ok => _ok;

        public NdiOutput(AppSettings s, OutputConfig cfg)
        {
            Config = cfg;
            Apply(s, cfg);
            if (!NdiInterop.EnsureLoaded())
            {
                _status = NdiInterop.LoadError ?? Loc.L("NDI indisponível", "NDI unavailable");
                return;
            }
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "NDI " + cfg.NdiName, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        public void Apply(AppSettings s, OutputConfig cfg)
        {
            bool nameChanged = Config.NdiName != cfg.NdiName;
            Config = cfg;
            _width = cfg.Width;
            _height = cfg.Height;
            _fps = cfg.Fps;
            _mirrorH = cfg.MirrorHorizontal;
            _mirrorV = cfg.MirrorVertical;
            _renderer.Configure(s, cfg.Width, cfg.Height);
            if (nameChanged) _reconfigure = true;
        }

        public void SetDocument(Func<FlowDocument> cloneFactory, AppSettings s, double position)
        {
            _renderer.SetDocument(cloneFactory(), s.ShowMarkersOnOutput, position);
        }

        public void Tick(double position, int direction, bool blackout)
        {
            Volatile.Write(ref _position, position);
            _blackout = blackout;
            _renderer.Service(position, direction);
        }

        private void Run()
        {
            IntPtr sender = IntPtr.Zero, namePtr = IntPtr.Zero;
            byte* buffer = null;
            int bufW = 0, bufH = 0;
            try
            {
                while (_running)
                {
                    if (sender == IntPtr.Zero || _reconfigure)
                    {
                        _reconfigure = false;
                        if (sender != IntPtr.Zero) { NdiInterop.Destroy(sender); sender = IntPtr.Zero; }
                        if (namePtr != IntPtr.Zero) { Marshal.FreeCoTaskMem(namePtr); namePtr = IntPtr.Zero; }
                        sender = NdiInterop.CreateSender(Config.NdiName, out namePtr);
                        if (sender == IntPtr.Zero)
                        {
                            _status = Loc.L("não foi possível criar a fonte NDI", "could not create the NDI source");
                            _ok = false;
                            Thread.Sleep(1000);
                            continue;
                        }
                        _status = Loc.L($"a emitir \"{Config.NdiName}\"", $"sending \"{Config.NdiName}\"");
                        _ok = true;
                    }

                    int w = _width, h = _height;
                    if (buffer == null || w != bufW || h != bufH)
                    {
                        if (buffer != null) NativeMemory.Free(buffer);
                        buffer = (byte*)NativeMemory.Alloc((nuint)(w * h * 4));
                        bufW = w; bufH = h;
                    }

                    FrameComposer.Compose(_renderer, buffer, w, h, w * 4, Volatile.Read(ref _position), _mirrorH, _mirrorV, _blackout);

                    var frame = new NdiInterop.VideoFrameV2
                    {
                        xres = w,
                        yres = h,
                        FourCC = NdiInterop.FourCC_BGRA,
                        frame_rate_N = _fps * 1000,
                        frame_rate_D = 1000,
                        picture_aspect_ratio = (float)w / h,
                        frame_format_type = NdiInterop.FrameFormatProgressive,
                        timecode = NdiInterop.TimecodeSynthesize,
                        p_data = (IntPtr)buffer,
                        line_stride_in_bytes = w * 4,
                        p_metadata = IntPtr.Zero,
                        timestamp = 0
                    };
                    NdiInterop.SendVideo(sender, &frame); // clocked: blocks to keep the frame rate
                }
            }
            catch (Exception ex)
            {
                _status = Loc.L("erro NDI: ", "NDI error: ") + ex.Message;
                _ok = false;
                Log.Error("NDI thread", ex);
            }
            finally
            {
                if (sender != IntPtr.Zero) NdiInterop.Destroy(sender);
                if (namePtr != IntPtr.Zero) Marshal.FreeCoTaskMem(namePtr);
                if (buffer != null) NativeMemory.Free(buffer);
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _thread?.Join(1500); } catch { }
        }
    }

    /// <summary>Assembles one output frame from the pre-rendered strip tiles (any thread). BGRA, top-down.</summary>
    public static unsafe class FrameComposer
    {
        public static void Compose(StripRenderer r, byte* dst, int w, int h, int stride, double position, bool mh, bool mv, bool blackout)
        {
            var set = r.Current;
            int cw = Math.Min(set.Width > 0 ? set.Width : r.ContentWidth, w);
            int ch = Math.Min(r.ContentHeight, h);
            int x0 = (w - cw) / 2, y0 = (h - ch) / 2;
            uint black = 0xFF000000, bg = r.BackgroundBgra;
            int top = r.TopRow(position);
            int lastRequested = -1;

            for (int y = 0; y < h; y++)
            {
                uint* row = (uint*)(dst + (long)y * stride);
                if (y < y0 || y >= y0 + ch)
                {
                    new Span<uint>(row, w).Fill(black);
                    continue;
                }
                if (x0 > 0) new Span<uint>(row, x0).Fill(black);
                if (x0 + cw < w) new Span<uint>(row + x0 + cw, w - x0 - cw).Fill(black);

                uint* drow = row + x0;
                int cr = y - y0;
                int srcRow = mv ? ch - 1 - cr : cr;
                int docRow = top + srcRow;

                if (blackout || docRow < 0 || docRow >= set.DocRows || set.Width != cw)
                {
                    new Span<uint>(drow, cw).Fill(bg);
                    continue;
                }
                int tile = docRow / TileSet.TileHeight;
                if (!set.Tiles.TryGetValue(tile, out var bytes))
                {
                    new Span<uint>(drow, cw).Fill(bg);
                    if (tile != lastRequested) { r.Request(tile); lastRequested = tile; }
                    continue;
                }
                fixed (byte* tp = bytes)
                {
                    uint* srow = (uint*)tp + (long)(docRow % TileSet.TileHeight) * cw;
                    if (!mh) Buffer.MemoryCopy(srow, drow, (long)cw * 4, (long)cw * 4);
                    else for (int x = 0; x < cw; x++) drow[x] = srow[cw - 1 - x];
                }
            }

            // reading line + arrow (drawn in un-mirrored page coordinates, then mapped)
            int readRow = r.ReadingRow;
            uint accent = r.AccentBgra;
            if (r.ShowLine)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    int cy = readRow + dy;
                    if (cy < 0 || cy >= ch) continue;
                    int yy = y0 + (mv ? ch - 1 - cy : cy);
                    uint* row = (uint*)(dst + (long)yy * stride) + x0;
                    for (int x = 0; x < cw; x++) row[x] = Blend(row[x], accent, 90);
                }
            }
            if (r.ShowArrow)
            {
                int ah = Math.Max(10, (int)(ch * 0.03));
                int ax = Math.Max(4, (int)(cw * 0.02));
                for (int dy = -ah; dy <= ah; dy++)
                {
                    int cy = readRow + dy;
                    if (cy < 0 || cy >= ch) continue;
                    int len = (int)((ah - Math.Abs(dy)) * 1.3);
                    int yy = y0 + (mv ? ch - 1 - cy : cy);
                    uint* row = (uint*)(dst + (long)yy * stride) + x0;
                    for (int dx = 0; dx <= len; dx++)
                    {
                        int cx = ax + dx;
                        if (cx >= cw) break;
                        row[mh ? cw - 1 - cx : cx] = accent;
                    }
                }
            }
        }

        private static uint Blend(uint dst, uint src, int alpha)
        {
            int ia = 255 - alpha;
            uint b = (uint)((((src & 0xFF) * alpha) + ((dst & 0xFF) * ia)) / 255);
            uint g = (uint)(((((src >> 8) & 0xFF) * alpha) + (((dst >> 8) & 0xFF) * ia)) / 255);
            uint rr = (uint)(((((src >> 16) & 0xFF) * alpha) + (((dst >> 16) & 0xFF) * ia)) / 255);
            return 0xFF000000 | (rr << 16) | (g << 8) | b;
        }

    }
}
