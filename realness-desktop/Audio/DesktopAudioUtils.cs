using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RealnessDesktop.Models;

namespace RealnessDesktop.Audio;

/// <summary>
/// Universal stereo Find My Earbuds escalating locator tone via native Win32 waveOut (winmm.dll).
/// Dual-harmonic triple-chirp (2950 Hz + 3450 Hz) ramping 15% -> 100% over 20s with L / Both / R panning.
/// </summary>
public sealed class FindBudsTonePlayer : IDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _task;
    private volatile FindChannel _channel = FindChannel.Both;

    public bool IsPlaying => _task is { IsCompleted: false };
    public event Action<bool, double>? StateChanged;

    public void SetChannel(FindChannel ch) => _channel = ch;

    public void Start(FindChannel channel)
    {
        Stop();
        _channel = channel;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        StateChanged?.Invoke(true, 0.15);

        _task = Task.Run(() => PlayLoop(ct), ct);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        StateChanged?.Invoke(false, 0.0);
    }

    private void PlayLoop(CancellationToken ct)
    {
        const int sampleRate = 44100;
        const int blockSamples = 44100; // 1.0 s cycle
        var fmt = new WAVEFORMATEX
        {
            wFormatTag = 1,
            nChannels = 2,
            nSamplesPerSec = sampleRate,
            wBitsPerSample = 16,
            nBlockAlign = 4,
            nAvgBytesPerSec = sampleRate * 4,
            cbSize = 0
        };

        if (waveOutOpen(out var hWaveOut, unchecked((uint)-1), ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
        {
            StateChanged?.Invoke(false, 0);
            return;
        }

        try
        {
            var start = DateTime.UtcNow;
            var pcm = new short[blockSamples * 2];
            while (!ct.IsCancellationRequested)
            {
                double elapsed = (DateTime.UtcNow - start).TotalSeconds;
                double progress = Compat.Clamp(elapsed / 20.0, 0.0, 1.0);
                double amp = 0.15 + 0.85 * progress;
                StateChanged?.Invoke(true, amp);

                var ch = _channel;
                double lGain = ch == FindChannel.Right ? 0.0 : amp;
                double rGain = ch == FindChannel.Left ? 0.0 : amp;

                for (int i = 0; i < blockSamples; i++)
                {
                    double t = (double)i / sampleRate;
                    bool chirpOn = (t is >= 0.00 and < 0.10) || (t is >= 0.16 and < 0.26) || (t is >= 0.32 and < 0.42);
                    double s = 0.0;
                    if (chirpOn)
                    {
                        double env = Math.Sin(Math.PI * ((t % 0.16) / 0.10));
                        s = (0.65 * Math.Sin(2 * Math.PI * 2950.0 * t) + 0.35 * Math.Sin(2 * Math.PI * 3450.0 * t)) * Math.Max(0, env);
                    }
                    pcm[i * 2] = (short)Compat.Clamp(s * lGain * 30000.0, short.MinValue, short.MaxValue);
                    pcm[i * 2 + 1] = (short)Compat.Clamp(s * rGain * 30000.0, short.MinValue, short.MaxValue);
                }

                var bytes = new byte[pcm.Length * 2];
                Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    var hdr = new WAVEHDR
                    {
                        lpData = pin.AddrOfPinnedObject(),
                        dwBufferLength = (uint)bytes.Length
                    };
                    var hdrPin = GCHandle.Alloc(hdr, GCHandleType.Pinned);
                    try
                    {
                        waveOutPrepareHeader(hWaveOut, hdrPin.AddrOfPinnedObject(), Marshal.SizeOf<WAVEHDR>());
                        waveOutWrite(hWaveOut, hdrPin.AddrOfPinnedObject(), Marshal.SizeOf<WAVEHDR>());
                        while (!ct.IsCancellationRequested)
                        {
                            var cur = Marshal.PtrToStructure<WAVEHDR>(hdrPin.AddrOfPinnedObject());
                            if ((cur.dwFlags & 1) != 0) break; // WHDR_DONE
                            Thread.Sleep(25);
                        }
                        if (ct.IsCancellationRequested) waveOutReset(hWaveOut);
                        waveOutUnprepareHeader(hWaveOut, hdrPin.AddrOfPinnedObject(), Marshal.SizeOf<WAVEHDR>());
                    }
                    finally { hdrPin.Free(); }
                }
                finally { pin.Free(); }
            }
        }
        finally
        {
            waveOutReset(hWaveOut);
            waveOutClose(hWaveOut);
            StateChanged?.Invoke(false, 0);
        }
    }

    public void Dispose() => Stop();

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength, dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags, dwLoops;
        public IntPtr lpNext, reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hWaveOut);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hWaveOut);
}

