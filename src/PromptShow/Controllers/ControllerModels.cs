using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PromptShow.Remote;

namespace PromptShow.Controllers
{
    public enum DeviceKind { Keyboard, ShuttlePro, ShuttleXpress, Gamepad, Midi }

    /// <summary>One physical control → one action (any remote command, with an optional number).</summary>
    public sealed class ControlBinding
    {
        public string Control { get; set; } = "";
        public string Command { get; set; } = "";
        public double Arg { get; set; }

        [JsonIgnore]
        public RemoteCommand? Cmd => Enum.TryParse<RemoteCommand>(Command, out var c) ? c : null;
    }

    /// <summary>A saved mapping for one kind of controller. Built-in templates cannot be overwritten, only saved as new.</summary>
    public sealed class ControllerTemplate
    {
        public string Name { get; set; } = "";
        public DeviceKind Device { get; set; }
        public List<ControlBinding> Bindings { get; set; } = new();

        /// <summary>Keyboard templates: action → keys ("Space|NumPad0"), same format as Settings › Keys.</summary>
        public Dictionary<string, string>? Keys { get; set; }

        /// <summary>Shuttle ring: "speed" (variable speed + direction) or "none".</summary>
        public string RingMode { get; set; } = "speed";
        /// <summary>Jog wheel: "line" (line by line), "speed" (fine speed) or "none".</summary>
        public string JogMode { get; set; } = "line";
        public double ShuttleMaxSpeed { get; set; } = 400;

        /// <summary>MIDI: controls learned so far, in order (so the tiles keep their place).</summary>
        public List<string>? MidiControls { get; set; }

        [JsonIgnore] public bool BuiltIn { get; set; }

        [JsonIgnore]
        public string DisplayName => BuiltIn ? Name + Loc.L("  (predefinido)", "  (preset)") : Name;

        public ControlBinding? Find(string control) => Bindings.FirstOrDefault(b => b.Control == control);

        public void Set(string control, RemoteCommand? cmd, double arg)
        {
            Bindings.RemoveAll(b => b.Control == control);
            if (cmd != null) Bindings.Add(new ControlBinding { Control = control, Command = cmd.Value.ToString(), Arg = arg });
        }

        public ControllerTemplate Clone()
        {
            var json = JsonSerializer.Serialize(this, SettingsStore.JsonOptions);
            var c = JsonSerializer.Deserialize<ControllerTemplate>(json, SettingsStore.JsonOptions)!;
            c.BuiltIn = false;
            return c;
        }
    }

    public static class ControllerCatalog
    {
        public static string DeviceName(DeviceKind d) => d switch
        {
            DeviceKind.Keyboard => Loc.L("Teclado", "Keyboard"),
            DeviceKind.ShuttlePro => "ShuttlePro v2",
            DeviceKind.ShuttleXpress => "ShuttleXpress",
            DeviceKind.Gamepad => Loc.L("Comando Xbox", "Xbox controller"),
            DeviceKind.Midi => "MIDI",
            _ => d.ToString()
        };

        public static readonly RemoteCommand[] Commands =
        {
            RemoteCommand.PlayPause, RemoteCommand.Play, RemoteCommand.Pause, RemoteCommand.Forward, RemoteCommand.Reverse,
            RemoteCommand.Faster, RemoteCommand.Slower, RemoteCommand.SpeedPreset, RemoteCommand.SpeedSet,
            RemoteCommand.Start, RemoteCommand.End, RemoteCommand.LineBack, RemoteCommand.LineForward,
            RemoteCommand.ScreenBack, RemoteCommand.ScreenForward,
            RemoteCommand.Marker, RemoteCommand.MarkerPrev, RemoteCommand.MarkerNext, RemoteCommand.Cursor, RemoteCommand.Position,
            RemoteCommand.Blackout, RemoteCommand.BlackoutOn, RemoteCommand.BlackoutOff,
            RemoteCommand.Live, RemoteCommand.LiveOn, RemoteCommand.LiveOff,
            RemoteCommand.OutputsOn, RemoteCommand.OutputsOff,
            RemoteCommand.Voice, RemoteCommand.VoiceOn, RemoteCommand.VoiceOff,
        };

