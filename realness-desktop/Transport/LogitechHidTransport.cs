using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RealnessDesktop.Models;

namespace RealnessDesktop.Transport;

/// <summary>
/// Native Windows USB HID transport for:
/// - Logitech G733 LIGHTSPEED (HID++ 2.0)
/// - Logitech G435 LIGHTSPEED (Vendor FFC0 Report 6)
/// - Logitech Zone Vibe 100 / 125 / 130 / Wireless USB Dongles &amp; Direct USB
///   (Centurion Report 0x51 + CentBridge 0x0003: Battery, EQ presets, 5-band Custom EQ, Sidetone, Auto-Sleep, Auto-Answer, Battery Saver, Rename).
/// </summary>
public sealed class LogitechHidTransport
{
    private const ushort LOGITECH_VID = 0x046D;
    private static readonly ushort[] G733_PIDS = [0x0AB5, 0x0AFE, 0x0B1F];
    private const ushort G435_PID = 0x0ACB;
    private static readonly ushort[] ZONE_VIBE_PIDS = [0x0A90, 0x0AF0, 0x0AEA, 0x0AEB, 0x0AEC, 0x0AED, 0x0AEE, 0x0AEF, 0x0328, 0x0AF7];

    private static readonly (int Mv, int Pct)[] G733Curve =
    [
        (4186, 100), (4067, 90), (3989, 80), (3922, 70),
        (3859, 60), (3811, 50), (3778, 40), (3751, 30),
        (3717, 20), (3671, 10), (3500, 0)
    ];

    private static readonly (int Mv, int Pct)[] G435Curve =
    [
        (4200, 100), (4150, 98), (4110, 95), (4080, 90), (4020, 85),
        (3980, 80), (3950, 75), (3910, 70), (3870, 65), (3850, 60),
        (3840, 55), (3820, 50), (3800, 45), (3790, 40), (3770, 35),
        (3750, 30), (3730, 25), (3710, 20), (3690, 15), (3610, 10),
        (3500, 5), (3270, 0)
    ];

    public sealed record HidDeviceEntry(string Path, ushort Pid, string ProductName, BudsModelInfo Model);

    public static IReadOnlyList<DiscoveredDevice> EnumerateLogitechDongles()
    {
        var seen = new HashSet<ushort>();
        var result = new List<DiscoveredDevice>();
        foreach (var entry in FindHidPaths())
        {
            if (seen.Add(entry.Pid))
            {
                string title = string.IsNullOrWhiteSpace(entry.ProductName) ? entry.Model.DisplayName : entry.ProductName;
                result.Add(new DiscoveredDevice(
                    title,
                    $"USB 046D:{entry.Pid:X4}",
                    entry.Pid,
                    true,
                    true,
                    entry.Model));
            }
        }
        return result;
    }

    public static (int Percent, int VoltageMv, bool Charging, float HoursLeft)? PollBattery(BudsModelInfo model, Action<string> log)
    {
        var paths = FindHidPaths().Where(p => p.Model.Family == model.Family && (model.Family == ProtocolFamily.LogitechCenturion || p.Model.Id == model.Id)).ToList();
        if (paths.Count == 0) return null;

        if (model.Id == "LOGITECH_G733")
        {
            foreach (var p in paths)
            {
                using var h = OpenHid(p.Path);
                if (h == null || h.IsInvalid) continue;
                var cmd = new byte[20];
                cmd[0] = 0x11; cmd[1] = 0xFF; cmd[2] = 0x08; cmd[3] = 0x0A;
                if (WriteHid(h, cmd) && ReadHid(h, out var resp, 20) && resp.Length >= 7 && resp[0] == 0x11 && resp[2] == 0x08)
                {
                    int mv = (resp[4] << 8) | resp[5];
                    bool chg = resp[6] == 0x03;
                    if (mv is >= 3000 and <= 4500)
                    {
                        int pct = Interpolate(mv, G733Curve);
                        log($"RX G733 HID++ Battery: {pct}% ({mv} mV, chg={chg})");
                        return (pct, mv, chg, (pct / 100f) * 29f);
                    }
                }
            }
        }
        else if (model.Id == "LOGITECH_G435")
        {
            foreach (var p in paths)
            {
                using var h = OpenHid(p.Path);
                if (h == null || h.IsInvalid) continue;
                var feat = new byte[65];
                try
                {
                    if (!SendG435Feature(h, [0x06, 0x01, 0x03])) continue;
                    Thread.Sleep(40);
                    if (SendG435Feature(h, [0x06, 0x00, 0x31]) && GetG435Feature(h, feat))
                    {
                        int mv = (feat[5] << 8) | feat[6];
                        if (mv is >= 3000 and <= 4500)
                        {
                            int pct = Interpolate(mv, G435Curve);
                            log($"RX G435 HID Battery: {pct}% ({mv} mV)");
                            return (pct, mv, false, (pct / 100f) * 18f);
                        }
                    }
                }
                finally
                {
                    SendG435Feature(h, [0x06, 0x08, 0x03]);
                }
            }
        }
        else if (model.Family == ProtocolFamily.LogitechCenturion)
        {
            return PollZoneVibeDongleBattery(paths, log);
        }
        return null;
    }

