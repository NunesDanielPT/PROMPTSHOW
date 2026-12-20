using System.Collections.Generic;
using System.Windows.Input;

namespace PromptShow.Controllers
{
    public enum ShapeKind { Button, Round, Key, Ring, Jog, Stick }

    /// <summary>One control drawn on the device picture. Coordinates are in the device canvas.</summary>
    public sealed record ControlShape(string Id, string Name, double X, double Y, double W, double H, ShapeKind Kind, Key Key = Key.None);

    public sealed class DeviceLayout
    {
        public double Width { get; init; }
        public double Height { get; init; }
        /// <summary>Outline of the device body (WPF path geometry), or null for a plain panel.</summary>
        public string? Body { get; init; }
        public List<ControlShape> Shapes { get; } = new();
    }

    public static class DeviceLayouts
    {
        public static DeviceLayout For(DeviceKind d) => d switch
        {
            DeviceKind.ShuttlePro => ShuttlePro(),
            DeviceKind.ShuttleXpress => ShuttleXpress(),
            DeviceKind.Gamepad => Gamepad(),
            DeviceKind.Keyboard => Keyboard(),
            _ => new DeviceLayout { Width = 800, Height = 420 }
        };

        private static DeviceLayout ShuttlePro()
        {
            var l = new DeviceLayout
            {
                Width = 560, Height = 640,
                Body = "M 120,20 L 440,20 Q 530,20 540,120 L 555,470 Q 560,620 410,625 L 150,625 Q 0,620 5,470 L 20,120 Q 30,20 120,20 Z"
            };
            double[] row1 = { 118, 196, 274, 352 };
            for (int i = 0; i < 4; i++) l.Shapes.Add(new($"B{i + 1}", Loc.L($"Botão {i + 1}", $"Button {i + 1}"), row1[i], 60, 70, 42, ShapeKind.Button));
            double[] row2 = { 60, 145, 230, 315, 400 };
            for (int i = 0; i < 5; i++) l.Shapes.Add(new($"B{i + 5}", Loc.L($"Botão {i + 5}", $"Button {i + 5}"), row2[i], 122, 80, 42, ShapeKind.Button));
            l.Shapes.Add(new("Ring", Loc.L("Anel (shuttle)", "Shuttle ring"), 145, 215, 270, 270, ShapeKind.Ring));
            l.Shapes.Add(new("Jog", Loc.L("Roda (jog)", "Jog wheel"), 215, 285, 130, 130, ShapeKind.Jog));
            l.Shapes.Add(new("B10", Loc.L("Botão 10", "Button 10"), 30, 250, 92, 50, ShapeKind.Button));
            l.Shapes.Add(new("B11", Loc.L("Botão 11", "Button 11"), 30, 400, 92, 50, ShapeKind.Button));
            l.Shapes.Add(new("B12", Loc.L("Botão 12", "Button 12"), 438, 250, 92, 50, ShapeKind.Button));
            l.Shapes.Add(new("B13", Loc.L("Botão 13", "Button 13"), 438, 400, 92, 50, ShapeKind.Button));
            l.Shapes.Add(new("B14", Loc.L("Botão 14", "Button 14"), 120, 520, 150, 56, ShapeKind.Button));
            l.Shapes.Add(new("B15", Loc.L("Botão 15", "Button 15"), 290, 520, 150, 56, ShapeKind.Button));
            return l;
        }

        private static DeviceLayout ShuttleXpress()
        {
            var l = new DeviceLayout
            {
                Width = 480, Height = 500,
                Body = "M 240,15 C 410,15 470,120 470,250 C 470,400 380,490 240,490 C 100,490 10,400 10,250 C 10,120 70,15 240,15 Z"
            };
            (double x, double y)[] pos = { (50, 175), (105, 95), (195, 58), (285, 95), (340, 175) };
            for (int i = 0; i < 5; i++) l.Shapes.Add(new($"B{i + 1}", Loc.L($"Botão {i + 1}", $"Button {i + 1}"), pos[i].x, pos[i].y, 90, 48, ShapeKind.Button));
            l.Shapes.Add(new("Ring", Loc.L("Anel (shuttle)", "Shuttle ring"), 115, 220, 250, 250, ShapeKind.Ring));
            l.Shapes.Add(new("Jog", Loc.L("Roda (jog)", "Jog wheel"), 180, 285, 120, 120, ShapeKind.Jog));
            return l;
        }

        private static DeviceLayout Gamepad()
        {
            var l = new DeviceLayout
            {
                Width = 820, Height = 500,
                Body = "M 190,90 L 630,90 Q 760,90 800,260 Q 830,420 730,470 Q 650,500 590,400 L 550,340 L 270,340 L 230,400 Q 170,500 90,470 Q -10,420 20,260 Q 60,90 190,90 Z"
            };
            l.Shapes.Add(new("LB", "LB", 130, 30, 170, 46, ShapeKind.Button));
            l.Shapes.Add(new("RB", "RB", 520, 30, 170, 46, ShapeKind.Button));
            l.Shapes.Add(new("LS", Loc.L("Stick esquerdo (rodar o texto)", "Left stick (jog the text)"), 140, 150, 110, 110, ShapeKind.Stick));
            l.Shapes.Add(new("Up", Loc.L("Cruz ↑", "D-pad ↑"), 268, 255, 62, 50, ShapeKind.Button));
            l.Shapes.Add(new("Down", Loc.L("Cruz ↓", "D-pad ↓"), 268, 355, 62, 50, ShapeKind.Button));
            l.Shapes.Add(new("Left", Loc.L("Cruz ←", "D-pad ←"), 200, 305, 70, 50, ShapeKind.Button));
            l.Shapes.Add(new("Right", Loc.L("Cruz →", "D-pad →"), 328, 305, 70, 50, ShapeKind.Button));
            l.Shapes.Add(new("Back", "Back", 330, 170, 70, 40, ShapeKind.Button));
            l.Shapes.Add(new("Start", "Start", 420, 170, 70, 40, ShapeKind.Button));
            l.Shapes.Add(new("Y", "Y", 605, 120, 72, 72, ShapeKind.Round));
            l.Shapes.Add(new("X", "X", 530, 190, 72, 72, ShapeKind.Round));
            l.Shapes.Add(new("B", "B", 680, 190, 72, 72, ShapeKind.Round));
            l.Shapes.Add(new("A", "A", 605, 260, 72, 72, ShapeKind.Round));
            return l;
        }

