using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RealnessDesktop.Services;

/// <summary>
/// Lightweight INI persistence in %LocalAppData%\realness\state.ini
/// (mirrors Android SharedPreferences + WidgetStateStore for last device, last known case battery + timestamp, and updater prefs).
/// </summary>
public static class LocalStateStore
{
    private static readonly string DirPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "realness");
    private static readonly string FilePath = Path.Combine(DirPath, "state.ini");
    private static readonly object LockObj = new();
    private static Dictionary<string, string>? _cache;

    private static Dictionary<string, string> Load()
    {
        if (_cache != null) return _cache;
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(FilePath))
            {
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                        dict[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
        }
        catch { }
        _cache = dict;
        return dict;
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(DirPath);
            var lines = Load().Select(kv => $"{kv.Key}={kv.Value}");
            File.WriteAllLines(FilePath, lines, Encoding.UTF8);
        }
        catch { }
    }

    public static string? Get(string key)
    {
        lock (LockObj) return Load().TryGetValue(key, out var v) ? v : null;
    }

    public static void Set(string key, string value)
    {
        lock (LockObj)
        {
            Load()[key] = value;
            Save();
        }
    }

    public static void SaveLastCaseBattery(string mac, int level)
    {
        if (string.IsNullOrWhiteSpace(mac) || level < 0 || level > 100) return;
        long unixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Set($"case_{mac.Replace(":", "")}", $"{level}|{unixMs}");
    }

    public static (int Level, DateTimeOffset At)? GetLastCaseBattery(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac)) return null;
        var raw = Get($"case_{mac!.Replace(":", "")}");
        if (string.IsNullOrEmpty(raw)) return null;
        var parts = raw!.Split('|');
        if (parts.Length == 2 && int.TryParse(parts[0], out int lvl) && long.TryParse(parts[1], out long ms) && lvl is >= 0 and <= 100)
            return (lvl, DateTimeOffset.FromUnixTimeMilliseconds(ms));
        return null;
    }

    public static string FormatRelativeTime(DateTimeOffset at, bool isRu)
    {
        var diff = DateTimeOffset.UtcNow - at;
        if (diff.TotalSeconds < 60) return isRu ? "только что" : "just now";
        if (diff.TotalMinutes < 60)
        {
            int m = (int)diff.TotalMinutes;
            return isRu ? $"{m} мин назад" : $"{m}m ago";
        }
        if (diff.TotalHours < 24)
        {
            int h = (int)diff.TotalHours;
            return isRu ? $"{h} ч назад" : $"{h}h ago";
        }
        int d = (int)diff.TotalDays;
        return isRu ? $"{d} дн назад" : $"{d}d ago";
    }
}

public sealed record DesktopReleaseInfo(
    string CurrentVersion,
    string LatestVersion,
    string TagName,
    bool IsPrerelease,
    string? ExeDownloadUrl,
    string HtmlUrl,
    string AssetName,
    long AssetSizeBytes,
    string ReleaseNotes)
{
    public string FormattedSize => AssetSizeBytes switch
    {
        <= 0 => "",
        < 1024 => $"{AssetSizeBytes} B",
        < 1024 * 1024 => $"{AssetSizeBytes / 1024.0:0.1} KB",
        _ => $"{AssetSizeBytes / (1024.0 * 1024.0):0.2} MB"
    };
}

/// <summary>
/// 1:1 port of Android AppUpdater.kt for GitHub Releases (Gitveu/Realness &amp; Gitveu/Realess fallback).
/// Zero external JSON dependencies (uses lightweight regex/parser over GitHub API JSON).
/// </summary>
public static class DesktopAppUpdater
{
    public const string CurrentVersion = "2.2-pre.2";
    private static readonly string[] ApiUrls =
    [
        "https://api.github.com/repos/Gitveu/Realness/releases?per_page=15",
        "https://api.github.com/repos/Gitveu/Realess/releases?per_page=15"
    ];

    public static bool IncludePrereleases
    {
        get => LocalStateStore.Get("update_include_prerelease") == "1";
        set => LocalStateStore.Set("update_include_prerelease", value ? "1" : "0");
    }

    public static void SkipVersion(string ver) => LocalStateStore.Set("update_skip_version", NormalizeVersion(ver));

    public static bool IsSkipped(string ver)
    {
        var s = LocalStateStore.Get("update_skip_version");
        return !string.IsNullOrEmpty(s) && string.Equals(s, NormalizeVersion(ver), StringComparison.OrdinalIgnoreCase);
    }