    // ─── Zone Vibe USB Dongle Centurion (Report 0x51 + CentBridge 0x0003) ───

    private static (int Percent, int VoltageMv, bool Charging, float HoursLeft)? PollZoneVibeDongleBattery(List<HidDeviceEntry> paths, Action<string> log)
    {
        foreach (var p in paths)
        {
            using var h = OpenHid(p.Path);
            if (h == null || h.IsInvalid) continue;
            var (bridgeIdx, batIdx) = DiscoverDongleFeature(h, 0x0104);
            if (batIdx == null) continue;
            var rsp = CenturionUsbXfer(h, bridgeIdx, batIdx.Value, 0x0, 3, Array.Empty<byte>());
            if (rsp is { Length: >= 2 })
            {
                int realSoc = rsp[0], userSoc = rsp[1];
                int pct = userSoc is >= 0 and <= 100 ? userSoc : (realSoc is >= 0 and <= 100 ? realSoc : -1);
                bool chg = rsp.Length >= 3 && (rsp[2] == 1 || rsp[2] == 2); // 1=SLOW_CHARGE, 2=FAST_CHARGE
                if (pct >= 0)
                {
                    log($"RX Zone Vibe USB Battery: {pct}% (chg={chg}, bridge={bridgeIdx})");
                    return (pct, 0, chg, (pct / 100f) * 20f);
                }
            }
        }
        return null;
    }

    public static bool SendZoneVibeDongleFeature(ushort featureId, byte functionId, byte[] payload, Action<string> log)
    {
        var paths = FindHidPaths().Where(p => p.Model.Family == ProtocolFamily.LogitechCenturion).ToList();
        foreach (var p in paths)
        {
            using var h = OpenHid(p.Path);
            if (h == null || h.IsInvalid) continue;
            var (bridgeIdx, featIdx) = DiscoverDongleFeature(h, featureId);
            if (featIdx == null) continue;
            var rsp = CenturionUsbXfer(h, bridgeIdx, featIdx.Value, functionId, 4, payload);
            if (rsp != null)
            {
                log($"TX Zone Vibe USB 0x{featureId:X4} fn={functionId} -> OK");
                return true;
            }
        }
        return false;
    }

    private static (byte? BridgeIdx, byte? FeatIdx) DiscoverDongleFeature(SafeFileHandle h, ushort featureId)
    {
        byte? bridgeIdx = null;
        var br = CenturionUsbXfer(h, null, 0x00, 0x0, 1, [0x00, 0x03]);
        if (br is { Length: >= 1 } && br[0] is >= 1 and <= 254) bridgeIdx = br[0];

        var fr = CenturionUsbXfer(h, bridgeIdx, 0x00, 0x0, 2, [(byte)(featureId >> 8), (byte)(featureId & 0xFF)]);
        if (fr is { Length: >= 1 } && fr[0] is >= 1 and <= 254) return (bridgeIdx, fr[0]);
        return (bridgeIdx, null);
    }

