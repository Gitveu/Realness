using System.IO;
using System.Runtime.InteropServices;
using RealnessDesktop.Models;

namespace RealnessDesktop.Transport;

/// <summary>
/// Native Win32 Bluetooth Classic device enumerator (bthprops.cpl) and RFCOMM SPP client (ws2_32.dll).
/// Zero third-party NuGet dependencies — works out-of-the-box on Windows 10 / 11 x64.
/// </summary>
public sealed class WindowsBluetoothTransport : IDisposable
{
    private const int AF_BTH = 32;
    private const int SOCK_STREAM = 1;
    private const int BTHPROTO_RFCOMM = 3;
    private const int FIONBIO = unchecked((int)0x8004667E);

    private IntPtr _socket = new(-1);
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private readonly object _sendLock = new();
    private static bool _wsaStarted;

    public bool IsConnected => _socket != new IntPtr(-1) && _socket != IntPtr.Zero;
    public event Action<byte[]>? BytesReceived;
    public event Action<string>? Disconnected;

    public static IReadOnlyList<DiscoveredDevice> EnumeratePairedDevices()
    {
        var list = new List<DiscoveredDevice>();
        var searchParams = new BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
            fReturnAuthenticated = true,
            fReturnRemembered = true,
            fReturnUnknown = false,
            fReturnConnected = true,
            fIssueInquiry = false,
            cTimeoutMultiplier = 0,
            hRadio = IntPtr.Zero
        };

        var info = new BLUETOOTH_DEVICE_INFO
        {
            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>()
        };

        var findHandle = BluetoothFindFirstDevice(ref searchParams, ref info);
        if (findHandle == IntPtr.Zero) return list;

        try
        {
            do
            {
                var name = (info.szName ?? "").TrimEnd('\0').Trim();
                if (string.IsNullOrEmpty(name)) name = FormatMac(info.Address);
                var mac = FormatMac(info.Address);
                var model = ModelCatalog.DetectByName(name);
                list.Add(new DiscoveredDevice(name, mac, info.Address, info.fConnected, false, model));

                info = new BLUETOOTH_DEVICE_INFO
                {
                    dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>()
                };
            }
            while (BluetoothFindNextDevice(findHandle, ref info));
        }
        finally
        {
            BluetoothFindDeviceClose(findHandle);
        }

        // Connected & supported devices first
        return list
            .OrderByDescending(d => d.IsConnected)
            .ThenByDescending(d => d.AutoModel.Family != ProtocolFamily.BtStandard)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static Guid[] GetCandidateUuids(BudsModelInfo model)
    {
        var stdSpp = new Guid("00001101-0000-1000-8000-00805F9B34FB");
        return model.Family switch
        {
            ProtocolFamily.RealmeTl => model.IsOppoOrOnePlus
                ? [new("00001107-D102-11E1-9B23-00025B00A5A5"), new("0000079A-D102-11E1-9B23-00025B00A5A5"), stdSpp]
                : [new("0000079A-D102-11E1-9B23-00025B00A5A5"), new("00001107-D102-11E1-9B23-00025B00A5A5"), stdSpp],
            ProtocolFamily.HuaweiSpp => model.HuaweiPrivateUuid
                ? [new("96CC203E-5068-46AD-B32D-E316F5E069BA"), stdSpp]
                : [stdSpp, new("96CC203E-5068-46AD-B32D-E316F5E069BA")],
            ProtocolFamily.HonorChoiceSpp => [stdSpp, new("96CC203E-5068-46AD-B32D-E316F5E069BA")],
            ProtocolFamily.NothingSpp => [new("AEAC4A03-DFF5-498F-843A-34487CF133EB"), stdSpp],
            ProtocolFamily.GalaxyBudsSpp => model.IsGalaxyLegacy
                ? [new("00001102-0000-1000-8000-00805F9B34FD"), stdSpp]
                : model.IsGalaxyPlus
                    ? [stdSpp, new("2E73A4AD-332D-41FC-90E2-16BEF06523F2")]
                    : [new("2E73A4AD-332D-41FC-90E2-16BEF06523F2"), stdSpp],
            ProtocolFamily.SonyMdrSpp => [new("956C7B26-D49A-4BA8-B03F-B17D393CB6E2"), new("96CC203E-5068-46AD-B32D-E316F5E069BA"), stdSpp],
            ProtocolFamily.XiaomiSpp => [new("0000FD2D-0000-1000-8000-00805F9B34FB"), stdSpp],
            ProtocolFamily.SennheiserGaiaSpp => [new("A2129FF3-081B-4C45-8AFE-469D9C4842EC"), stdSpp],
            ProtocolFamily.PixelBudsSpp => [new("25E97FF7-24CE-4C4C-8951-F764A708F7B5"), stdSpp],
            ProtocolFamily.AirohaRace => [new("00000000-0000-0000-0099-AABBCCDDEEFF"), stdSpp],
            ProtocolFamily.JieliRcsp => [new("FE010000-1234-5678-ABCD-00805F9B34FB"), stdSpp],
            _ => [stdSpp]
        };
    }

