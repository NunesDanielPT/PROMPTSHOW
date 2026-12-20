using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HidSharp;
using NAudio.Midi;

namespace PromptShow.Controllers
{
    /// <summary>
    /// Contour ShuttlePro v2 / ShuttlePro / ShuttleXpress over plain HID (no Contour driver needed; works alongside it).
    /// Report (after the report-ID byte): [0] ring −7..7, [1] jog counter 0..255, [2] —, [3..4] buttons bitmask.
    /// Events are raised on the reader thread.
    /// </summary>
    public sealed class ShuttleDevice : IDisposable
    {
        private const int Vid = 0x0B33;
        private const int PidXpress = 0x0020, PidPro = 0x0010, PidPro2 = 0x0030;

        private Thread? _thread;
        private volatile bool _running;
        private HidStream? _stream;

        public event Action<DeviceKind, string>? ButtonDown;
        public event Action<DeviceKind, int>? Ring;
        public event Action<DeviceKind, int>? Jog;

        public DeviceKind? Connected { get; private set; }
        public string? ProductName { get; private set; }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Shuttle" };
            _thread.Start();
        }

        private void Loop()
        {
            while (_running)
            {
                try
                {
                    var dev = DeviceList.Local.GetHidDevices(Vid).FirstOrDefault(d => d.ProductID is PidPro2 or PidPro or PidXpress);
                    if (dev == null || !dev.TryOpen(out var stream))
                    {
                        Connected = null;
                        Thread.Sleep(2000);
                        continue;
                    }
                    var kind = dev.ProductID == PidXpress ? DeviceKind.ShuttleXpress : DeviceKind.ShuttlePro;
                    try { ProductName = dev.GetProductName(); } catch { ProductName = ControllerCatalog.DeviceName(kind); }
                    Connected = kind;
                    Log.Info($"Shuttle connected: {ProductName} (PID {dev.ProductID:X4})");
                    _stream = stream;
                    using (stream)
                    {
                        stream.ReadTimeout = 1000;
                        var buf = new byte[Math.Max(8, dev.GetMaxInputReportLength())];
                        int lastButtons = 0, lastRing = 0;
                        int? lastJog = null;
                        while (_running)
                        {
                            int n;
                            try { n = stream.Read(buf, 0, buf.Length); }
                            catch (TimeoutException) { continue; }
                            if (n < 6) continue;
                            int o = 1; // HidSharp keeps the report-ID byte first
                            int ring = (sbyte)buf[o];
                            int jog = buf[o + 1];
                            int buttons = buf[o + 3] | (buf[o + 4] << 8);

                            if (ring != lastRing) { lastRing = ring; Ring?.Invoke(kind, ring); }
                            if (lastJog.HasValue && jog != lastJog.Value)
                            {
                                int delta = (sbyte)(byte)(jog - lastJog.Value);
                                if (delta != 0) Jog?.Invoke(kind, delta);
                            }
                            lastJog = jog;

                            int pressed = buttons & ~lastButtons;
                            lastButtons = buttons;
                            if (pressed != 0)
                            {
                                for (int bit = 0; bit < 16; bit++)
                                {
                                    if ((pressed & (1 << bit)) == 0) continue;
                                    int number = kind == DeviceKind.ShuttleXpress ? bit - 3 : bit + 1;
                                    if (number >= 1) ButtonDown?.Invoke(kind, "B" + number);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // unplugged: look again
                }
                catch (Exception ex)
                {
                    Log.Error("Shuttle", ex);
                    Thread.Sleep(2000);
                }
                Connected = null;
                _stream = null;
                if (_running) Thread.Sleep(500);
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _stream?.Dispose(); } catch { }
        }
    }

    /// <summary>Any MIDI input: notes and CCs become controls "N36", "CC7" (CC counts as pressed when it crosses 64).</summary>
    public sealed class MidiDevice : IDisposable
    {
        private MidiIn? _in;
        private readonly Dictionary<int, int> _cc = new();

        public event Action<string>? ControlDown;
        public string? Name { get; private set; }
        public bool Connected => _in != null;

        public static List<string> Inputs()
        {
            var list = new List<string>();
            try
            {
                for (int i = 0; i < MidiIn.NumberOfDevices; i++) list.Add(MidiIn.DeviceInfo(i).ProductName);
            }
            catch { }
            return list;
        }

        public bool Open(string? name)
        {
            Close();
            if (string.IsNullOrWhiteSpace(name)) return false;
            try
            {
                for (int i = 0; i < MidiIn.NumberOfDevices; i++)
                {
                    if (MidiIn.DeviceInfo(i).ProductName != name) continue;
                    _in = new MidiIn(i);
                    _in.MessageReceived += OnMessage;
                    _in.Start();
                    Name = name;
                    return true;
                }
            }
            catch (Exception ex) { Log.Error("MIDI open", ex); Close(); }
            return false;
        }

        private void OnMessage(object? sender, MidiInMessageEventArgs e)
        {
            try
            {
                switch (e.MidiEvent)
                {
                    case NoteOnEvent n when n.Velocity > 0:
                        ControlDown?.Invoke("N" + n.NoteNumber);
                        break;
                    case ControlChangeEvent c:
                        {
                            int num = (int)c.Controller, val = c.ControllerValue;
                            _cc.TryGetValue(num, out var last);
                            _cc[num] = val;
                            if (val >= 64 && last < 64) ControlDown?.Invoke("CC" + num);
                            break;
                        }
                }
            }
            catch { }
        }

        public void Close()
        {
            try { _in?.Stop(); _in?.Dispose(); } catch { }
            _in = null;
            Name = null;
        }

        public void Dispose() => Close();

        public static string Describe(string control) =>
            control.StartsWith("CC") ? "CC " + control.Substring(2) : Loc.L("Nota ", "Note ") + control.TrimStart('N');
    }
}