        public static string Label(RemoteCommand c) => c switch
        {
            RemoteCommand.PlayPause => Loc.L("Play / pausa", "Play / pause"),
            RemoteCommand.Play => "Play",
            RemoteCommand.Pause => Loc.L("Pausa", "Pause"),
            RemoteCommand.Forward => Loc.L("Andar para a frente", "Scroll forward"),
            RemoteCommand.Reverse => Loc.L("Andar para trás", "Scroll back"),
            RemoteCommand.Faster => Loc.L("Mais velocidade", "Faster"),
            RemoteCommand.Slower => Loc.L("Menos velocidade", "Slower"),
            RemoteCommand.SpeedPreset => Loc.L("Velocidade 1–9…", "Speed 1–9…"),
            RemoteCommand.SpeedSet => Loc.L("Velocidade exata (px/s)…", "Exact speed (px/s)…"),
            RemoteCommand.Start => Loc.L("Ir para o início", "Go to the top"),
            RemoteCommand.End => Loc.L("Ir para o fim", "Go to the end"),
            RemoteCommand.LineBack => Loc.L("Recuar uma linha", "One line back"),
            RemoteCommand.LineForward => Loc.L("Avançar uma linha", "One line forward"),
            RemoteCommand.ScreenBack => Loc.L("Recuar um ecrã", "One screen back"),
            RemoteCommand.ScreenForward => Loc.L("Avançar um ecrã", "One screen forward"),
            RemoteCommand.Marker => Loc.L("Saltar para a chave n.º…", "Jump to key no.…"),
            RemoteCommand.MarkerPrev => Loc.L("Chave anterior", "Previous jump key"),
            RemoteCommand.MarkerNext => Loc.L("Chave seguinte", "Next jump key"),
            RemoteCommand.Cursor => Loc.L("Saltar para o cursor", "Jump to the cursor"),
            RemoteCommand.Position => Loc.L("Ir para a posição (%)…", "Go to position (%)…"),
            RemoteCommand.Blackout => Loc.L("Ecrã negro (alternar)", "Blackout (toggle)"),
            RemoteCommand.BlackoutOn => Loc.L("Ecrã negro: ligar", "Blackout: on"),
            RemoteCommand.BlackoutOff => Loc.L("Ecrã negro: desligar", "Blackout: off"),
            RemoteCommand.Live => Loc.L("Ao vivo (alternar)", "Live (toggle)"),
            RemoteCommand.LiveOn => Loc.L("Ao vivo: entrar", "Live: enter"),
            RemoteCommand.LiveOff => Loc.L("Ao vivo: sair", "Live: leave"),
            RemoteCommand.OutputsOn => Loc.L("Saídas: ligar", "Outputs: on"),
            RemoteCommand.OutputsOff => Loc.L("Saídas: desligar", "Outputs: off"),
            RemoteCommand.Voice => Loc.L("Seguir a voz (alternar)", "Voice follow (toggle)"),
            RemoteCommand.VoiceOn => Loc.L("Seguir a voz: ligar", "Voice follow: on"),
            RemoteCommand.VoiceOff => Loc.L("Seguir a voz: desligar", "Voice follow: off"),
            _ => c.ToString()
        };

