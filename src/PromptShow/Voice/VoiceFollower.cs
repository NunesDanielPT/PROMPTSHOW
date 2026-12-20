using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using PromptShow.Core;

namespace PromptShow.Voice
{
    /// <summary>
    /// Listens to a microphone, recognises speech offline (Vosk) and works out which word of the script
    /// is being read. The recogniser only knows the script's words, which makes it far more accurate.
    /// Results are raised on the audio thread: marshal them to the UI.
    /// </summary>
    public sealed class VoiceFollower : IDisposable
    {
        private readonly object _gate = new();
        private IntPtr _model, _rec;
        private WaveInEvent? _wave;
        private string _lastPartial = "";
        private string[] _vocabulary = Array.Empty<string>();

        public bool Running => _wave != null;
        public string? Error { get; private set; }

        /// <summary>Heard text (normalised words). bool = final result.</summary>
        public event Action<string[], bool>? Heard;
        /// <summary>Input level 0..1.</summary>
        public event Action<double>? Level;

        public static List<string> Devices()
        {
            var list = new List<string>();
            try
            {
                for (int i = 0; i < WaveInEvent.DeviceCount; i++)
                    list.Add(WaveInEvent.GetCapabilities(i).ProductName);
            }
            catch { }
            return list;
        }

        public bool Start(string lang, int device, IEnumerable<string> scriptWords)
        {
            Stop();
            Error = null;
            if (!VoiceInstaller.IsInstalled(lang)) { Error = Loc.L("O motor de voz ainda não está instalado.", "The voice engine is not installed yet."); return false; }
            if (!VoskApi.Load(VoiceInstaller.LibFolder)) { Error = VoskApi.Error; return false; }
            try
            {
                _model = VoskApi.ModelNew(VoiceInstaller.ModelFolder(lang));
                if (_model == IntPtr.Zero) { Error = Loc.L("Não foi possível abrir o modelo de voz.", "Could not open the voice model."); return false; }
                SetVocabulary(scriptWords);

                _wave = new WaveInEvent
                {
                    DeviceNumber = Math.Max(0, Math.Min(device, Math.Max(0, WaveInEvent.DeviceCount - 1))),
                    WaveFormat = new WaveFormat(16000, 16, 1),
                    BufferMilliseconds = 80,
                    NumberOfBuffers = 4
                };
                _wave.DataAvailable += OnData;
                _wave.RecordingStopped += (_, e) => { if (e.Exception != null) Error = Loc.L("Microfone: ", "Microphone: ") + e.Exception.Message; };
                _wave.StartRecording();
                Log.Info($"Voice follow started ({lang}, device {device})");
                return true;
            }
            catch (Exception ex)
            {
                Error = Loc.L("Não foi possível usar o microfone: ", "Could not use the microphone: ") + ex.Message;
                Log.Error("Voice start", ex);
                Stop();
                return false;
            }
        }

        /// <summary>Restricts recognition to the script's words (rebuilt when the script changes).</summary>
        public void SetVocabulary(IEnumerable<string> scriptWords)
        {
            lock (_gate)
            {
                if (_model == IntPtr.Zero) return;
                var words = scriptWords.Select(w => w.ToLower(CultureInfo.CurrentCulture))
                                       .Where(w => w.Length > 0 && w.All(char.IsLetter))
                                       .Distinct()
                                       .Where(w => VoskApi.ModelHasWord(_model, w))
                                       .Take(4000)
                                       .ToArray();
                if (_vocabulary.SequenceEqual(words) && _rec != IntPtr.Zero) return;
                _vocabulary = words;
                VoskApi.RecognizerFree(_rec);
                _rec = IntPtr.Zero;
                if (words.Length >= 5)
                {
                    var grammar = JsonSerializer.Serialize(words.Append("[unk]").ToArray());
                    _rec = VoskApi.RecognizerNew(_model, 16000f, grammar);
                }
                if (_rec == IntPtr.Zero) _rec = VoskApi.RecognizerNew(_model, 16000f, null);
                _lastPartial = "";
            }
        }

