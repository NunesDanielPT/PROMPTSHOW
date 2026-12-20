using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Documents;
using PromptShow.Core;
using static PromptShow.Output.DeckLinkInterop;

namespace PromptShow.Output
{
    /// <summary>
    /// Blackmagic DeckLink / UltraStudio output (SDI/HDMI) with scheduled playback: the card sets the pace,
    /// every completed frame triggers the next one, so scrolling is perfectly regular.
    /// All DeckLink objects live on a dedicated MTA thread.
    /// </summary>
    public sealed unsafe class DeckLinkOutput : IOutputSink
    {
        private const int FrameCount = 5;
        private const int Preroll = 3;

        private readonly StripRenderer _renderer = new();
        private readonly ManualResetEventSlim _stop = new(false);
        private Thread? _thread;
        private double _position;
        private volatile bool _blackout, _mirrorH, _mirrorV;
        private string _status = Loc.L("a iniciar…", "starting…");
        private volatile bool _ok;
        private Mode _mode;

        public OutputConfig Config { get; private set; }
        public string Status => _status;
        public bool Ok => _ok;

        public DeckLinkOutput(AppSettings s, OutputConfig cfg)
        {
            Config = cfg;
            _mode = FindMode(cfg.DeckLinkMode);
            Apply(s, cfg);
            Start();
        }

        private void Start()
        {
            _stop.Reset();
            _thread = new Thread(Run) { IsBackground = true, Name = "DeckLink " + Config.DeckLinkDevice, Priority = ThreadPriority.AboveNormal };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public void Apply(AppSettings s, OutputConfig cfg)
        {
            bool restart = _thread != null && (cfg.DeckLinkDevice != Config.DeckLinkDevice || cfg.DeckLinkMode != Config.DeckLinkMode);
            Config = cfg;
            _mirrorH = cfg.MirrorHorizontal;
            _mirrorV = cfg.MirrorVertical;
            _mode = FindMode(cfg.DeckLinkMode);
            _renderer.Configure(s, _mode.Width, _mode.Height);
            if (restart)
            {
                StopThread();
                Start();
            }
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

        private IDeckLinkOutput? _out;
        private readonly IDeckLinkMutableVideoFrame?[] _frames = new IDeckLinkMutableVideoFrame?[FrameCount];
        private int _nextFrame;
        private long _nextTime;
        private long _late;
        private readonly object _gate = new();

        private void Run()
        {
            IDeckLinkIterator? it = null;
            IDeckLink? device = null;
            DeckLinkCallback? cb = null;
            try
            {
                it = CreateIterator();
                if (it == null)
                {
                    _status = Loc.L("Blackmagic Desktop Video não está instalado", "Blackmagic Desktop Video is not installed");
                    return;
                }

                int index = 0;
                while (it.Next(out var dl) == 0 && dl != null)
                {
                    dl.GetDisplayName(out var name);
                    bool match = string.IsNullOrEmpty(Config.DeckLinkDevice) ? index == 0 : string.Equals(name, Config.DeckLinkDevice, StringComparison.OrdinalIgnoreCase);
                    if (match && dl is IDeckLinkOutput) { device = dl; break; }
                    Marshal.ReleaseComObject(dl);
                    index++;
                }
                if (device == null)
                {
                    _status = Loc.L("placa não encontrada", "card not found") + (string.IsNullOrEmpty(Config.DeckLinkDevice) ? "" : $": {Config.DeckLinkDevice}");
                    return;
                }

                _out = (IDeckLinkOutput)device;
                var mode = _mode;
                int hr = _out.EnableVideoOutput(ModeValue(mode.Code), bmdVideoOutputFlagDefault);
                if (hr != 0)
                {
                    _status = Loc.L($"a placa não aceitou {mode.Label} (está a ser usada por outro programa?)", $"the card did not accept {mode.Label} (is another program using it?)");
                    return;
                }

                int rowBytes = mode.Width * 4;
                for (int i = 0; i < FrameCount; i++)
                {
                    if (_out.CreateVideoFrame(mode.Width, mode.Height, rowBytes, bmdFormat8BitBGRA, bmdFrameFlagDefault, out var f) != 0 || f == null)
                    {
                        _status = Loc.L("não foi possível criar imagens na placa", "could not create frames on the card");
                        return;
                    }
                    _frames[i] = f;
                }

                cb = new DeckLinkCallback(OnFrameCompleted);
                _out.SetScheduledFrameCompletionCallback(cb);
                _nextTime = 0;
                _nextFrame = 0;
                for (int i = 0; i < Preroll; i++) ScheduleNext();
                hr = _out.StartScheduledPlayback(0, mode.TimeScale, 1.0);
                if (hr != 0)
                {
                    _status = Loc.L("a reprodução na placa não arrancou", "playback on the card did not start");
                    return;
                }

                _status = Loc.L($"a emitir {mode.Label}", $"sending {mode.Label}");
                _ok = true;
                _stop.Wait();
            }
            catch (Exception ex)
            {
                _status = Loc.L("erro Blackmagic: ", "Blackmagic error: ") + ex.Message;
                Log.Error("DeckLink", ex);
            }
            finally
            {
                _ok = false;
                try
                {
                    if (_out != null)
                    {
                        _out.StopScheduledPlayback(0, out _, 0);
                        _out.SetScheduledFrameCompletionCallback(null);
                        _out.DisableVideoOutput();
                    }
                }
                catch { }
                lock (_gate)
                {
                    for (int i = 0; i < FrameCount; i++)
                    {
                        if (_frames[i] != null) { try { Marshal.ReleaseComObject(_frames[i]!); } catch { } _frames[i] = null; }
                    }
                    _out = null;
                }
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (it != null) try { Marshal.ReleaseComObject(it); } catch { }
                GC.KeepAlive(cb);
            }
        }

        internal void OnFrameCompleted(uint result)
        {
            // result: 0 completed, 1 displayed late, 2 dropped, 3 flushed
            if (result == 3 || _stop.IsSet) return;
            if (result is 1 or 2) Interlocked.Increment(ref _late);
            try { ScheduleNext(); }
            catch (Exception ex) { Log.Error("DeckLink schedule", ex); }
        }

        private void ScheduleNext()
        {
            lock (_gate)
            {
                var o = _out;
                var f = _frames[_nextFrame];
                if (o == null || f == null) return;
                _nextFrame = (_nextFrame + 1) % FrameCount;
                if (f.GetBytes(out var ptr) == 0 && ptr != IntPtr.Zero)
                {
                    int stride = f.GetRowBytes();
                    FrameComposer.Compose(_renderer, (byte*)ptr, _mode.Width, _mode.Height, stride,
                        Volatile.Read(ref _position), _mirrorH, _mirrorV, _blackout);
                }
                o.ScheduleVideoFrame(f, _nextTime, _mode.Duration, _mode.TimeScale);
                _nextTime += _mode.Duration;
            }
        }

        private void StopThread()
        {
            _stop.Set();
            try { _thread?.Join(2000); } catch { }
            _thread = null;
        }

        public void Dispose() => StopThread();
    }

    /// <summary>COM-visible callback the DeckLink driver calls after each frame has been shown.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class DeckLinkCallback : IDeckLinkVideoOutputCallback
    {
        private readonly Action<uint> _completed;
        public DeckLinkCallback(Action<uint> completed) => _completed = completed;
        public int ScheduledFrameCompleted(IntPtr completedFrame, uint result) { _completed(result); return 0; }
        public int ScheduledPlaybackHasStopped() => 0;
    }
}
