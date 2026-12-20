using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PromptShow.Core
{
    public enum OutputKind { Screen, Window, Ndi, DeckLink }

    /// <summary>One prompter output (HDMI screen, test window, NDI source).</summary>
    public sealed class OutputConfig
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "Saída";
        public OutputKind Kind { get; set; } = OutputKind.Screen;
        public bool Enabled { get; set; } = true;

        // Screen
        public string ScreenDevice { get; set; } = "";
        public bool Topmost { get; set; } = true;

        // Picture
        public bool MirrorHorizontal { get; set; }
        public bool MirrorVertical { get; set; }
        public int Rotation { get; set; }
        public double AreaLeft { get; set; }
        public double AreaTop { get; set; }
        public double AreaRight { get; set; }
        public double AreaBottom { get; set; }

        // NDI
        public string NdiName { get; set; } = "PROMPTSHOW";
        public int Width { get; set; } = 1920;
        public int Height { get; set; } = 1080;
        public int Fps { get; set; } = 30;

        // Blackmagic DeckLink
        public string DeckLinkDevice { get; set; } = "";
        public string DeckLinkMode { get; set; } = "Hp50";

        [JsonIgnore]
        public string KindLabel => Kind switch
        {
            OutputKind.Screen => Loc.L("Ecrã / HDMI", "Screen / HDMI"),
            OutputKind.Window => Loc.L("Janela", "Window"),
            OutputKind.Ndi => "NDI",
            OutputKind.DeckLink => "Blackmagic (SDI/HDMI)",
            _ => Kind.ToString()
        };

        [JsonIgnore]
        public string ListLabel => (Enabled ? "" : Loc.L("(desligada) ", "(off) ")) + Name + "  ·  " + KindLabel;

        public OutputConfig Clone() => (OutputConfig)MemberwiseClone();
    }

    public sealed class AppSettings
    {
        // ---------- Geral ----------
        public int AutosaveSeconds { get; set; } = 30;
        public bool ConfirmExit { get; set; } = true;
        public bool PasteAdaptColors { get; set; } = true;
        public bool PasteNormalizeSize { get; set; } = true;
        public string DefaultFontFamily { get; set; } = "Segoe UI";
        public double DefaultFontSize { get; set; } = 64;
        public int WordsPerMinute { get; set; } = 150;
        public bool EditorFitToPage { get; set; } = true;
        public string LastFolder { get; set; } = "";
        public string Language { get; set; } = Loc.DefaultLanguage;
        public bool CheckUpdatesOnStart { get; set; } = true;

        // ---------- Controlo remoto ----------
        public bool RemoteEnabled { get; set; } = true;
        public int HttpPort { get; set; } = 8095;
        public int OscPort { get; set; } = 9095;
        public bool GamepadEnabled { get; set; } = true;

        // ---------- Controladores (ShuttlePro, MIDI, templates) ----------
        public bool ShuttleEnabled { get; set; } = true;
        public bool MidiEnabled { get; set; }
        public string MidiInput { get; set; } = "";
        /// <summary>Device kind → name of the template in use.</summary>
        public Dictionary<string, string> ActiveTemplates { get; set; } = new();

        // ---------- Voz ----------
        public bool VoiceEnabled { get; set; }
        public string VoiceLanguage { get; set; } = "pt";
        public int VoiceDevice { get; set; }
        public double VoiceSmoothing { get; set; } = 3.5;

        // ---------- Introdução ----------
        public bool IntroSeen { get; set; }
        public string SkippedUpdate { get; set; } = "";

        // ---------- Reprodução ----------
        public List<double> SpeedPresets { get; set; } = new() { 15, 30, 50, 75, 100, 135, 175, 225, 300 };
        public int DefaultPreset { get; set; } = 4;
        public double FineStep { get; set; } = 5;
        public double Acceleration { get; set; } = 500;
        public double LineStep { get; set; } = 70;
        public int CountdownSeconds { get; set; } = 3;
        public bool StopAtEnd { get; set; } = true;

        // ---------- Página / aparência ----------
        public string Aspect { get; set; } = "16:9";
        public double CustomAspectW { get; set; } = 16;
        public double CustomAspectH { get; set; } = 9;
        public double MarginPercent { get; set; } = 8;
        public double TextScale { get; set; } = 1.0;
        public string BackgroundColor { get; set; } = "#000000";
        public bool ShowMarkersOnOutput { get; set; }
        public double ReadingLinePercent { get; set; } = 30;
        public bool ShowReadingLine { get; set; } = true;
        public bool ShowReadingArrow { get; set; } = true;
        public string ReadingLineColor { get; set; } = "#FFB020";

        // ---------- Saídas ----------
        public List<OutputConfig> Outputs { get; set; } = new()
        {
            new OutputConfig { Name = Loc.DefaultLanguage == "en" ? "Prompter (mirrored)" : "Teleponto (espelho)", Kind = OutputKind.Screen, MirrorHorizontal = true }
        };

        // ---------- Teclas ----------
        public Dictionary<string, string> Keys { get; set; } = KeyMap.Defaults();

        // ---------- Derived ----------
        [JsonIgnore] public double PageWidth => PageSize().w;
        [JsonIgnore] public double PageHeight => PageSize().h;

        private (double w, double h) PageSize()
        {
            double aw = 16, ah = 9;
            switch (Aspect)
            {
                case "9:16": aw = 9; ah = 16; break;
                case "4:3": aw = 4; ah = 3; break;
                case "3:4": aw = 3; ah = 4; break;
                case "1:1": aw = 1; ah = 1; break;
                case "21:9": aw = 21; ah = 9; break;
                case "Personalizado":
                    aw = Math.Max(0.1, CustomAspectW);
                    ah = Math.Max(0.1, CustomAspectH);
                    break;
            }
            const double shortSide = 1080;
            return aw >= ah ? (Math.Round(shortSide * aw / ah), shortSide) : (shortSide, Math.Round(shortSide * ah / aw));
        }

        public double SpeedForPreset(int oneBased)
        {
            int i = Math.Clamp(oneBased, 1, 9) - 1;
            return i < SpeedPresets.Count ? SpeedPresets[i] : 100;
        }

        public void Validate()
        {
            SpeedPresets ??= new();
            ActiveTemplates ??= new();
            MidiInput ??= "";
            var def = new AppSettings().SpeedPresets;
            while (SpeedPresets.Count < 9) SpeedPresets.Add(def[SpeedPresets.Count]);
            if (SpeedPresets.Count > 9) SpeedPresets = SpeedPresets.Take(9).ToList();
            for (int i = 0; i < 9; i++) SpeedPresets[i] = Math.Clamp(SpeedPresets[i], 1, 2000);
            DefaultPreset = Math.Clamp(DefaultPreset, 1, 9);
            MarginPercent = Math.Clamp(MarginPercent, 0, 40);
            TextScale = Math.Clamp(TextScale, 0.3, 4);
            ReadingLinePercent = Math.Clamp(ReadingLinePercent, 5, 90);
            AutosaveSeconds = Math.Clamp(AutosaveSeconds, 5, 3600);
            CountdownSeconds = Math.Clamp(CountdownSeconds, 0, 10);
            DefaultFontSize = Math.Clamp(DefaultFontSize, 8, 400);
            WordsPerMinute = Math.Clamp(WordsPerMinute, 40, 400);
            Acceleration = Math.Clamp(Acceleration, 0, 20000);
            HttpPort = Math.Clamp(HttpPort, 1024, 65535);
            VoiceDevice = Math.Max(0, VoiceDevice);
            VoiceSmoothing = Math.Clamp(VoiceSmoothing, 0.5, 12);
            if (VoiceLanguage != "pt" && VoiceLanguage != "en") VoiceLanguage = "pt";
            OscPort = Math.Clamp(OscPort, 1024, 65535);
            Outputs ??= new();
            foreach (var o in Outputs)
            {
                o.Width = Math.Clamp(o.Width, 320, 7680);
                o.Height = Math.Clamp(o.Height, 240, 4320);
                o.Fps = o.Fps is 24 or 25 or 30 or 50 or 60 ? o.Fps : 30;
                o.Rotation = o.Rotation is 0 or 90 or 180 or 270 ? o.Rotation : 0;
                o.AreaLeft = Math.Clamp(o.AreaLeft, 0, 45);
                o.AreaRight = Math.Clamp(o.AreaRight, 0, 45);
                o.AreaTop = Math.Clamp(o.AreaTop, 0, 45);
                o.AreaBottom = Math.Clamp(o.AreaBottom, 0, 45);
                if (string.IsNullOrWhiteSpace(o.NdiName)) o.NdiName = "PROMPTSHOW";
            }
            Keys ??= new();
            foreach (var kv in KeyMap.Defaults())
                if (!Keys.ContainsKey(kv.Key)) Keys[kv.Key] = kv.Value;
        }

        public AppSettings Clone()
        {
            var json = JsonSerializer.Serialize(this, SettingsStore.JsonOptions);
            var c = JsonSerializer.Deserialize<AppSettings>(json, SettingsStore.JsonOptions)!;
            c.Validate();
            return c;
        }
    }

    public static class SettingsStore
    {
        public static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static string Folder
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PromptShow");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string SettingsPath => Path.Combine(Folder, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions);
                    if (s != null) { s.Validate(); return s; }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Settings corrupt, using defaults", ex);
                try { File.Copy(SettingsPath, SettingsPath + ".broken", true); } catch { }
            }
            var d = new AppSettings();
            d.Validate();
            return d;
        }

        public static void Save(AppSettings s)
        {
            try { FileUtil.WriteAllTextAtomic(SettingsPath, JsonSerializer.Serialize(s, JsonOptions)); }
            catch (Exception ex) { Log.Error("Could not save settings", ex); }
        }
    }

    public static class FileUtil
    {
        public static void WriteAllTextAtomic(string path, string text)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }

    public static class Log
    {
        private static readonly object Gate = new();

        public static void Error(string msg, Exception? ex = null) => Write("ERROR", msg + (ex != null ? " :: " + ex : ""));
        public static void Info(string msg) => Write("INFO", msg);

        private static void Write(string level, string msg)
        {
            try
            {
                lock (Gate)
                {
                    var dir = Path.Combine(SettingsStore.Folder, "logs");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, $"promptshow-{DateTime.Now:yyyy-MM-dd}.log"),
                        $"{DateTime.Now:HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }
}
