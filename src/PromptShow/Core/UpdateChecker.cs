using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace PromptShow.Core
{
    /// <summary>Checks the GitHub Releases of NunesDanielPT/PROMPTSHOW and can download + run the installer.</summary>
    public static class UpdateChecker
    {
        public const string Repo = "NunesDanielPT/PROMPTSHOW";
        public static string RepoUrl => $"https://github.com/{Repo}";

        public sealed record UpdateInfo(Version Version, string Tag, string? InstallerUrl, string PageUrl, string Notes);

        public static Version CurrentVersion =>
            Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

        public static string CurrentVersionText => CurrentVersion.ToString(3);

        private static HttpClient CreateClient(TimeSpan timeout)
        {
            var http = new HttpClient { Timeout = timeout };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PROMPTSHOW", CurrentVersionText));
            return http;
        }

        public static async Task<UpdateInfo?> CheckAsync()
        {
            try
            {
                using var http = CreateClient(TimeSpan.FromSeconds(8));
                var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var tag = root.GetProperty("tag_name").GetString() ?? "";
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;

                string? installer = null;
                if (root.TryGetProperty("assets", out var assets))
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        var name = a.GetProperty("name").GetString() ?? "";
                        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                            installer = a.GetProperty("browser_download_url").GetString();
                    }
                }
                var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? RepoUrl : RepoUrl;
                var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

                var cur = CurrentVersion;
                var curCmp = new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build));
                var newCmp = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
                return newCmp > curCmp ? new UpdateInfo(v, tag, installer, page, notes) : null;
            }
            catch (Exception ex)
            {
                Log.Info("Update check skipped: " + ex.Message);
                return null;
            }
        }

        /// <summary>Downloads the installer to %TEMP% and launches it (it closes and restarts PROMPTSHOW). Returns true if launched.</summary>
        public static async Task<bool> DownloadAndRunAsync(UpdateInfo info, IProgress<double>? progress = null)
        {
            if (info.InstallerUrl == null)
            {
                Process.Start(new ProcessStartInfo(info.PageUrl) { UseShellExecute = true });
                return false;
            }
            var target = Path.Combine(Path.GetTempPath(), $"PROMPTSHOW-Setup-{info.Tag}.exe");
            using var http = CreateClient(TimeSpan.FromMinutes(10));
            using var resp = await http.GetAsync(info.InstallerUrl, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? -1;
            await using (var src = await resp.Content.ReadAsStreamAsync())
            await using (var dst = File.Create(target))
            {
                var buf = new byte[81920];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    done += n;
                    if (total > 0) progress?.Report((double)done / total);
                }
            }
            Process.Start(new ProcessStartInfo(target, "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS") { UseShellExecute = true });
            return true;
        }
    }
}