/// <summary>
/// Reads and toggles Windows 10/11 System Mono Audio (AccessibilityMonoMixState)
/// and restarts Windows Audio (Audiosrv) so the audio engine applies the stereo/mono mixer immediately.
/// </summary>
public static class WindowsMonoAudio
{
    private const string RegPath = @"Software\Microsoft\Multimedia\Audio";
    private const string RegKey = "AccessibilityMonoMixState";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegPath);
            return Convert.ToInt32(key?.GetValue(RegKey, 0) ?? 0) != 0;
        }
        catch { return false; }
    }

    public static bool SetRegistryState(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegPath);
            key.SetValue(RegKey, enabled ? 1 : 0, RegistryValueKind.DWord);
            SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "Policy", 2, 200, out _);
            return true;
        }
        catch { return false; }
    }

    public static (bool Ok, bool NeedsElevation, int ErrorCode) RestartAudioService()
    {
        const uint SC_MANAGER_CONNECT = 0x0001;
        const uint SERVICE_QUERY_STATUS = 0x0004;
        const uint SERVICE_START = 0x0010;
        const uint SERVICE_STOP = 0x0020;
        const uint SERVICE_CONTROL_STOP = 0x00000001;
        const uint SERVICE_STOPPED = 0x00000001;
        const uint SERVICE_RUNNING = 0x00000004;

        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
        {
            int e = Marshal.GetLastWin32Error();
            return (false, e == 5, e);
        }
        try
        {
            IntPtr svc = OpenService(scm, "Audiosrv", SERVICE_STOP | SERVICE_START | SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero)
            {
                int e = Marshal.GetLastWin32Error();
                return (false, e == 5, e);
            }
            try
            {
                SERVICE_STATUS st = default;
                if (QueryServiceStatus(svc, ref st) && st.dwCurrentState != SERVICE_STOPPED)
                {
                    if (!ControlService(svc, SERVICE_CONTROL_STOP, ref st))
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (e != 1062) return (false, e == 5, e); // 1062 = ERROR_SERVICE_NOT_ACTIVE
                    }
                    var stopDeadline = Environment.TickCount + 6000;
                    while (Environment.TickCount < stopDeadline)
                    {
                        if (QueryServiceStatus(svc, ref st) && st.dwCurrentState == SERVICE_STOPPED) break;
                        Thread.Sleep(100);
                    }
                }

                if (!StartService(svc, 0, IntPtr.Zero))
                {
                    int e = Marshal.GetLastWin32Error();
                    if (e != 1056) return (false, e == 5, e); // 1056 = ERROR_SERVICE_ALREADY_RUNNING
                }
                var startDeadline = Environment.TickCount + 6000;
                while (Environment.TickCount < startDeadline)
                {
                    if (QueryServiceStatus(svc, ref st) && st.dwCurrentState == SERVICE_RUNNING) return (true, false, 0);
                    Thread.Sleep(100);
                }
                return (true, false, 0);
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    public static void OpenWindowsAudioAccessibility()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:easeofaccess-audio") { UseShellExecute = true }); }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType, dwCurrentState, dwControlsAccepted, dwWin32ExitCode, dwServiceSpecificExitCode, dwCheckPoint, dwWaitHint;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManager(string? machineName, string? databaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr hService, ref SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ControlService(IntPtr hService, uint dwControl, ref SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartService(IntPtr hService, int dwNumServiceArgs, IntPtr lpServiceArgVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}

/// <summary>
/// Compatible RNQ1: share-code &amp; AutoEQ / Wavelet GraphicEQ importer matching Android realness.
/// </summary>
public static class EqCodec
{
    public static string EncodeShareCode(int[] freqs, int[] gains)
    {
        var pairs = freqs.Zip(gains, (f, g) => $"{f}:{g}");
        var payload = "v1|" + string.Join(",", pairs);
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return "RNQ1:" + b64;
    }

    public static int[]? ImportToSpec(string raw, CustomEqSpec spec)
    {
        var text = raw.Trim();
        if (string.IsNullOrEmpty(text)) return null;

        var points = new List<(double Freq, double Gain)>();

        if (text.StartsWith("RNQ1:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var b64 = text.Substring(5).Trim().Replace('-', '+').Replace('_', '/');
                while (b64.Length % 4 != 0) b64 += "=";
                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                var pipe = decoded.IndexOf('|');
                var body = pipe >= 0 ? decoded.Substring(pipe + 1) : decoded;
                foreach (var item in body.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = item.Split(':');
                    if (kv.Length == 2 && double.TryParse(kv[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var f) &&
                        double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var g))
                        points.Add((f, g));
                }
            }
            catch { return null; }
        }
        else if (text.IndexOf("GraphicEQ:", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            var idx = text.IndexOf("GraphicEQ:", StringComparison.OrdinalIgnoreCase) + 10;
            foreach (var pair in text.Substring(idx).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var f) &&
                    double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var g))
                    points.Add((f, g));
            }
        }
        else
        {
            foreach (Match m in Regex.Matches(text, @"Fc\s+(\d+(?:\.\d+)?)\s*Hz\s+Gain\s+([+-]?\d+(?:\.\d+)?)\s*dB", RegexOptions.IgnoreCase))
            {
                if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) &&
                    double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var g))
                    points.Add((f, g));
            }
            if (points.Count == 0)
            {
                var nums = Regex.Matches(text, @"[+-]?\d+(?:\.\d+)?").Cast<Match>()
                    .Select(m => double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (double?)v : null)
                    .Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (nums.Count >= 3)
                {
                    return spec.DefaultFreqs.Select((_, i) =>
                        (int)Math.Round(Compat.Clamp(i < nums.Count ? nums[i] : 0, spec.MinDb, spec.MaxDb))).ToArray();
                }
            }
        }

        if (points.Count == 0) return null;
        points.Sort((a, b) => a.Freq.CompareTo(b.Freq));

        return spec.DefaultFreqs.Select(targetFreq =>
        {
            double val;
            if (targetFreq <= points[0].Freq) val = points[0].Gain;
            else if (targetFreq >= points[points.Count - 1].Freq) val = points[points.Count - 1].Gain;
            else
            {
                val = 0;
                for (int i = 0; i < points.Count - 1; i++)
                {
                    if (targetFreq >= points[i].Freq && targetFreq <= points[i + 1].Freq)
                    {
                        double t = (Math.Log10(targetFreq) - Math.Log10(points[i].Freq)) /
                                   Math.Max(1e-6, Math.Log10(points[i + 1].Freq) - Math.Log10(points[i].Freq));
                        val = points[i].Gain + t * (points[i + 1].Gain - points[i].Gain);
                        break;
                    }
                }
            }
            return (int)Math.Round(Compat.Clamp(val, spec.MinDb, spec.MaxDb));
        }).ToArray();
    }
}
