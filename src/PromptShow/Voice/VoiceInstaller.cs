using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using PromptShow.Core;

namespace PromptShow.Voice
{
    /// <summary>Downloads the voice engine and language models on demand into %LOCALAPPDATA%\PromptShow\voice.</summary>
    public static class VoiceInstaller
    {
        public const string EngineUrl = "https://github.com/alphacep/vosk-api/releases/download/v0.3.45/vosk-win64-0.3.45.zip";

        public sealed record VoiceModel(string Lang, string Label, string Name, string Url, int SizeMb);

        public static readonly VoiceModel[] Models =
        {
            new("pt", "Português", "vosk-model-small-pt-0.3", "https://alphacephei.com/vosk/models/vosk-model-small-pt-0.3.zip", 31),
            new("en", "English", "vosk-model-small-en-us-0.15", "https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip", 40),
        };

        public static VoiceModel ModelFor(string? lang) => Models.FirstOrDefault(m => m.Lang == lang) ?? Models[0];

        public static string Root
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PromptShow", "voice");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string LibFolder => Path.Combine(Root, "lib");
        public static string ModelFolder(string lang) => Path.Combine(Root, "models", ModelFor(lang).Name);

        public static bool EngineInstalled => File.Exists(Path.Combine(LibFolder, "libvosk.dll"));
        public static bool ModelInstalled(string lang) => Directory.Exists(ModelFolder(lang)) && LooksLikeModel(ModelFolder(lang));

        /// <summary>Vosk models come in two layouts: am/ + conf/ + graph/ folders, or the older flat one with final.mdl at the top.</summary>
        private static bool LooksLikeModel(string dir) =>
            File.Exists(Path.Combine(dir, "am", "final.mdl")) || File.Exists(Path.Combine(dir, "final.mdl")) ||
            File.Exists(Path.Combine(dir, "conf", "model.conf"));

        private static string? FindModelRoot(string dir, int depth)
        {
            if (LooksLikeModel(dir)) return dir;
            if (depth == 0) return null;
            foreach (var sub in Directory.GetDirectories(dir))
            {
                var r = FindModelRoot(sub, depth - 1);
                if (r != null) return r;
            }
            return null;
        }
        public static bool IsInstalled(string lang) => EngineInstalled && ModelInstalled(lang);

        public static long InstalledBytes()
        {
            try { return Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); }
            catch { return 0; }
        }

        public static void Uninstall()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        /// <summary>Installs whatever is missing for <paramref name="lang"/>, reporting every step to <paramref name="log"/>.</summary>
        public static async Task InstallAsync(string lang, IProgress<string> log, IProgress<double> progress, CancellationToken ct)
        {
            var model = ModelFor(lang);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PROMPTSHOW", UpdateChecker.CurrentVersionText));

            log.Report(Loc.L($"Pasta: {Root}", $"Folder: {Root}"));
            if (!EngineInstalled)
            {
                log.Report(Loc.L("1/2  Motor de voz (Vosk 0.3.45, Apache-2.0)", "1/2  Voice engine (Vosk 0.3.45, Apache-2.0)"));
                var zip = Path.Combine(Root, "engine.zip");
                await DownloadAsync(http, EngineUrl, zip, log, progress, ct);
                log.Report(Loc.L("     A extrair as bibliotecas…", "     Extracting libraries…"));
                Directory.CreateDirectory(LibFolder);
                using (var z = ZipFile.OpenRead(zip))
                {
                    foreach (var e in z.Entries.Where(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    {
                        e.ExtractToFile(Path.Combine(LibFolder, e.Name), true);
                        log.Report($"     ✓ {e.Name}  ({e.Length / 1048576.0:0.0} MB)");
                    }
                }
                File.Delete(zip);
                if (!EngineInstalled) throw new InvalidDataException(Loc.L("O pacote do motor não tem libvosk.dll.", "The engine package has no libvosk.dll."));
            }
            else log.Report(Loc.L("1/2  Motor de voz já instalado ✓", "1/2  Voice engine already installed ✓"));

            if (!ModelInstalled(lang))
            {
                log.Report(Loc.L($"2/2  Modelo de voz {model.Label} ({model.Name}, ~{model.SizeMb} MB)", $"2/2  {model.Label} voice model ({model.Name}, ~{model.SizeMb} MB)"));
                var zip = Path.Combine(Root, "model.zip");
                await DownloadAsync(http, model.Url, zip, log, progress, ct);
                log.Report(Loc.L("     A extrair o modelo…", "     Extracting the model…"));
                var models = Path.Combine(Root, "models");
                Directory.CreateDirectory(models);
                var target = ModelFolder(lang);
                var tmp = Path.Combine(models, "_extract_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    ZipFile.ExtractToDirectory(zip, tmp, true);
                    var root = FindModelRoot(tmp, 4);
                    if (root == null)
                    {
                        var top = Directory.EnumerateFileSystemEntries(tmp).Select(Path.GetFileName).Take(12);
                        log.Report(Loc.L("     Conteúdo do zip: ", "     Zip contents: ") + string.Join(", ", top));
                        throw new InvalidDataException(Loc.L("O modelo descarregado não tem a estrutura esperada.", "The downloaded model does not have the expected structure."));
                    }
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    if (string.Equals(root, tmp, StringComparison.OrdinalIgnoreCase)) Directory.Move(tmp, target);
                    else Directory.Move(root, target);
                    log.Report(Loc.L("     Pasta do modelo: ", "     Model folder: ") + Path.GetFileName(target));
                }
                finally
                {
                    try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
                    try { File.Delete(zip); } catch { }
                }
                if (!ModelInstalled(lang))
                    throw new InvalidDataException(Loc.L("O modelo descarregado não tem a estrutura esperada.", "The downloaded model does not have the expected structure."));
                log.Report(Loc.L("     ✓ Modelo pronto", "     ✓ Model ready"));
            }
            else log.Report(Loc.L($"2/2  Modelo {model.Label} já instalado ✓", $"2/2  {model.Label} model already installed ✓"));

            progress.Report(1);
            log.Report(Loc.L($"Concluído. Espaço usado: {InstalledBytes() / 1048576.0:0} MB", $"Done. Space used: {InstalledBytes() / 1048576.0:0} MB"));
        }

        private static async Task DownloadAsync(HttpClient http, string url, string target, IProgress<string> log, IProgress<double> progress, CancellationToken ct)
        {
            log.Report("     ↓ " + url);
            using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(target);
            var buf = new byte[1 << 16];
            long done = 0, lastLog = 0;
            int n;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report((double)done / total);
                if (done - lastLog > 4 * 1048576 || done == total)
                {
                    lastLog = done;
                    double mbps = done / 1048576.0 / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                    log.Report(total > 0
                        ? $"     {done / 1048576.0:0.0} / {total / 1048576.0:0.0} MB  ({mbps:0.0} MB/s)"
                        : $"     {done / 1048576.0:0.0} MB");
                }
            }
        }
    }
}