    public async Task<(bool Ok, string Detail)> ConnectAsync(ulong btAddr, BudsModelInfo model, Action<string> log, CancellationToken ct = default)
    {
        Disconnect();
        EnsureWsaStarted();

        var uuids = GetCandidateUuids(model);
        foreach (var uuid in uuids)
        {
            if (ct.IsCancellationRequested) break;
            log($"RFCOMM connect {FormatMac(btAddr)} UUID={uuid}...");
            var sock = await Task.Run(() => TryConnectSingle(btAddr, uuid, 4500), ct);
            if (sock != new IntPtr(-1))
            {
                _socket = sock;
                StartReader();
                return (true, $"RFCOMM SPP ({uuid})");
            }
        }
        return (false, "RFCOMM connection refused or timed out");
    }

    private static IntPtr TryConnectSingle(ulong btAddr, Guid serviceUuid, int timeoutMs)
    {
        var sock = socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
        if (sock == new IntPtr(-1)) return new IntPtr(-1);

        try
        {
            uint nonBlocking = 1;
            ioctlsocket(sock, FIONBIO, ref nonBlocking);

            var addr = new SOCKADDR_BTH
            {
                addressFamily = AF_BTH,
                btAddr = btAddr,
                serviceClassId = serviceUuid,
                port = 0
            };

            int res = connect(sock, ref addr, Marshal.SizeOf<SOCKADDR_BTH>());
            if (res == 0)
            {
                uint blocking = 0;
                ioctlsocket(sock, FIONBIO, ref blocking);
                return sock;
            }

            int err = WSAGetLastError();
            if (err != 10035 && err != 10036) // WSAEWOULDBLOCK / WSAEINPROGRESS
            {
                closesocket(sock);
                return new IntPtr(-1);
            }

            var writeSet = new FD_SET { fd_count = 1, fd_array = new IntPtr[64] };
            writeSet.fd_array[0] = sock;
            var errSet = new FD_SET { fd_count = 1, fd_array = new IntPtr[64] };
            errSet.fd_array[0] = sock;
            var tv = new TIMEVAL { tv_sec = timeoutMs / 1000, tv_usec = (timeoutMs % 1000) * 1000 };

            int sel = select(0, IntPtr.Zero, ref writeSet, ref errSet, ref tv);
            if (sel > 0 && writeSet.fd_count > 0 && errSet.fd_count == 0)
            {
                uint blocking = 0;
                ioctlsocket(sock, FIONBIO, ref blocking);
                return sock;
            }

            closesocket(sock);
            return new IntPtr(-1);
        }
        catch
        {
            closesocket(sock);
            return new IntPtr(-1);
        }
    }

    public bool Send(byte[] data)
    {
        if (!IsConnected || data.Length == 0) return false;
        lock (_sendLock)
        {
            if (!IsConnected) return false;
            int total = 0;
            while (total < data.Length)
            {
                int sent = send(_socket, data, data.Length - total, 0);
                if (sent <= 0) return false;
                total += sent;
                if (total < data.Length)
                {
                    var rem = new byte[data.Length - total];
                    Buffer.BlockCopy(data, total, rem, 0, rem.Length);
                    data = rem;
                    total = 0;
                }
            }
            return true;
        }
    }

    private void StartReader()
    {
        _readCts?.Cancel();
        _readCts = new CancellationTokenSource();
        var token = _readCts.Token;
        var sock = _socket;

        _readTask = Task.Run(() =>
        {
            var buf = new byte[2048];
            try
            {
                while (!token.IsCancellationRequested && sock == _socket && IsConnected)
                {
                    int n = recv(sock, buf, buf.Length, 0);
                    if (n <= 0) break;
                    var slice = new byte[n];
                    Buffer.BlockCopy(buf, 0, slice, 0, n);
                    BytesReceived?.Invoke(slice);
                }
            }
            catch { }
            finally
            {
                if (!token.IsCancellationRequested && sock == _socket)
                {
                    Disconnect();
                    Disconnected?.Invoke("RFCOMM link closed");
                }
            }
        }, token);
    }

    public void Disconnect()
    {
        _readCts?.Cancel();
        _readCts = null;
        var sock = _socket;
        _socket = new IntPtr(-1);
        if (sock != new IntPtr(-1) && sock != IntPtr.Zero)
        {
            try { shutdown(sock, 2); } catch { }
            try { closesocket(sock); } catch { }
        }
    }

    public void Dispose() => Disconnect();

    public static string FormatMac(ulong addr)
    {
        return string.Join(":", Enumerable.Range(0, 6).Select(i => $"{(addr >> (8 * (5 - i))) & 0xFF:X2}"));
    }