        private static DeviceLayout Keyboard()
        {
            const double U = 58, G = 4;
            var l = new DeviceLayout { Width = 22.6 * U + 40, Height = 6.6 * U + 40 };
            double y = 20;

            void Row(double x, params (Key k, string label, double w)[] keys)
            {
                foreach (var (k, label, w) in keys)
                {
                    if (k != Key.None)
                        l.Shapes.Add(new ControlShape(k.ToString(), label, x, y, w * U - G, U - G, ShapeKind.Key, k));
                    x += w * U;
                }
            }

            (Key, string, double) K(Key k, string label, double w = 1) => (k, label, w);
            (Key, string, double) Gap(double w) => (Key.None, "", w);

            // function row
            Row(20, K(Key.Escape, "Esc"), Gap(1), K(Key.F1, "F1"), K(Key.F2, "F2"), K(Key.F3, "F3"), K(Key.F4, "F4"), Gap(0.5),
                K(Key.F5, "F5"), K(Key.F6, "F6"), K(Key.F7, "F7"), K(Key.F8, "F8"), Gap(0.5), K(Key.F9, "F9"), K(Key.F10, "F10"), K(Key.F11, "F11"), K(Key.F12, "F12"));
            y += U * 1.2;
            Row(20, K(Key.Oem5, "\\"), K(Key.D1, "1"), K(Key.D2, "2"), K(Key.D3, "3"), K(Key.D4, "4"), K(Key.D5, "5"), K(Key.D6, "6"), K(Key.D7, "7"),
                K(Key.D8, "8"), K(Key.D9, "9"), K(Key.D0, "0"), K(Key.OemMinus, "−"), K(Key.OemPlus, "+"), K(Key.Back, "⌫", 2),
                Gap(0.3), K(Key.Insert, "Ins"), K(Key.Home, "Home"), K(Key.PageUp, "PgUp"),
                Gap(0.3), K(Key.NumLock, "Num"), K(Key.Divide, "/"), K(Key.Multiply, "*"), K(Key.Subtract, "−"));
            y += U;
            Row(20, K(Key.Tab, "Tab", 1.5), K(Key.Q, "Q"), K(Key.W, "W"), K(Key.E, "E"), K(Key.R, "R"), K(Key.T, "T"), K(Key.Y, "Y"), K(Key.U, "U"),
                K(Key.I, "I"), K(Key.O, "O"), K(Key.P, "P"), K(Key.OemOpenBrackets, "["), K(Key.OemCloseBrackets, "]"), K(Key.Return, "Enter", 1.5),
                Gap(0.3), K(Key.Delete, "Del"), K(Key.End, "End"), K(Key.PageDown, "PgDn"),
                Gap(0.3), K(Key.NumPad7, "7"), K(Key.NumPad8, "8"), K(Key.NumPad9, "9"), K(Key.Add, "+"));
            y += U;
            Row(20, K(Key.CapsLock, "Caps", 1.75), K(Key.A, "A"), K(Key.S, "S"), K(Key.D, "D"), K(Key.F, "F"), K(Key.G, "G"), K(Key.H, "H"), K(Key.J, "J"),
                K(Key.K, "K"), K(Key.L, "L"), K(Key.Oem3, "Ç"), K(Key.Oem7, "º"), K(Key.Oem2, "~", 2.25),
                Gap(3.3), Gap(0.3), K(Key.NumPad4, "4"), K(Key.NumPad5, "5"), K(Key.NumPad6, "6"));
            y += U;
            Row(20, K(Key.LeftShift, "Shift", 2.25), K(Key.Z, "Z"), K(Key.X, "X"), K(Key.C, "C"), K(Key.V, "V"), K(Key.B, "B"), K(Key.N, "N"), K(Key.M, "M"),
                K(Key.OemComma, ","), K(Key.OemPeriod, "."), K(Key.OemQuestion, "-"), K(Key.RightShift, "Shift", 2.75),
                Gap(0.3), Gap(1), K(Key.Up, "↑"), Gap(1),
                Gap(0.3), K(Key.NumPad1, "1"), K(Key.NumPad2, "2"), K(Key.NumPad3, "3"));
            y += U;
            Row(20, K(Key.LeftCtrl, "Ctrl", 1.5), K(Key.LWin, "Win", 1.25), K(Key.LeftAlt, "Alt", 1.25), K(Key.Space, Loc.L("Espaço", "Space"), 6),
                K(Key.RightAlt, "AltGr", 1.25), K(Key.Apps, "Menu", 1.25), K(Key.RightCtrl, "Ctrl", 1.5),
                Gap(0.3), K(Key.Left, "←"), K(Key.Down, "↓"), K(Key.Right, "→"),
                Gap(0.3), K(Key.NumPad0, "0", 2), K(Key.Decimal, ","));
            return l;
        }
    }
}
