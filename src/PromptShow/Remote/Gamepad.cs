using System;
using System.Runtime.InteropServices;

namespace PromptShow.Remote
{
    /// <summary>
    /// Xbox-style controller (XInput) polled from the render loop. What each button does comes from the
    /// active gamepad template (Controllers window); the left stick always jogs the text.
    /// </summary>
    public sealed class Gamepad
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct XInputGamepad
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint dwPacketNumber;
            public XInputGamepad Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState14(uint index, out XInputState state);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState910(uint index, out XInputState state);

        private const ushort DPAD_UP = 0x0001, DPAD_DOWN = 0x0002, DPAD_LEFT = 0x0004, DPAD_RIGHT = 0x0008,
            START = 0x0010, BACK = 0x0020, LB = 0x0100, RB = 0x0200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

        private ushort _last;
        private bool _available = true;
        private bool _use910;
        private int _missCounter;
        private double _repeat;

        public bool Connected { get; private set; }

        private static readonly (ushort mask, string id)[] Map =
        {
            (A, "A"), (B, "B"), (X, "X"), (Y, "Y"), (DPAD_LEFT, "Left"), (DPAD_RIGHT, "Right"), (DPAD_UP, "Up"), (DPAD_DOWN, "Down"),
            (LB, "LB"), (RB, "RB"), (START, "Start"), (BACK, "Back"),
        };

        /// <summary>
        /// Called every frame. <paramref name="pressed"/> gets the control id ("A", "Up", "LB"…) on press and returns
        /// true when it may auto-repeat while held (speed up/down). <paramref name="jog"/> gets px/s from the left stick.
        /// </summary>
        public void Poll(double dt, Func<string, bool, bool> pressed, Action<double> jog)
        {
            if (!_available) return;
            // when nothing is plugged in, only look every ~1 s
            if (!Connected && ++_missCounter % 60 != 0) return;

            XInputState st;
            uint r;
            try
            {
                r = _use910 ? XInputGetState910(0, out st) : XInputGetState14(0, out st);
            }
            catch (DllNotFoundException)
            {
                if (!_use910) { _use910 = true; return; }
                _available = false;
                return;
            }
            catch (EntryPointNotFoundException) { _available = false; return; }

            if (r != 0) { Connected = false; _last = 0; return; }
            Connected = true;

            ushort b = st.Gamepad.wButtons;
            ushort down = (ushort)(b & ~_last);
            _last = b;

            foreach (var (mask, id) in Map)
            {
                if ((down & mask) == 0) continue;
                if (pressed(id, false)) { _held = id; _heldMask = mask; _repeat = 0.45; }
            }

            // auto-repeat for repeatable actions while held
            if (_held != null)
            {
                if ((b & _heldMask) == 0) _held = null;
                else
                {
                    _repeat -= dt;
                    if (_repeat <= 0) { pressed(_held, true); _repeat = 0.08; }
                }
            }

            // analog jog on the left stick (dead zone 25 %)
            double y = st.Gamepad.sThumbLY / 32767.0;
            if (Math.Abs(y) > 0.25)
            {
                double v = (Math.Abs(y) - 0.25) / 0.75;
                jog(-Math.Sign(y) * v * v * 900);
            }
        }

        private string? _held;
        private ushort _heldMask;
    }
}
