using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PromptShow.Core
{
    public enum PrompterAction
    {
        PlayPause,
        Forward,
        Reverse,
        SpeedUp,
        SpeedDown,
        Speed1, Speed2, Speed3, Speed4, Speed5, Speed6, Speed7, Speed8, Speed9,
        NudgeBack,
        NudgeForward,
        ScreenBack,
        ScreenForward,
        GoToStart,
        GoToEnd,
        PrevMarker,
        NextMarker,
        JumpToCursor,
        Blackout,
        ToggleLive,
        ExitLive,
        ToggleOutputs,
        ToggleVoice
    }

    /// <summary>A single key + modifiers, e.g. "Shift+A", "Space", "NumPad1".</summary>
    public readonly struct KeySpec : IEquatable<KeySpec>
    {
        public readonly Key Key;
        public readonly ModifierKeys Modifiers;

        public KeySpec(Key key, ModifierKeys mods) { Key = key; Modifiers = mods; }

        public bool IsValid => Key != Key.None;

        public bool Matches(Key key, ModifierKeys mods) => key == Key && mods == Modifiers;

        public static bool TryParse(string? text, out KeySpec spec)
        {
            spec = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return false;
            var mods = ModifierKeys.None;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                    case "shift": mods |= ModifierKeys.Shift; break;
                    case "alt": mods |= ModifierKeys.Alt; break;
                    default: return false;
                }
            }
            var last = parts[^1];
            if (last.Length == 1 && char.IsDigit(last[0])) last = "D" + last;
            if (!Enum.TryParse(last, true, out Key key) || key == Key.None) return false;
            spec = new KeySpec(key, mods);
            return true;
        }

        public override string ToString()
        {
            var s = "";
            if (Modifiers.HasFlag(ModifierKeys.Control)) s += "Ctrl+";
            if (Modifiers.HasFlag(ModifierKeys.Shift)) s += "Shift+";
            if (Modifiers.HasFlag(ModifierKeys.Alt)) s += "Alt+";
            return s + Key;
        }

        public string Friendly()
        {
            var s = "";
            if (Modifiers.HasFlag(ModifierKeys.Control)) s += "Ctrl + ";
            if (Modifiers.HasFlag(ModifierKeys.Shift)) s += "Shift + ";
            if (Modifiers.HasFlag(ModifierKeys.Alt)) s += "Alt + ";
            return s + KeyMap.FriendlyKey(Key);
        }

        public bool Equals(KeySpec o) => Key == o.Key && Modifiers == o.Modifiers;
        public override bool Equals(object? obj) => obj is KeySpec k && Equals(k);
        public override int GetHashCode() => HashCode.Combine(Key, Modifiers);
    }

    public static class KeyMap
    {
        public static Dictionary<string, string> Defaults() => new()
        {
            [nameof(PrompterAction.PlayPause)] = "Space",
            [nameof(PrompterAction.Forward)] = "Right",
            [nameof(PrompterAction.Reverse)] = "Left",
            [nameof(PrompterAction.SpeedUp)] = "Up|Add|OemPlus",
            [nameof(PrompterAction.SpeedDown)] = "Down|Subtract|OemMinus",
            [nameof(PrompterAction.Speed1)] = "D1|NumPad1",
            [nameof(PrompterAction.Speed2)] = "D2|NumPad2",
            [nameof(PrompterAction.Speed3)] = "D3|NumPad3",
            [nameof(PrompterAction.Speed4)] = "D4|NumPad4",
            [nameof(PrompterAction.Speed5)] = "D5|NumPad5",
            [nameof(PrompterAction.Speed6)] = "D6|NumPad6",
            [nameof(PrompterAction.Speed7)] = "D7|NumPad7",
            [nameof(PrompterAction.Speed8)] = "D8|NumPad8",
            [nameof(PrompterAction.Speed9)] = "D9|NumPad9",
            [nameof(PrompterAction.NudgeBack)] = "Ctrl+Up",
            [nameof(PrompterAction.NudgeForward)] = "Ctrl+Down",
            [nameof(PrompterAction.ScreenBack)] = "PageUp",
            [nameof(PrompterAction.ScreenForward)] = "PageDown",
            [nameof(PrompterAction.GoToStart)] = "Home",
            [nameof(PrompterAction.GoToEnd)] = "End",
            [nameof(PrompterAction.PrevMarker)] = "Shift+Left",
            [nameof(PrompterAction.NextMarker)] = "Shift+Right",
            [nameof(PrompterAction.JumpToCursor)] = "F6",
            [nameof(PrompterAction.Blackout)] = "B",
            [nameof(PrompterAction.ToggleLive)] = "F5",
            [nameof(PrompterAction.ExitLive)] = "Escape",
            [nameof(PrompterAction.ToggleOutputs)] = "F8",
            [nameof(PrompterAction.ToggleVoice)] = "F7",
        };

        public static string Label(PrompterAction a) => a switch
        {
            PrompterAction.PlayPause => Loc.L("Reproduzir / pausa", "Play / pause"),
            PrompterAction.Forward => Loc.L("Andar para a frente", "Scroll forward"),
            PrompterAction.Reverse => Loc.L("Andar para trás (marcha-atrás)", "Scroll back (reverse)"),
            PrompterAction.SpeedUp => Loc.L("Mais velocidade", "Faster"),
            PrompterAction.SpeedDown => Loc.L("Menos velocidade", "Slower"),
            PrompterAction.NudgeBack => Loc.L("Recuar uma linha", "One line back"),
            PrompterAction.NudgeForward => Loc.L("Avançar uma linha", "One line forward"),
            PrompterAction.ScreenBack => Loc.L("Recuar um ecrã", "One screen back"),
            PrompterAction.ScreenForward => Loc.L("Avançar um ecrã", "One screen forward"),
            PrompterAction.GoToStart => Loc.L("Ir para o início", "Go to the top"),
            PrompterAction.GoToEnd => Loc.L("Ir para o fim", "Go to the end"),
            PrompterAction.PrevMarker => Loc.L("Chave anterior", "Previous jump key"),
            PrompterAction.NextMarker => Loc.L("Chave seguinte", "Next jump key"),
            PrompterAction.JumpToCursor => Loc.L("Saltar para o cursor do editor", "Jump to the editor's cursor"),
            PrompterAction.Blackout => Loc.L("Ecrã negro (esconder texto)", "Blackout (hide the text)"),
            PrompterAction.ToggleLive => Loc.L("Entrar/sair do modo ao vivo", "Enter/leave live mode"),
            PrompterAction.ExitLive => Loc.L("Sair do modo ao vivo", "Leave live mode"),
            PrompterAction.ToggleOutputs => Loc.L("Ligar/desligar saídas", "Outputs on/off"),
            PrompterAction.ToggleVoice => Loc.L("Seguir a voz (ligar/desligar)", "Voice follow (on/off)"),
            >= PrompterAction.Speed1 and <= PrompterAction.Speed9 => Loc.L($"Velocidade {(int)a - (int)PrompterAction.Speed1 + 1}", $"Speed {(int)a - (int)PrompterAction.Speed1 + 1}"),
            _ => a.ToString()
        };

        /// <summary>Global actions work even while typing in the editor.</summary>
        public static bool IsGlobal(PrompterAction a) => a is PrompterAction.ToggleLive or PrompterAction.ToggleOutputs or PrompterAction.ToggleVoice;

        public static List<KeySpec> ParseList(string? text)
        {
            var list = new List<KeySpec>();
            if (string.IsNullOrWhiteSpace(text)) return list;
            foreach (var part in text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (KeySpec.TryParse(part, out var k)) list.Add(k);
            return list;
        }

        public static Dictionary<PrompterAction, List<KeySpec>> Build(Dictionary<string, string> map)
        {
            var d = new Dictionary<PrompterAction, List<KeySpec>>();
            foreach (PrompterAction a in Enum.GetValues(typeof(PrompterAction)))
                d[a] = map.TryGetValue(a.ToString(), out var s) ? ParseList(s) : new List<KeySpec>();
            return d;
        }

        public static Key RealKey(KeyEventArgs e) => e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key
        };

        public static bool IsModifierKey(Key k) => k is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.System or Key.None;

        public static string FriendlyKey(Key k)
        {
            if (k >= Key.D0 && k <= Key.D9) return ((int)k - (int)Key.D0).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Num " + ((int)k - (int)Key.NumPad0);
            return k switch
            {
                Key.Space => Loc.L("Espaço", "Space"),
                Key.Left => "←",
                Key.Right => "→",
                Key.Up => "↑",
                Key.Down => "↓",
                Key.PageUp => "PgUp",
                Key.PageDown => "PgDn",
                Key.Escape => "Esc",
                Key.Return => "Enter",
                Key.Add => "Num +",
                Key.Subtract => "Num −",
                Key.Multiply => "Num ×",
                Key.Divide => "Num ÷",
                Key.OemPlus => "+",
                Key.OemMinus => "−",
                Key.OemComma => ",",
                Key.OemPeriod => ".",
                Key.Home => "Home",
                Key.End => "End",
                _ => k.ToString()
            };
        }

        public static string FriendlyList(string? text) =>
            string.Join(Loc.L("  ou  ", "  or  "), ParseList(text).Select(k => k.Friendly()));
    }
}