    private static byte[]? CenturionUsbXfer(SafeFileHandle h, byte? bridgeIdx, byte featIdx, byte fnId, byte swId, byte[] payload)
    {
        byte[] report;
        if (bridgeIdx.HasValue)
        {
            int subLen = 3 + payload.Length;
            var bp = new byte[2 + subLen];
            bp[0] = 0x00; bp[1] = (byte)subLen; bp[2] = 0x00; bp[3] = featIdx; bp[4] = (byte)(((fnId & 0x0F) << 4) | (swId & 0x0F));
            Buffer.BlockCopy(payload, 0, bp, 5, payload.Length);
            report = BuildCenturionUsbReport(bridgeIdx.Value, 0x1, swId, bp);
        }
        else
        {
            report = BuildCenturionUsbReport(featIdx, fnId, swId, payload);
        }

        if (!WriteHid(h, report)) return null;
        for (int tries = 0; tries < 5; tries++)
        {
            if (!ReadHid(h, out var rx, 64) || rx.Length < 5) continue;
            int off = rx[0] == 0x51 ? 1 : 0;
            int cplLen = rx[off];
            if (cplLen < 3 || off + 1 + cplLen > rx.Length) continue;
            byte rFeat = rx[off + 2];
            var rPayload = Compat.Slice(rx, off + 4, cplLen - 3);
            if (bridgeIdx.HasValue && rFeat == bridgeIdx.Value && rPayload.Length >= 5)
            {
                int subLen = rPayload[1];
                if (subLen >= 3 && 2 + subLen <= rPayload.Length)
                    return Compat.Slice(rPayload, 5, subLen - 3);
            }
            return rPayload;
        }
        return null;
    }

    private static byte[] BuildCenturionUsbReport(byte featIdx, byte fnId, byte swId, byte[] payload)
    {
        var outBuf = new byte[64];
        outBuf[0] = 0x51;
        outBuf[1] = (byte)Math.Min(62, 3 + payload.Length);
        outBuf[2] = 0x00;
        outBuf[3] = featIdx;
        outBuf[4] = (byte)(((fnId & 0x0F) << 4) | (swId & 0x0F));
        Buffer.BlockCopy(payload, 0, outBuf, 5, Math.Min(payload.Length, 59));
        return outBuf;
    }

    // ─── G733 Controls ──────────────────────────────────────────────────────

    public static bool SetG733Sidetone(int level0to100)
    {
        var cmd = new byte[20];
        cmd[0] = 0x11; cmd[1] = 0xFF; cmd[2] = 0x07; cmd[3] = 0x1A; cmd[4] = (byte)Compat.Clamp(level0to100, 0, 100);
        return SendG733Command(cmd);
    }

    public static bool SetG733Lights(bool enabled)
    {
        bool ok = false;
        foreach (byte zone in new byte[] { 0x01, 0x00 })
        {
            var cmd = new byte[20];
            cmd[0] = 0x11; cmd[1] = 0xFF; cmd[2] = 0x04; cmd[3] = 0x3C;
            cmd[4] = zone;
            cmd[5] = enabled ? (byte)0x01 : (byte)0x00;
            cmd[6] = 0x7A; cmd[7] = 0xD7; cmd[8] = 0xA7;
            ok |= SendG733Command(cmd);
        }
        return ok;
    }

    public static bool SetG733InactiveMinutes(int minutes)
    {
        var cmd = new byte[20];
        cmd[0] = 0x11; cmd[1] = 0xFF; cmd[2] = 0x07; cmd[3] = 0x21; cmd[4] = (byte)Compat.Clamp(minutes, 0, 90);
        return SendG733Command(cmd);
    }

    private static bool SendG733Command(byte[] report20)
    {
        foreach (var p in FindHidPaths().Where(x => x.Model.Id == "LOGITECH_G733"))
        {
            using var h = OpenHid(p.Path);
            if (h != null && !h.IsInvalid && WriteHid(h, report20)) return true;
        }
        return false;
    }

    private static bool SendG435Feature(SafeFileHandle h, byte[] prefix)
    {
        var buf = new byte[65];
        Buffer.BlockCopy(prefix, 0, buf, 0, Math.Min(prefix.Length, buf.Length));
        return HidD_SetFeature(h, buf, buf.Length);
    }

    private static bool GetG435Feature(SafeFileHandle h, byte[] buf)
    {
        buf[0] = 0x06;
        return HidD_GetFeature(h, buf, buf.Length);
    }