        private void OnData(object? sender, WaveInEventArgs e)
        {
            // level meter
            int peak = 0;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                int v = Math.Abs((short)(e.Buffer[i] | (e.Buffer[i + 1] << 8)));
                if (v > peak) peak = v;
            }
            Level?.Invoke(peak / 32768.0);

            string? json = null;
            bool final = false;
            lock (_gate)
            {
                if (_rec == IntPtr.Zero) return;
                if (VoskApi.Accept(_rec, e.Buffer, e.BytesRecorded)) { json = VoskApi.Result(_rec); final = true; }
                else json = VoskApi.Partial(_rec);
            }
            try
            {
                using var doc = JsonDocument.Parse(json);
                var text = doc.RootElement.TryGetProperty(final ? "text" : "partial", out var t) ? t.GetString() ?? "" : "";
                if (!final && text == _lastPartial) return;
                _lastPartial = final ? "" : text;
                var words = Tokenize(text).Where(w => w != "unk").ToArray();
                if (words.Length > 0) Heard?.Invoke(words, final);
            }
            catch { }
        }

        public void Stop()
        {
            try
            {
                if (_wave != null)
                {
                    _wave.DataAvailable -= OnData;
                    _wave.StopRecording();
                    _wave.Dispose();
                }
            }
            catch { }
            _wave = null;
            lock (_gate)
            {
                VoskApi.RecognizerFree(_rec);
                _rec = IntPtr.Zero;
                VoskApi.ModelFree(_model);
                _model = IntPtr.Zero;
                _vocabulary = Array.Empty<string>();
            }
        }

        public void Dispose() => Stop();

        /// <summary>Lower-case, no accents, letters and digits only.</summary>
        public static string Normalize(string w)
        {
            var d = w.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d)
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        public static IEnumerable<string> Tokenize(string text)
        {
            foreach (var raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var n = Normalize(raw);
                if (n.Length > 0) yield return n;
            }
        }
    }

    /// <summary>Finds where in the script the heard words are. Pure logic, UI thread.</summary>
    public sealed class ScriptAligner
    {
        private string[] _script = Array.Empty<string>();
        public int Current { get; set; }
        public int Count => _script.Length;

        public void SetScript(string[] normalizedWords)
        {
            _script = normalizedWords;
            Current = Math.Clamp(Current, 0, Math.Max(0, _script.Length - 1));
        }

        /// <summary>Returns the index of the script word that was just spoken, or -1 if the words do not fit (improvising).</summary>
        public int Align(string[] heard)
        {
            if (_script.Length == 0 || heard.Length == 0) return -1;
            var recent = heard.Skip(Math.Max(0, heard.Length - 6)).ToArray();
            int from = Math.Max(0, Current - 15), to = Math.Min(_script.Length - 1, Current + 80);
            int best = -1;
            double bestScore = 0;
            int bestMatches = 0;

            for (int j = from; j <= to; j++)
            {
                if (_script[j] != recent[^1] && (recent.Length < 2 || _script[j] != recent[^2])) continue;
                int i = j, matches = 0;
                for (int k = recent.Length - 1; k >= 0 && i >= 0; k--)
                {
                    int found = -1;
                    for (int look = 0; look < 3 && i - look >= 0; look++)
                        if (_script[i - look] == recent[k]) { found = i - look; break; }
                    if (found >= 0) { matches++; i = found - 1; }
                }
                double score = matches - Math.Abs(j - Current) * 0.015 - (j < Current ? 0.4 : 0);
                if (score > bestScore) { bestScore = score; best = j; bestMatches = matches; }
            }

            int needed = recent.Length >= 2 ? 2 : 1;
            if (best < 0 || bestMatches < needed) return -1;
            if (needed == 1 && (best < Current || best > Current + 4)) return -1; // a single word only moves us a little
            Current = best;
            return best;
        }
    }
}
