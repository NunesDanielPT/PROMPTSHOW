using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using PromptShow.Engine;
using PromptShow.Remote;

namespace PromptShow.Controllers
{
    /// <summary>
    /// Owns the hardware controllers (Shuttle, MIDI, gamepad) and routes them through the active templates.
    /// Everything that touches the prompter runs on the UI thread via <see cref="Tick"/>.
    /// </summary>
    public sealed class ControllerHub : IDisposable
    {
        private readonly Dispatcher _ui;
        private readonly ShuttleDevice _shuttle = new();
        private readonly MidiDevice _midi = new();
        private readonly Gamepad _gamepad = new();
        private readonly ConcurrentQueue<(DeviceKind dev, string control)> _presses = new();
        private readonly Dictionary<DeviceKind, ControllerTemplate> _active = new();

        private volatile int _ring;
        private int _ringKindRaw;
        private int _jogAccum;
        private bool _ringDriving;
        private double _ringSavedSpeed;
        private int _ringSavedDir = 1;

        /// <summary>While the Controllers window is open, presses only select/flash controls there.</summary>
        public bool Suspended { get; set; }

        /// <summary>Raised on the UI thread for every press of any controller (used by the Controllers window).</summary>
        public event Action<DeviceKind, string>? ControlPressed;
        public event Action<DeviceKind, int>? RingMoved;

        public ControllerHub(Dispatcher ui)
        {
            _ui = ui;
            _shuttle.ButtonDown += (k, c) => _presses.Enqueue((k, c));
            _shuttle.Ring += (k, v) => { _ring = v; _ringKindRaw = (int)k; };
            _shuttle.Jog += (k, d) => { System.Threading.Interlocked.Add(ref _jogAccum, d); _ringKindRaw = (int)k; };
            _midi.ControlDown += c => _presses.Enqueue((DeviceKind.Midi, c));
        }

        public bool ShuttleConnected => _shuttle.Connected != null;
        public DeviceKind? ShuttleKind => _shuttle.Connected;
        public bool MidiConnected => _midi.Connected;
        public string? MidiName => _midi.Name;
        public bool GamepadConnected => _gamepad.Connected;

        public bool IsConnected(DeviceKind d) => d switch
        {
            DeviceKind.Keyboard => true,
            DeviceKind.ShuttlePro or DeviceKind.ShuttleXpress => _shuttle.Connected == d,
            DeviceKind.Gamepad => _gamepad.Connected,
            DeviceKind.Midi => _midi.Connected,
            _ => false
        };

        public ControllerTemplate Active(DeviceKind d) => _active.TryGetValue(d, out var t) ? t : TemplateStore.BuiltIns(d)[0];

        /// <summary>Reload templates and (re)open devices after settings changed.</summary>
        public void Apply(AppSettings s)
        {
            foreach (DeviceKind d in Enum.GetValues(typeof(DeviceKind)))
            {
                try { _active[d] = TemplateStore.Active(d, s); }
                catch (Exception ex) { Log.Error("Template " + d, ex); _active[d] = TemplateStore.BuiltIns(d)[0]; }
            }
            if (s.ShuttleEnabled) _shuttle.Start();
            if (s.MidiEnabled)
            {
                if (_midi.Name != s.MidiInput) _midi.Open(s.MidiInput);
            }
            else _midi.Close();
        }

        /// <summary>Use a template (for the keyboard it also replaces the key map).</summary>
        public void Use(ControllerTemplate t, AppSettings s)
        {
            s.ActiveTemplates[t.Device.ToString()] = t.Name;
            _active[t.Device] = t;
            if (t.Device == DeviceKind.Keyboard && t.Keys != null) s.Keys = new Dictionary<string, string>(t.Keys);
        }

        /// <summary>Called every frame from the render loop.</summary>
        public void Tick(double dt, AppSettings s, PrompterEngine engine, Action<RemoteCommand, double> exec)
        {
            // gamepad (polled)
            if (s.GamepadEnabled)
            {
                try
                {
                    _gamepad.Poll(dt, (id, repeat) =>
                    {
                        if (!repeat) ControlPressed?.Invoke(DeviceKind.Gamepad, id);
                        if (Suspended) return false;
                        var b = Active(DeviceKind.Gamepad).Find(id);
                        if (b?.Cmd is not RemoteCommand c) return false;
                        exec(c, b.Arg);
                        return c is RemoteCommand.Faster or RemoteCommand.Slower or RemoteCommand.LineBack or RemoteCommand.LineForward;
                    }, v => { if (!Suspended) engine.Nudge(v * dt); });
                }
                catch (Exception ex) { Log.Error("Gamepad", ex); s.GamepadEnabled = false; }
            }

            // buttons from Shuttle / MIDI
            while (_presses.TryDequeue(out var p))
            {
                ControlPressed?.Invoke(p.dev, p.control);
                if (Suspended) continue;
                var b = Active(p.dev).Find(p.control);
                if (b?.Cmd is RemoteCommand c) exec(c, b.Arg);
            }

            var shuttleKind = (DeviceKind)_ringKindRaw;
            var st = Active(shuttleKind is DeviceKind.ShuttleXpress ? DeviceKind.ShuttleXpress : DeviceKind.ShuttlePro);

            // jog wheel
            int jog = System.Threading.Interlocked.Exchange(ref _jogAccum, 0);
            if (jog != 0)
            {
                ControlPressed?.Invoke(shuttleKind, "Jog");
                if (!Suspended)
                {
                    if (st.JogMode == "line") engine.Nudge(jog * s.LineStep * 0.5);
                    else if (st.JogMode == "speed") engine.TargetSpeed = Math.Clamp(engine.TargetSpeed + jog * s.FineStep, 0, 2000);
                }
            }

            // shuttle ring: hold to run, let go to stop (like vMix / an NLE)
            int ring = _ring;
            if (ring != 0 || _ringDriving)
            {
                if (ring != 0 && !_ringDriving) RingMoved?.Invoke(shuttleKind, ring);
                if (!Suspended && st.RingMode == "speed")
                {
                    if (ring != 0)
                    {
                        if (!_ringDriving)
                        {
                            _ringDriving = true;
                            _ringSavedSpeed = engine.TargetSpeed;
                            _ringSavedDir = engine.Direction;
                        }
                        double f = Math.Abs(ring) / 7.0;
                        engine.SetDirection(Math.Sign(ring));
                        engine.TargetSpeed = Math.Max(5, st.ShuttleMaxSpeed * Math.Pow(f, 1.6));
                        engine.IsPlaying = true;
                    }
                    else
                    {
                        _ringDriving = false;
                        engine.IsPlaying = false;
                        engine.TargetSpeed = _ringSavedSpeed;
                        engine.SetDirection(_ringSavedDir);
                    }
                }
                else if (ring == 0) _ringDriving = false;
            }
        }

        public void Dispose()
        {
            _shuttle.Dispose();
            _midi.Dispose();
        }
    }
}