    public static Task<(DesktopReleaseInfo? Release, string? Error)> CheckForUpdateAsync(bool force = false) => Task.Run(() =>
    {
        try
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!force && long.TryParse(LocalStateStore.Get("update_last_check"), out long last) && (now - last) < 30 * 60 * 1000L)
                return ((DesktopReleaseInfo?)null, (string?)null);

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string? json = null;
            string? lastErr = null;
            foreach (var url in ApiUrls)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = $"realness-desktop/{CurrentVersion}";
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 10000;
                    using var resp = (HttpWebResponse)req.GetResponse();
                    using var sr = new StreamReader(resp.GetResponseStream()!, Encoding.UTF8);
                    json = sr.ReadToEnd();
                    break;
                }
                catch (Exception ex) { lastErr = ex.Message; }
            }

            if (string.IsNullOrEmpty(json)) return (null, lastErr ?? "Network error");
            LocalStateStore.Set("update_last_check", now.ToString());

            bool allowPre = IncludePrereleases;
            DesktopReleaseInfo? best = null;

            // Split top-level release objects by `"tag_name"` markers
            var tagMatches = Regex.Matches(json!, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            for (int i = 0; i < tagMatches.Count; i++)
            {
                int start = Math.Max(0, tagMatches[i].Index - 200);
                int end = i + 1 < tagMatches.Count ? tagMatches[i + 1].Index : json!.Length;
                string chunk = json!.Substring(start, end - start);

                if (Regex.IsMatch(chunk, "\"draft\"\\s*:\\s*true")) continue;
                bool isPre = Regex.IsMatch(chunk, "\"prerelease\"\\s*:\\s*true");
                if (isPre && !allowPre) continue;

                string tag = tagMatches[i].Groups[1].Value.Trim();
                string norm = NormalizeVersion(tag);
                if (!IsNewerVersion(norm, CurrentVersion)) continue;

                string htmlUrl = MatchStr(chunk, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"")
                    ?? "https://github.com/Gitveu/Realness/releases";
                string? exeUrl = null;
                string assetName = "";
                long assetSize = 0;

                // Look for Windows .exe asset
                var assetMatches = Regex.Matches(chunk, "\"name\"\\s*:\\s*\"([^\"]+\\.exe)\"[^\\}]*?\"size\"\\s*:\\s*(\\d+)[^\\}]*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (assetMatches.Count > 0)
                {
                    assetName = assetMatches[0].Groups[1].Value;
                    long.TryParse(assetMatches[0].Groups[2].Value, out assetSize);
                    exeUrl = assetMatches[0].Groups[3].Value;
                }

                var cand = new DesktopReleaseInfo(CurrentVersion, norm, tag, isPre, exeUrl, htmlUrl, assetName, assetSize, "");
                if (best == null || IsNewerVersion(cand.LatestVersion, best.LatestVersion)) best = cand;
            }

            return (best, (string?)null);
        }
        catch (Exception ex)
        {
            return ((DesktopReleaseInfo?)null, ex.Message);
        }
    });

    public static Task<string?> DownloadExeAsync(DesktopReleaseInfo release, Action<int> onPercent) => Task.Run(() =>
    {
        if (string.IsNullOrEmpty(release.ExeDownloadUrl)) return (string?)null;
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var dir = Path.GetDirectoryName(Compat.CurrentExePath) ?? Environment.CurrentDirectory;
            var fileName = string.IsNullOrEmpty(release.AssetName) ? $"realness {release.LatestVersion}.exe" : release.AssetName;
            var target = Path.Combine(dir, fileName);
            if (string.Equals(target, Compat.CurrentExePath, StringComparison.OrdinalIgnoreCase))
                target = Path.Combine(dir, $"realness {release.LatestVersion}-new.exe");

            var req = (HttpWebRequest)WebRequest.Create(release.ExeDownloadUrl);
            req.UserAgent = $"realness-desktop/{CurrentVersion}";
            req.Timeout = 20000;
            using var resp = (HttpWebResponse)req.GetResponse();
            long total = resp.ContentLength > 0 ? resp.ContentLength : release.AssetSizeBytes;
            using var src = resp.GetResponseStream()!;
            using var dst = File.Create(target);
            var buf = new byte[16384];
            long done = 0;
            int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                dst.Write(buf, 0, n);
                done += n;
                if (total > 0) onPercent((int)Compat.Clamp((int)(done * 100 / total), 0, 100));
            }
            onPercent(100);
            return target;
        }
        catch { return null; }
    });

    private static string? MatchStr(string text, string pattern)
    {
        var m = Regex.Match(text, pattern);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string NormalizeVersion(string v) => v.Trim().TrimStart('v', 'V');

    public static bool IsNewerVersion(string candidate, string current)
    {
        int[] Parse(string s) => Regex.Replace(s, "[^0-9.]", "")
            .Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out int n) ? n : 0).ToArray();
        var a = Parse(candidate);
        var b = Parse(current);
        int max = Math.Max(a.Length, b.Length);
        for (int i = 0; i < max; i++)
        {
            int va = i < a.Length ? a[i] : 0;
            int vb = i < b.Length ? b[i] : 0;
            if (va != vb) return va > vb;
        }
        return false;
    }
}
