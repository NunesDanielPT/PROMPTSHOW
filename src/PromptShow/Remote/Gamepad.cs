using System;
using System.Runtime.InteropServices;

namespace PromptShow.Remote
{
    /// <summary>
    /// Xbox-style controller (XInput) polled from the render loop. Mapping:
    ///   A play/pause · B ecrã negro · X chave anterior · Y chave seguinte
    ///   D-pad ← trás · → frente · ↑ mais depressa · ↓ mais devagar
    ///   LB/RB recuar/avançar um ecrã · Start início · Back ao vivo
    ///   Stick esquerdo (vertical) = rodar o texto à mão (jog)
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

        /// <summary>Called every frame. <paramref name="send"/> runs a remote command; <paramref name="jog"/> gets px/s from the stick.</summary>
        public void Poll(double dt, Action<RemoteCommand, double> send, Action<double> jog)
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
            ushort pressed = (ushort)(b & ~_last);
            _last = b;

            if ((pressed & A) != 0) send(RemoteCommand.PlayPause, 0);
            if ((pressed & B) != 0) send(RemoteCommand.Blackout, 0);
            if ((pressed & X) != 0) send(RemoteCommand.MarkerPrev, 0);
            if ((pressed & Y) != 0) send(RemoteCommand.MarkerNext, 0);
            if ((pressed & DPAD_LEFT) != 0) send(RemoteCommand.Reverse, 0);
            if ((pressed & DPAD_RIGHT) != 0) send(RemoteCommand.Forward, 0);
            if ((pressed & LB) != 0) send(RemoteCommand.ScreenBack, 0);
            if ((pressed & RB) != 0) send(RemoteCommand.ScreenForward, 0);
            if ((pressed & START) != 0) send(RemoteCommand.Start, 0);
            if ((pressed & BACK) != 0) send(RemoteCommand.Live, 0);

            // speed up/down with auto-repeat while held
            bool up = (b & DPAD_UP) != 0, down = (b & DPAD_DOWN) != 0;
            if ((pressed & DPAD_UP) != 0) { send(RemoteCommand.Faster, 0); _repeat = 0.45; }
            else if ((pressed & DPAD_DOWN) != 0) { send(RemoteCommand.Slower, 0); _repeat = 0.45; }
            else if (up || down)
            {
                _repeat -= dt;
                if (_repeat <= 0) { send(up ? RemoteCommand.Faster : RemoteCommand.Slower, 0); _repeat = 0.08; }
            }

            // analog jog on the left stick (dead zone 25 %)
            double y = st.Gamepad.sThumbLY / 32767.0;
            if (Math.Abs(y) > 0.25)
            {
                double v = (Math.Abs(y) - 0.25) / 0.75;
                jog(-Math.Sign(y) * v * v * 900);
            }
        }
    }
}