    private static int Interpolate(int mv, (int Mv, int Pct)[] curve)
    {
        if (mv >= curve[0].Mv) return 100;
        if (mv <= curve[curve.Length - 1].Mv) return 0;
        for (int i = 0; i < curve.Length - 1; i++)
        {
            var (hiV, hiP) = curve[i];
            var (loV, loP) = curve[i + 1];
            if (mv <= hiV && mv >= loV)
            {
                double t = (double)(mv - loV) / Math.Max(1, hiV - loV);
                return (int)Math.Round(loP + t * (hiP - loP));
            }
        }
        return 0;
    }

    private static List<HidDeviceEntry> FindHidPaths()
    {
        var list = new List<HidDeviceEntry>();
        HidD_GetHidGuid(out var hidGuid);
        var devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x02 | 0x10);
        if (devInfo == new IntPtr(-1)) return list;

        try
        {
            var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint idx = 0; SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx, ref iface); idx++)
            {
                SetupDiGetDeviceInterfaceDetail(devInfo, ref iface, IntPtr.Zero, 0, out int reqSize, IntPtr.Zero);
                if (reqSize <= 4) continue;
                var detailBuf = Marshal.AllocHGlobal(reqSize);
                try
                {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(devInfo, ref iface, detailBuf, reqSize, out _, IntPtr.Zero))
                    {
                        string path = Marshal.PtrToStringUni(detailBuf + 4) ?? "";
                        if (path.IndexOf("vid_046d", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using var h = OpenHid(path);
                        if (h == null || h.IsInvalid) continue;
                        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(h, ref attr) || attr.VendorID != LOGITECH_VID) continue;

                        string prodName = ReadProductString(h);
                        var prodLower = prodName.ToLowerInvariant();
                        BudsModelInfo? model = null;
                        if (G733_PIDS.Contains(attr.ProductID)) model = ModelCatalog.ById("LOGITECH_G733");
                        else if (attr.ProductID == G435_PID) model = ModelCatalog.ById("LOGITECH_G435");
                        else if (prodLower.Contains("zone vibe"))
                        {
                            model = prodLower.Contains("100") ? ModelCatalog.ById("LOGITECH_ZONE_VIBE_100")
                                : prodLower.Contains("125") ? ModelCatalog.ById("LOGITECH_ZONE_VIBE_125")
                                : prodLower.Contains("130") ? ModelCatalog.ById("LOGITECH_ZONE_VIBE_130")
                                : ModelCatalog.ById("LOGITECH_ZONE_VIBE_WIRELESS");
                        }
                        else if (ZONE_VIBE_PIDS.Contains(attr.ProductID) || prodLower.Contains("zone receiver"))
                        {
                            model = ModelCatalog.ById("LOGITECH_ZONE_VIBE_WIRELESS");
                        }

                        if (model != null) list.Add(new HidDeviceEntry(path, attr.ProductID, prodName, model));
                    }
                }
                finally { Marshal.FreeHGlobal(detailBuf); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(devInfo); }
        return list;
    }

    private static string ReadProductString(SafeFileHandle h)
    {
        var sb = new StringBuilder(128);
        return HidD_GetProductString(h, sb, (uint)(sb.Capacity * 2)) ? sb.ToString().Trim() : "";
    }

    private static SafeFileHandle? OpenHid(string path)
    {
        var h = CreateFile(path, 0xC0000000, 0x03, IntPtr.Zero, 3, 0, IntPtr.Zero);
        return h.IsInvalid ? null : h;
    }

    private static bool WriteHid(SafeFileHandle h, byte[] data) => WriteFile(h, data, (uint)data.Length, out _, IntPtr.Zero);

    private static bool ReadHid(SafeFileHandle h, out byte[] data, int size)
    {
        data = new byte[size];
        return ReadFile(h, data, (uint)size, out uint read, IntPtr.Zero) && read > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid hidGuid);
    [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attr);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)] private static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder buf, uint bufLen);
    [DllImport("hid.dll")] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
    [DllImport("hid.dll")] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr devInfo, IntPtr devInfoData, ref Guid guid, uint idx, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr devInfo, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int detailSize, out int reqSize, IntPtr devData);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfo);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string fileName, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(SafeFileHandle h, byte[] buf, uint toWrite, out uint written, IntPtr ovl);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(SafeFileHandle h, byte[] buf, uint toRead, out uint read, IntPtr ovl);
}