    public static readonly Guid HandsFreeServiceUuid = new("0000111E-0000-1000-8000-00805F9B34FB");
    public static readonly Guid HeadsetServiceUuid = new("00001108-0000-1000-8000-00805F9B34FB");

    /// <summary>
    /// Checks whether Windows Hands-Free Telephony (HFP / HSP) service is currently enabled for a paired Bluetooth device.
    /// Returns null if the device cannot be queried.
    /// </summary>
    public static bool? IsHandsFreeEnabled(ulong btAddr)
    {
        var info = new BLUETOOTH_DEVICE_INFO
        {
            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>(),
            Address = btAddr
        };
        if (BluetoothGetDeviceInfo(IntPtr.Zero, ref info) != 0) return null;

        uint count = 32;
        var guids = new Guid[count];
        uint err = BluetoothEnumerateInstalledServices(IntPtr.Zero, ref info, ref count, guids);
        if (err == 234 && count > 0) // ERROR_MORE_DATA
        {
            guids = new Guid[count];
            err = BluetoothEnumerateInstalledServices(IntPtr.Zero, ref info, ref count, guids);
        }
        if (err != 0) return null;

        for (int i = 0; i < count; i++)
        {
            if (guids[i] == HandsFreeServiceUuid || guids[i] == HeadsetServiceUuid)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Enables or disables Windows Hands-Free Telephony (HFP 0x111E + HSP 0x1108) for the given Bluetooth device.
    /// Returns (Ok, NeedsElevation, ErrorCode).
    /// </summary>
    public static (bool Ok, bool NeedsElevation, uint ErrorCode) SetHandsFreeState(ulong btAddr, bool enabled)
    {
        var info = new BLUETOOTH_DEVICE_INFO
        {
            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>(),
            Address = btAddr
        };
        uint lookupErr = BluetoothGetDeviceInfo(IntPtr.Zero, ref info);
        if (lookupErr != 0) return (false, false, lookupErr);

        uint flag = enabled ? 1u : 0u; // BLUETOOTH_SERVICE_ENABLE / BLUETOOTH_SERVICE_DISABLE
        var hfp = HandsFreeServiceUuid;
        uint errHfp = BluetoothSetServiceState(IntPtr.Zero, ref info, ref hfp, flag);

        // Also mirror HSP (Headset Profile) if present — ignore ERROR_SERVICE_DOES_NOT_EXIST / ERROR_NOT_FOUND
        var hsp = HeadsetServiceUuid;
        uint errHsp = BluetoothSetServiceState(IntPtr.Zero, ref info, ref hsp, flag);

        if (errHfp == 5 || errHsp == 5) // ERROR_ACCESS_DENIED
            return (false, true, 5);

        bool ok = errHfp == 0 || errHsp == 0;
        return (ok, false, ok ? 0u : errHfp);
    }

    private static void EnsureWsaStarted()
    {
        if (_wsaStarted) return;
        var data = new WSAData();
        if (WSAStartup(0x0202, out data) == 0) _wsaStarted = true;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
    {
        public uint dwSize;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BLUETOOTH_DEVICE_INFO
    {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
        public SYSTEMTIME stLastSeen;
        public SYSTEMTIME stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SOCKADDR_BTH
    {
        public ushort addressFamily;
        public ulong btAddr;
        public Guid serviceClassId;
        public uint port;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WSAData
    {
        public ushort wVersion;
        public ushort wHighVersion;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 400)] public byte[] raw;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FD_SET
    {
        public uint fd_count;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public IntPtr[] fd_array;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TIMEVAL
    {
        public int tv_sec;
        public int tv_usec;
    }

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothGetDeviceInfo(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothEnumerateInstalledServices(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO pbtdi, ref uint pcServices, [Out] Guid[] pGuidServices);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO pbtdi, ref Guid pGuidService, uint dwServiceFlags);

    [DllImport("ws2_32.dll")]
    private static extern int WSAStartup(ushort wVersionRequested, out WSAData lpWSAData);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern IntPtr socket(int af, int type, int protocol);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int connect(IntPtr s, ref SOCKADDR_BTH name, int namelen);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int send(IntPtr s, byte[] buf, int len, int flags);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int recv(IntPtr s, byte[] buf, int len, int flags);

    [DllImport("ws2_32.dll")]
    private static extern int shutdown(IntPtr s, int how);

    [DllImport("ws2_32.dll")]
    private static extern int closesocket(IntPtr s);

    [DllImport("ws2_32.dll")]
    private static extern int ioctlsocket(IntPtr s, int cmd, ref uint argp);

    [DllImport("ws2_32.dll")]
    private static extern int select(int nfds, IntPtr readfds, ref FD_SET writefds, ref FD_SET exceptfds, ref TIMEVAL timeout);

    [DllImport("ws2_32.dll")]
    private static extern int WSAGetLastError();
}