        /// <summary>Short text drawn on top of a button.</summary>
        public static string Short(RemoteCommand c, double arg) => c switch
        {
            RemoteCommand.PlayPause => Loc.L("Play/pausa", "Play/pause"),
            RemoteCommand.Play => "Play",
            RemoteCommand.Pause => Loc.L("Pausa", "Pause"),
            RemoteCommand.Forward => Loc.L("Frente ▶", "Fwd ▶"),
            RemoteCommand.Reverse => Loc.L("◀ Trás", "◀ Back"),
            RemoteCommand.Faster => Loc.L("+ Veloc.", "+ Speed"),
            RemoteCommand.Slower => Loc.L("− Veloc.", "− Speed"),
            RemoteCommand.SpeedPreset => Loc.L($"Vel. {arg:0}", $"Speed {arg:0}"),
            RemoteCommand.SpeedSet => $"{arg:0} px/s",
            RemoteCommand.Start => Loc.L("Início", "Top"),
            RemoteCommand.End => Loc.L("Fim", "End"),
            RemoteCommand.LineBack => Loc.L("Linha ▲", "Line ▲"),
            RemoteCommand.LineForward => Loc.L("Linha ▼", "Line ▼"),
            RemoteCommand.ScreenBack => Loc.L("Ecrã ▲", "Screen ▲"),
            RemoteCommand.ScreenForward => Loc.L("Ecrã ▼", "Screen ▼"),
            RemoteCommand.Marker => Loc.L($"Chave {arg:0}", $"Key {arg:0}"),
            RemoteCommand.MarkerPrev => Loc.L("⟨ Chave", "⟨ Key"),
            RemoteCommand.MarkerNext => Loc.L("Chave ⟩", "Key ⟩"),
            RemoteCommand.Cursor => Loc.L("Cursor", "Cursor"),
            RemoteCommand.Position => $"{arg:0} %",
            RemoteCommand.Blackout => Loc.L("Negro", "Black"),
            RemoteCommand.BlackoutOn => Loc.L("Negro ON", "Black ON"),
            RemoteCommand.BlackoutOff => Loc.L("Negro OFF", "Black OFF"),
            RemoteCommand.Live => Loc.L("Ao vivo", "Live"),
            RemoteCommand.LiveOn => Loc.L("Vivo ON", "Live ON"),
            RemoteCommand.LiveOff => Loc.L("Vivo OFF", "Live OFF"),
            RemoteCommand.OutputsOn => Loc.L("Saídas ON", "Out ON"),
            RemoteCommand.OutputsOff => Loc.L("Saídas OFF", "Out OFF"),
            RemoteCommand.Voice => Loc.L("Voz", "Voice"),
            RemoteCommand.VoiceOn => Loc.L("Voz ON", "Voice ON"),
            RemoteCommand.VoiceOff => Loc.L("Voz OFF", "Voice OFF"),
            _ => c.ToString()
        };

        /// <summary>Short text for a keyboard action on a keycap.</summary>
        public static string Short(PrompterAction a) => a switch
        {
            PrompterAction.PlayPause => Loc.L("Play/pausa", "Play/pause"),
            PrompterAction.Forward => Loc.L("Frente", "Fwd"),
            PrompterAction.Reverse => Loc.L("Trás", "Back"),
            PrompterAction.SpeedUp => "+ Vel",
            PrompterAction.SpeedDown => "− Vel",
            PrompterAction.NudgeBack => Loc.L("Linha▲", "Line▲"),
            PrompterAction.NudgeForward => Loc.L("Linha▼", "Line▼"),
            PrompterAction.ScreenBack => Loc.L("Ecrã▲", "Scr▲"),
            PrompterAction.ScreenForward => Loc.L("Ecrã▼", "Scr▼"),
            PrompterAction.GoToStart => Loc.L("Início", "Top"),
            PrompterAction.GoToEnd => Loc.L("Fim", "End"),
            PrompterAction.PrevMarker => Loc.L("⟨Chave", "⟨Key"),
            PrompterAction.NextMarker => Loc.L("Chave⟩", "Key⟩"),
            PrompterAction.JumpToCursor => "Cursor",
            PrompterAction.Blackout => Loc.L("Negro", "Black"),
            PrompterAction.ToggleLive => Loc.L("Vivo", "Live"),
            PrompterAction.ExitLive => Loc.L("Sair", "Leave"),
            PrompterAction.ToggleOutputs => Loc.L("Saídas", "Outs"),
            PrompterAction.ToggleVoice => Loc.L("Voz", "Voice"),
            >= PrompterAction.Speed1 and <= PrompterAction.Speed9 => Loc.L("Vel ", "Spd ") + ((int)a - (int)PrompterAction.Speed1 + 1),
            _ => a.ToString()
        };

        public static bool NeedsArg(RemoteCommand c) => RemoteCommandParser.NeedsArg(c);
    }

    /// <summary>Built-in templates + the user's own (JSON files in %APPDATA%\PromptShow\controllers\&lt;device&gt;).</summary>
    public static class TemplateStore
    {
        public static string Folder(DeviceKind d)
        {
            var f = Path.Combine(SettingsStore.Folder, "controllers", d.ToString());
            Directory.CreateDirectory(f);
            return f;
        }

        public static List<ControllerTemplate> All(DeviceKind d)
        {
            var list = BuiltIns(d);
            try
            {
                foreach (var file in Directory.GetFiles(Folder(d), "*.json").OrderBy(f => f))
                {
                    try
                    {
                        var t = JsonSerializer.Deserialize<ControllerTemplate>(File.ReadAllText(file), SettingsStore.JsonOptions);
                        if (t == null || t.Device != d || string.IsNullOrWhiteSpace(t.Name)) continue;
                        t.BuiltIn = false;
                        list.RemoveAll(x => !x.BuiltIn && x.Name == t.Name);
                        list.Add(t);
                    }
                    catch (Exception ex) { Log.Error("Template " + file, ex); }
                }
            }
            catch { }
            return list;
        }

        public static ControllerTemplate Active(DeviceKind d, AppSettings s)
        {
            var all = All(d);
            if (s.ActiveTemplates.TryGetValue(d.ToString(), out var name))
            {
                var t = all.FirstOrDefault(x => x.Name == name);
                if (t != null) return t;
            }
            return all[0];
        }

        private static string FileFor(ControllerTemplate t)
        {
            var safe = string.Concat(t.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
            if (safe.Length == 0) safe = "template";
            return Path.Combine(Folder(t.Device), safe + ".json");
        }

        public static void Save(ControllerTemplate t)
        {
            if (t.BuiltIn) throw new InvalidOperationException("Built-in templates are read-only.");
            FileUtil.WriteAllTextAtomic(FileFor(t), JsonSerializer.Serialize(t, SettingsStore.JsonOptions));
        }

        public static void Delete(ControllerTemplate t)
        {
            if (t.BuiltIn) return;
            var f = FileFor(t);
            if (File.Exists(f)) File.Delete(f);
        }

        public static void Export(ControllerTemplate t, string path) =>
            File.WriteAllText(path, JsonSerializer.Serialize(t, SettingsStore.JsonOptions));

        public static ControllerTemplate Import(string path)
        {
            var t = JsonSerializer.Deserialize<ControllerTemplate>(File.ReadAllText(path), SettingsStore.JsonOptions)
                    ?? throw new InvalidDataException("Empty template.");
            t.BuiltIn = false;
            return t;
        }

        // ------------------------------------------------------------------------- presets

        private static ControlBinding B(string control, RemoteCommand c, double arg = 0) =>
            new() { Control = control, Command = c.ToString(), Arg = arg };

        public static List<ControllerTemplate> BuiltIns(DeviceKind d)
        {
            var list = new List<ControllerTemplate>();
            switch (d)
            {
                case DeviceKind.Keyboard:
                    list.Add(new ControllerTemplate { Name = Loc.L("PROMPTSHOW (padrão)", "PROMPTSHOW (default)"), Device = d, Keys = KeyMap.Defaults() });
                    var one = KeyMap.Defaults();
                    one[nameof(PrompterAction.PlayPause)] = "Space|NumPad0";
                    one[nameof(PrompterAction.Reverse)] = "Left|NumPad4";
                    one[nameof(PrompterAction.Forward)] = "Right|NumPad6";
                    one[nameof(PrompterAction.SpeedUp)] = "Up|NumPad8|Add";
                    one[nameof(PrompterAction.SpeedDown)] = "Down|NumPad2|Subtract";
                    one[nameof(PrompterAction.PrevMarker)] = "Shift+Left|NumPad7";
                    one[nameof(PrompterAction.NextMarker)] = "Shift+Right|NumPad9";
                    one[nameof(PrompterAction.GoToStart)] = "Home|NumPad1";
                    one[nameof(PrompterAction.GoToEnd)] = "End|NumPad3";
                    one[nameof(PrompterAction.Blackout)] = "B|NumPad5";
                    one[nameof(PrompterAction.NudgeBack)] = "Ctrl+Up|Divide";
                    one[nameof(PrompterAction.NudgeForward)] = "Ctrl+Down|Multiply";
                    for (int i = 1; i <= 9; i++) one["Speed" + i] = "D" + i;
                    list.Add(new ControllerTemplate { Name = Loc.L("Teclado numérico (uma mão)", "Numpad (one hand)"), Device = d, Keys = one });
                    var clk = KeyMap.Defaults();
                    clk[nameof(PrompterAction.PlayPause)] = "Space|Next";
                    clk[nameof(PrompterAction.ScreenForward)] = "";
                    clk[nameof(PrompterAction.ScreenBack)] = "Prior";
                    clk[nameof(PrompterAction.Blackout)] = "B|OemPeriod";
                    clk[nameof(PrompterAction.ToggleLive)] = "F5|Shift+F5";
                    list.Add(new ControllerTemplate { Name = Loc.L("Clicker / pedal", "Clicker / pedal"), Device = d, Keys = clk });
                    break;

                case DeviceKind.ShuttlePro:
                    list.Add(new ControllerTemplate
                    {
                        Name = Loc.L("ShuttlePro v2 — teleponto", "ShuttlePro v2 — prompter"), Device = d,
                        Bindings =
                        {
                            B("B1", RemoteCommand.Start), B("B2", RemoteCommand.MarkerPrev), B("B3", RemoteCommand.MarkerNext), B("B4", RemoteCommand.End),
                            B("B5", RemoteCommand.SpeedPreset, 1), B("B6", RemoteCommand.SpeedPreset, 3), B("B7", RemoteCommand.SpeedPreset, 5),
                            B("B8", RemoteCommand.SpeedPreset, 7), B("B9", RemoteCommand.SpeedPreset, 9),
                            B("B10", RemoteCommand.PlayPause), B("B11", RemoteCommand.Blackout),
                            B("B12", RemoteCommand.Live), B("B13", RemoteCommand.Cursor),
                            B("B14", RemoteCommand.Reverse), B("B15", RemoteCommand.Forward),
                        }
                    });
                    list.Add(new ControllerTemplate
                    {
                        Name = Loc.L("ShuttlePro v2 — só chaves", "ShuttlePro v2 — jump keys"), Device = d,
                        Bindings =
                        {
                            B("B1", RemoteCommand.Marker, 1), B("B2", RemoteCommand.Marker, 2), B("B3", RemoteCommand.Marker, 3), B("B4", RemoteCommand.Marker, 4),
                            B("B5", RemoteCommand.Marker, 5), B("B6", RemoteCommand.Marker, 6), B("B7", RemoteCommand.Marker, 7), B("B8", RemoteCommand.Marker, 8), B("B9", RemoteCommand.Marker, 9),
                            B("B10", RemoteCommand.PlayPause), B("B11", RemoteCommand.Blackout), B("B12", RemoteCommand.MarkerPrev), B("B13", RemoteCommand.MarkerNext),
                            B("B14", RemoteCommand.Start), B("B15", RemoteCommand.End),
                        }
                    });
                    break;

                case DeviceKind.ShuttleXpress:
                    list.Add(new ControllerTemplate
                    {
                        Name = Loc.L("ShuttleXpress — teleponto", "ShuttleXpress — prompter"), Device = d,
                        Bindings =
                        {
                            B("B1", RemoteCommand.Start), B("B2", RemoteCommand.MarkerPrev), B("B3", RemoteCommand.PlayPause),
                            B("B4", RemoteCommand.MarkerNext), B("B5", RemoteCommand.Blackout),
                        }
                    });
                    break;

                case DeviceKind.Gamepad:
                    list.Add(new ControllerTemplate
                    {
                        Name = Loc.L("Xbox (padrão)", "Xbox (default)"), Device = d,
                        Bindings =
                        {
                            B("A", RemoteCommand.PlayPause), B("B", RemoteCommand.Blackout), B("X", RemoteCommand.MarkerPrev), B("Y", RemoteCommand.MarkerNext),
                            B("Left", RemoteCommand.Reverse), B("Right", RemoteCommand.Forward), B("Up", RemoteCommand.Faster), B("Down", RemoteCommand.Slower),
                            B("LB", RemoteCommand.ScreenBack), B("RB", RemoteCommand.ScreenForward), B("Start", RemoteCommand.Start), B("Back", RemoteCommand.Live),
                        }
                    });
                    break;

                case DeviceKind.Midi:
                    list.Add(new ControllerTemplate { Name = Loc.L("MIDI (vazio — aprender)", "MIDI (empty — learn)"), Device = d, MidiControls = new() });
                    break;
            }
            foreach (var t in list) t.BuiltIn = true;
            return list;
        }
    }
}
