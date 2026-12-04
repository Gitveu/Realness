using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using RealnessDesktop.Models;

namespace RealnessDesktop.Protocols;

/// <summary>
/// Unified protocol engine for all 19 Bluetooth Classic RFCOMM SPP protocol families
/// (including Logitech Centurion SPP for Zone Vibe 100/125/130/Wireless).
/// </summary>
public sealed class ProtocolEngine
{
    private readonly BudsModelInfo _model;
    private readonly Action<byte[]> _send;
    private readonly Action<string> _log;
    private readonly Action _stateChanged;
    private readonly object _bufLock = new();

    private byte[] _rxBuf = Array.Empty<byte>();
    private int _seq = 1;
    private int _pixelChannel = 18;
    private bool _xiaomiAuthed;
    private byte[]? _lastSoundcoreBody;
    private int _sonySeq;

    // Logitech Centurion dynamic feature discovery state
    private int _centurionSwId = 1;
    private readonly ConcurrentDictionary<int, int> _centFeatToIdx = new();
    private readonly ConcurrentDictionary<int, int> _centIdxToFeat = new();
    private readonly ConcurrentDictionary<int, int> _centPendingDisc = new();

    public BudsState State { get; } = new();

    public ProtocolEngine(BudsModelInfo model, Action<byte[]> send, Action<string> log, Action stateChanged)
    {
        _model = model;
        _log = log;
        _stateChanged = stateChanged;
        _send = bytes =>
        {
            if (bytes is { Length: > 0 })
                _log($"TX [{bytes.Length}B]: {ToHex(bytes)}");
            send(bytes);
        };
    }

    private static string ToHex(byte[] data, int max = 32)
    {
        if (data.Length == 0) return "";
        int n = Math.Min(data.Length, max);
        var sb = new StringBuilder(n * 3 + 4);
        for (int i = 0; i < n; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(data[i].ToString("X2"));
        }
        if (data.Length > max) sb.Append(" ...");
        return sb.ToString();
    }

    public void SendStartupQueries()
    {
        switch (_model.Family)
        {
            case ProtocolFamily.RealmeTl:
                _send(BuildRealmeTl(0x0201, [0x01]));
                _send(BuildRealmeTl(0x0201, [0x02]));
                _send(BuildRealmeTl(0x0201, [0x03]));
                _send(BuildRealmeTl(0x0201, [0x05]));
                _send(BuildRealmeTl(0x0106));
                _send(BuildRealmeTl(0x010C, [0x01, 0x01]));
                _send(BuildRealmeTl(0x010F));
                _send(BuildRealmeTl(0x0128)); // L/R usage time stats
                if (_model.SupportsAutoPlayPause) _send(BuildRealmeTl(0x010D, [0x01, 0x04]));
                if (_model.SupportsGameMode) _send(BuildRealmeTl(0x010D, [0x01, 0x06]));
                if (_model.SupportsAutoAnswer) _send(BuildRealmeTl(0x010D, [0x01, 0x08]));
                if (_model.SupportsDualConnection) _send(BuildRealmeTl(0x010D, [0x01, 0x11]));
                if (_model.SupportsHighQualityAudio) _send(BuildRealmeTl(0x010D, [0x01, 0x18]));
                if (_model.SupportsSpatialAudio) _send(BuildRealmeTl(0x010D, [0x01, 0x1B]));
                if (_model.SupportsDynamicAudio) _send(BuildRealmeTl(0x010D, [0x01, 0x1D]));
                break;

            case ProtocolFamily.HuaweiSpp:
                _send(BuildHuawei(0x0108, 1, 2, 3));
                _send(BuildHuawei(0x2B2A, 1, 2));
                _send(BuildHuawei(0x2B4A, 1, 2, 3, 4, 5, 6, 7, 8));
                _send(BuildHuawei(0x2B11, 1));
                _send(BuildHuawei(0x2B6C, 2));
                _send(BuildHuawei(0x2BA3, 1));
                _send(BuildHuawei(0x2B2F, 1));
                break;

            case ProtocolFamily.HonorChoiceSpp:
                _send(BuildHuawei(0x0108, 1, 2, 3));
                _send(BuildHuawei(0x2B2A, 1, 2));
                break;

            case ProtocolFamily.NothingSpp:
                _send(BuildNothing(0xC006));
                _send(BuildNothing(0xC007));
                _send(BuildNothing(0xC01E));
                _send(BuildNothing(_model.NothingListeningModeEq ? 0xC050 : 0xC01F));
                _send(BuildNothing(0xC00E));
                _send(BuildNothing(0xC041));
                _send(BuildNothing(0xC04E));
                _send(BuildNothing(0xC04F));
                break;

            case ProtocolFamily.GalaxyBudsSpp:
                _send(BuildGalaxy(0x88, [0x01, 0x02, 0x22], _model.IsGalaxyLegacy));
                break;

            case ProtocolFamily.SonyMdrSpp:
                _sonySeq = 0;
                _send(BuildSony(0x0C, _sonySeq, [0x22, _model.IsSingleBattery ? (byte)0x00 : (byte)0x01]));
                _send(BuildSony(0x0C, _sonySeq, [0x66, 0x17]));
                _send(BuildSony(0x0C, _sonySeq, [0x56, 0x01]));
                _send(BuildSony(0x0C, _sonySeq, [0xE6, 0x00]));
                break;

            case ProtocolFamily.BoseBmapSpp:
                _send(BuildBose(9, 2, 2, [0x01, 0x37]));
                _send(BuildBose(2, 2, 1));
                _send(BuildBose(1, _model.IsBoseAnr ? (byte)6 : (byte)5, 1));
                _send(BuildBose(1, 7, 1));
                _send(BuildBose(1, 10, 1));
                _send(BuildBose(1, 11, 1));
                _send(BuildBose(1, 4, 1));
                _send(BuildBose(1, 24, 1));
                _send(BuildBose(1, 27, 1));
                _send(BuildBose(31, 10, 1));
                break;

            case ProtocolFamily.SoundcoreSpp:
                _send(BuildSoundcore(0x0101));
                break;

            case ProtocolFamily.XiaomiSpp:
                _xiaomiAuthed = false;
                _send(BuildXiaomiAuthStart());
                break;

            case ProtocolFamily.SennheiserGaiaSpp:
                _send(BuildSennheiser(0x0603));
                _send(BuildSennheiser(0x0602));
                _send(BuildSennheiser(0x1A05));
                _send(BuildSennheiser(0x1A03));
                _send(BuildSennheiser(0x1A01, [0x01]));
                _send(BuildSennheiser(0x1805));
                _send(BuildSennheiser(0x1003, [0x00]));
                _send(BuildSennheiser(0x080D));
                _send(BuildSennheiser(0x080B));
                _send(BuildSennheiser(0x1607));
                _send(BuildSennheiser(0x3605));
                _send(BuildSennheiser(0x3603));
                _send(BuildSennheiser(0x060B));
                _send(BuildSennheiser(0x0601));
                break;

            case ProtocolFamily.JabraSpp:
                _send(BuildJabra(0x40, 0x1202));
                _send(BuildJabra(0x40, 0x13BE, [0x01]));
                _send(BuildJabra(0x40, 0x1387));
                _send(BuildJabra(0x40, 0x137C));
                _send(BuildJabra(0x40, 0x1390));
                _send(BuildJabra(0x40, 0x137E));
                break;

            case ProtocolFamily.PixelBudsSpp:
                foreach (int ch in new[] { 18, 19, 21, 23, 24, 26 })
                {
                    _send(BuildPixelRpc(ch, Hash65599("GetSoftwareInfo")));
                    _send(BuildPixelRpc(ch, Hash65599("SubscribeRuntimeInfo")));
                }
                break;

            case ProtocolFamily.LogitechCenturion:
                _centFeatToIdx.Clear();
                _centIdxToFeat.Clear();
                _centPendingDisc.Clear();
                foreach (int fid in new[] { 0x0101, 0x0104, 0x0108, 0x0201, 0x0500, 0x0502, 0x060E, 0x060F, 0x0618 })
                {
                    int sw = NextCenturionSwId();
                    _centPendingDisc[sw] = fid;
                    _send(BuildCenturionSpp(0x00, 0x0, sw, [(byte)(fid >> 8), (byte)(fid & 0xFF)]));
                }
                break;

            case ProtocolFamily.EdifierSpp:
                _send(BuildEdifier(0xD0));
                _send(BuildEdifier(0xC1));
                _send(BuildEdifier(0x08));
                break;

            case ProtocolFamily.SoundPeatsSpp:
                _send(BuildSoundPeats(0x0306));
                _send(BuildSoundPeats(0x0307));
                _send(BuildSoundPeats(0x0323));
                _send(BuildSoundPeats(0x0310));
                _send(BuildSoundPeats(0x030E));
                _send(BuildSoundPeats(0x030C));
                _send(BuildSoundPeats(0x0314));
                _send(BuildSoundPeats(0x0338));
                break;

            case ProtocolFamily.OneMoreSpp:
                _send(BuildOneMore(0x004D, NextSeq(), [0x01]));
                _send(BuildOneMore(0x004E, NextSeq()));
                _send(BuildOneMore(0x005F, NextSeq()));
                _send(BuildOneMore(0x006A, NextSeq()));
                _send(BuildOneMore(0x006C, NextSeq()));
                _send(BuildOneMore(0x0077, NextSeq()));
                _send(BuildOneMore(0x0083, NextSeq()));
                _send(BuildOneMore(0x0063, NextSeq()));
                break;

            case ProtocolFamily.EarFunSpp:
                if (_model.IsEarFunQcc)
                {
                    _send(BuildEarFunQcc(0x06)); _send(BuildEarFunQcc(0x07)); _send(BuildEarFunQcc(0x17));
                    _send(BuildEarFunQcc(0x15)); _send(BuildEarFunQcc(0x13)); _send(BuildEarFunQcc(0x26));
                }
                else
                {
                    _send(BuildEarFunEf(0x1014)); _send(BuildEarFunEf(0x1018)); _send(BuildEarFunEf(0x2080));
                    _send(BuildEarFunEf(0x2030)); _send(BuildEarFunEf(0x2140)); _send(BuildEarFunEf(0x2190));
                }
                break;

            case ProtocolFamily.AirohaRace:
                _send(BuildAiroha(0x0CD6, [0x00]));
                _send(BuildAiroha(0x0CD6, [0x01]));
                _send(BuildAiroha(0x1200, [0x0A]));
                break;

            case ProtocolFamily.HuilianSpp:
                _send(BuildHuilian(0x09)); _send(BuildHuilian(0x59)); _send(BuildHuilian(0x52));
                _send(BuildHuilian(0x55)); _send(BuildHuilian(0x5E));
                break;

            case ProtocolFamily.JieliRcsp:
                _send([0xFE, 0xDC, 0xBA, 0xC0, 0x06, 0x00, 0x02, 0x00, 0x01, 0xEF]);
                var rand = new byte[17];
                var r16 = new byte[16];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(r16);
                Buffer.BlockCopy(r16, 0, rand, 1, 16);
                _send(rand);
                break;
        }
    }

    public void PollBattery()
    {
        switch (_model.Family)
        {
            case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0106)); break;
            case ProtocolFamily.HuaweiSpp:
            case ProtocolFamily.HonorChoiceSpp: _send(BuildHuawei(0x0108, 1, 2, 3)); break;
            case ProtocolFamily.NothingSpp: _send(BuildNothing(0xC007)); break;
            case ProtocolFamily.SonyMdrSpp: _send(BuildSony(0x0C, _sonySeq, [0x22, _model.IsSingleBattery ? (byte)0x00 : (byte)0x01])); break;
            case ProtocolFamily.BoseBmapSpp: _send(BuildBose(2, 2, 1)); break;
            case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(0x0101)); break;
            case ProtocolFamily.XiaomiSpp when _xiaomiAuthed: _send(BuildXiaomiReq(0x02, [0xFF, 0xFF, 0xFF, 0xFF])); break;
            case ProtocolFamily.SennheiserGaiaSpp: _send(BuildSennheiser(0x0603)); break;
            case ProtocolFamily.JabraSpp: _send(BuildJabra(0x40, 0x1202)); break;
            case ProtocolFamily.LogitechCenturion:
                if (_centFeatToIdx.TryGetValue(0x0104, out int batIdx))
                    _send(BuildCenturionSpp(batIdx, 0x0, NextCenturionSwId()));
                break;
            case ProtocolFamily.EdifierSpp: _send(BuildEdifier(0xD0)); break;
            case ProtocolFamily.SoundPeatsSpp:
                _send(BuildSoundPeats(0x0306)); _send(BuildSoundPeats(0x0307)); _send(BuildSoundPeats(0x0323));
                break;
            case ProtocolFamily.OneMoreSpp: _send(BuildOneMore(0x004E, NextSeq())); break;
            case ProtocolFamily.EarFunSpp:
                if (_model.IsEarFunQcc) { _send(BuildEarFunQcc(0x06)); _send(BuildEarFunQcc(0x07)); }
                else { _send(BuildEarFunEf(0x1014)); _send(BuildEarFunEf(0x1018)); }
                break;
            case ProtocolFamily.AirohaRace:
                _send(BuildAiroha(0x0CD6, [0x00])); _send(BuildAiroha(0x0CD6, [0x01]));
                break;
            case ProtocolFamily.HuilianSpp: _send(BuildHuilian(0x09)); break;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    // SETTERS
    // ═════════════════════════════════════════════════════════════════════════

    public void SetAncMode(AncMode mode)
    {
        State.AncMode = mode;
        _log($"Action: SetAncMode({mode})");
        switch (_model.Family)
        {
            case ProtocolFamily.RealmeTl:
                _send(BuildRealmeTl(0x0404, [0x01, 0x01, mode switch { AncMode.NoiseReduction => (byte)0x08, AncMode.Adaptive => (byte)0x08, AncMode.Transparency => (byte)0x02, _ => (byte)0x01 }]));
                break;
            case ProtocolFamily.HuaweiSpp:
                if (mode == AncMode.Adaptive)
                    _send(BuildHuaweiPairs(0x2B04, [(1, [0x01, 0x03])]));
                else
                {
                    byte b = mode switch { AncMode.Off => 0x00, AncMode.NoiseReduction => 0x01, AncMode.Transparency => 0x02, _ => 0x01 };
                    _send(BuildHuaweiPairs(0x2B04, [(1, [b, (byte)(b == 0 ? 0x00 : 0xFF)])]));
                }
                break;
            case ProtocolFamily.HonorChoiceSpp:
                _send(BuildHuaweiPairs(0x2B04, [(1, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)2, _ => (byte)1 }])]));
                break;
            case ProtocolFamily.NothingSpp:
                byte nc = mode switch { AncMode.Off => 0x05, AncMode.Transparency => 0x07, AncMode.Adaptive => 0x04, _ => LevelToNothing(State.AncLevel) };
                _send(BuildNothing(0xF00F, [0x01, nc, 0x00]));
                break;
            case ProtocolFamily.GalaxyBudsSpp:
                if (_model.IsGalaxyLegacy) _send(BuildGalaxy(0x80, [(byte)(mode == AncMode.Transparency ? 1 : 0)], true));
                else if (_model.IsGalaxyPlus) _send(BuildGalaxy(0x80, [(byte)(mode == AncMode.Transparency ? 1 : 0)], false));
                else _send(BuildGalaxy(0x78, [mode switch { AncMode.Off => (byte)0, AncMode.NoiseReduction => (byte)1, AncMode.Transparency => (byte)2, AncMode.Adaptive => (byte)(_model.SupportsAdaptiveAnc ? 3 : 1), _ => (byte)0 }], false));
                break;
            case ProtocolFamily.SonyMdrSpp:
                byte lvl = (byte)Compat.Clamp(State.AmbientVolume ?? 16, 1, 20);
                byte asmMode = (byte)(State.FocusOnVoice == true ? 1 : 0);
                byte[] sonyP = mode switch
                {
                    AncMode.Off => [0x68, 0x17, 0x01, 0x00, 0x00, 0x00, 0x00],
                    AncMode.Transparency => [0x68, 0x17, 0x01, 0x01, 0x01, asmMode, lvl],
                    _ => [0x68, 0x17, 0x01, 0x01, 0x00, 0x00, 0x00]
                };
                _send(BuildSony(0x0C, _sonySeq, sonyP));
                break;
            case ProtocolFamily.BoseBmapSpp:
                if (_model.IsBoseAnr)
                    _send(BuildBose(1, 6, 2, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)3, _ => (byte)1 }]));
                else
                    _send(BuildBose(1, 5, 2, [mode switch { AncMode.Off => (byte)11, AncMode.Transparency => (byte)10, _ => (byte)0 }, (byte)(mode == AncMode.Off ? 0 : 1)]));
                break;
            case ProtocolFamily.SoundcoreSpp:
                byte amb = mode switch { AncMode.Transparency => 0x01, AncMode.Off => 0x02, _ => 0x00 };
                var body = _lastSoundcoreBody is { Length: >= 4 } ? (byte[])_lastSoundcoreBody.Clone() : new byte[] { amb, 0x00, 0x01, 0x00 };
                body[0] = amb;
                if (_model.SupportsAdaptiveAnc) body[1] = (byte)(mode == AncMode.Adaptive ? 0x01 : 0x00);
                _send(BuildSoundcore(0x0681, body));
                break;
            case ProtocolFamily.XiaomiSpp:
                if (mode == AncMode.Adaptive) _send(BuildXiaomiSetCfg(0x0025, [0x01]));
                else
                {
                    if (_model.SupportsAdaptiveAnc) _send(BuildXiaomiSetCfg(0x0025, [0x00]));
                    _send(BuildXiaomiReq(0x08, [mode switch { AncMode.Off => (byte)0, AncMode.NoiseReduction => (byte)1, AncMode.Transparency => (byte)2, _ => (byte)1 }]));
                }
                break;
            case ProtocolFamily.SennheiserGaiaSpp:
                if (mode == AncMode.Adaptive)
                {
                    _send(BuildSennheiser(0x1A04, [0x01]));
                    _send(BuildSennheiser(0x1804, [0x00]));
                    _send(BuildSennheiser(0x1A00, [0x03, 0x01]));
                }
                else if (mode == AncMode.Transparency)
                {
                    _send(BuildSennheiser(0x1A04, [0x00]));
                    _send(BuildSennheiser(0x1804, [0x01]));
                }
                else
                {
                    _send(BuildSennheiser(0x1804, [0x00]));
                    _send(BuildSennheiser(0x1A04, [(byte)(mode == AncMode.NoiseReduction ? 0x01 : 0x00)]));
                    if (mode == AncMode.NoiseReduction) _send(BuildSennheiser(0x1A00, [0x03, 0x00]));
                }
                break;
            case ProtocolFamily.JabraSpp:
                _send(BuildJabra(0x80, 0x13BE, [0x01, mode switch { AncMode.Off => (byte)1, AncMode.Transparency => (byte)2, _ => (byte)4 }]));
                _send(BuildJabra(0x80, 0x1387, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)3, _ => (byte)1 }]));
                break;
            case ProtocolFamily.PixelBudsSpp:
                long pVal = mode switch { AncMode.Off => 1L, AncMode.NoiseReduction => 2L, AncMode.Transparency => 3L, AncMode.Adaptive => _model.SupportsAdaptiveAnc ? 4L : 2L, _ => 2L };
                _send(BuildPixelWriteSetting(_pixelChannel, 13, pVal));
                break;
            case ProtocolFamily.LogitechCenturion:
                if (_centFeatToIdx.TryGetValue(0x0500, out int ancIdx))
                {
                    byte code = mode switch { AncMode.Off => 0, AncMode.NoiseReduction => 1, AncMode.Transparency => 2, AncMode.Adaptive => 4, _ => 0 };
                    _send(BuildCenturionSpp(ancIdx, 0x5, NextCenturionSwId(), [code]));
                }
                break;
            case ProtocolFamily.EdifierSpp:
                _send(BuildEdifier(0xC1, [mode switch { AncMode.Off => (byte)1, AncMode.Transparency => (byte)3, _ => (byte)2 }, 0x00]));
                break;
            case ProtocolFamily.SoundPeatsSpp:
                _send(BuildSoundPeats(0x0311, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)2, _ => (byte)1 }]));
                break;
            case ProtocolFamily.OneMoreSpp:
                _send(BuildOneMore(0x005E, NextSeq(), [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)3, AncMode.Adaptive => (byte)7, _ => (byte)1 }]));
                break;
            case ProtocolFamily.EarFunSpp:
                if (_model.IsEarFunQcc) _send(BuildEarFunQcc(0x14, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)2, _ => (byte)1 }]));
                else _send(BuildEarFunEf(0x2085, [mode switch { AncMode.Off => (byte)1, AncMode.Transparency => (byte)2, _ => (byte)4 }]));
                break;
            case ProtocolFamily.AirohaRace:
                _send(BuildAiroha(0x1200, mode switch { AncMode.Off => [0x01], AncMode.Transparency => [0x00, 0x04, 0x01], _ => [0x00, 0x01, 0x00] }));
                break;
            case ProtocolFamily.HuilianSpp:
                _send(BuildHuilian(0x69, [mode switch { AncMode.Off => (byte)0, AncMode.Transparency => (byte)2, AncMode.Adaptive => (byte)5, _ => (byte)1 }]));
                break;
        }
        _stateChanged();
    }

    public void SetAncLevel(AncLevel level)
    {
        State.AncLevel = level;
        switch (_model.Family)
        {
            case ProtocolFamily.HuaweiSpp:
                _send(BuildHuaweiPairs(0x2B04, [(1, [0x01, level switch { AncLevel.Comfort => (byte)1, AncLevel.General => (byte)0, AncLevel.Ultra => (byte)2, _ => (byte)3 }])]));
                break;
            case ProtocolFamily.NothingSpp:
                _send(BuildNothing(0xF00F, [0x01, LevelToNothing(level), 0x00]));
                break;
            case ProtocolFamily.GalaxyBudsSpp:
                if (level == AncLevel.Dynamic && _model.SupportsAdaptiveAnc) _send(BuildGalaxy(0x78, [0x03], false));
                else _send(BuildGalaxy(0x83, [(byte)(level == AncLevel.Comfort ? 0x00 : 0x01)], false));
                break;
            case ProtocolFamily.BoseBmapSpp:
                _send(BuildBose(1, 5, 2, [level switch { AncLevel.Comfort => (byte)6, AncLevel.General => (byte)3, _ => (byte)0 }, 0x01]));
                break;
            case ProtocolFamily.SoundcoreSpp:
                var b = _lastSoundcoreBody is { Length: >= 4 } ? (byte[])_lastSoundcoreBody.Clone() : new byte[] { 0x00, 0x00, 0x01, 0x00 };
                b[0] = 0x00;
                b[1] = level switch { AncLevel.Comfort => (byte)2, AncLevel.General => (byte)1, _ => (byte)0 };
                _send(BuildSoundcore(0x0681, b));
                break;
            case ProtocolFamily.SennheiserGaiaSpp:
                _send(BuildSennheiser(0x1A02, [level switch { AncLevel.Comfort => (byte)75, AncLevel.General => (byte)40, _ => (byte)0 }]));
                break;
            case ProtocolFamily.XiaomiSpp:
                if (level == AncLevel.Dynamic) _send(BuildXiaomiSetCfg(0x0025, [0x01]));
                else _send(BuildXiaomiSetCfg(0x000B, [0x01, level switch { AncLevel.Comfort => (byte)2, AncLevel.General => (byte)1, _ => (byte)0 }]));
                break;
            case ProtocolFamily.OneMoreSpp:
                _send(BuildOneMore(0x005E, NextSeq(), [level switch { AncLevel.Comfort => (byte)2, AncLevel.General => (byte)4, AncLevel.Dynamic => (byte)7, _ => (byte)1 }]));
                break;
        }
        _stateChanged();
    }

    public void SetEqPreset(EqPreset preset)
    {
        State.EqPreset = preset;
        _log($"Action: SetEqPreset({preset})");
        switch (_model.Family)
        {
            case ProtocolFamily.RealmeTl:
                _send(BuildRealmeTl(0x0406, [preset switch { EqPreset.Serenade => (byte)2, EqPreset.OriginalSound => (byte)0, EqPreset.PureBass => (byte)3, _ => (byte)1 }]));
                break;
            case ProtocolFamily.HuaweiSpp:
                byte hw = (byte)(_model.HuaweiPro3Eq
                    ? preset switch { EqPreset.OriginalSound => 1, EqPreset.DeepBass => 2, EqPreset.Serenade => 4, _ => 3 }
                    : preset switch { EqPreset.OriginalSound => 1, EqPreset.DeepBass => 2, EqPreset.Serenade => 3, _ => 1 });
                _send(BuildHuaweiPairs(0x2B49, [(1, [hw])]));
                break;
            case ProtocolFamily.HonorChoiceSpp:
                _send(BuildHuaweiPairs(0x2701, [(1, [preset switch { EqPreset.OriginalSound => (byte)0, EqPreset.Serenade => (byte)2, _ => (byte)1 }])]));
                break;
            case ProtocolFamily.NothingSpp:
                byte id = (byte)(_model.NothingListeningModeEq
                    ? preset switch { EqPreset.OriginalSound => 0, EqPreset.Serenade => 4, EqPreset.PureBass => 2, _ => 1 }
                    : preset switch { EqPreset.OriginalSound => 0, EqPreset.Serenade => 1, EqPreset.PureBass => 2, _ => 3 });
                _send(BuildNothing(_model.NothingListeningModeEq ? 0xF01D : 0xF010, [id, 0x00]));
                break;
            case ProtocolFamily.GalaxyBudsSpp:
                byte gCode = preset switch { EqPreset.OriginalSound => 0, EqPreset.DeepBass => 1, EqPreset.PureBass => 3, _ => 4 };
                if (_model.IsGalaxyLegacy) _send(BuildGalaxy(0x86, gCode == 0 ? [0x00, 0x05] : [0x01, (byte)(gCode + 4)], true));
                else _send(BuildGalaxy(0x86, [gCode], false));
                break;
            case ProtocolFamily.SonyMdrSpp:
                byte sCode = preset switch { EqPreset.OriginalSound => 0, EqPreset.Serenade => 4, EqPreset.PureBass => 1, _ => 5 };
                _send(BuildSony(0x0C, _sonySeq, [0x58, 0x01, sCode, 0x00]));
                break;
            case ProtocolFamily.XiaomiSpp:
                _send(BuildXiaomiSetCfg(0x0007, [preset switch { EqPreset.OriginalSound => (byte)0, EqPreset.Serenade => (byte)5, EqPreset.DeepBass => (byte)2, _ => (byte)1 }]));
                break;
            case ProtocolFamily.JabraSpp:
                int[] jGains = preset switch { EqPreset.Serenade => [-4, 0, 0, 1, -2], EqPreset.DeepBass => [4, -2, 0, 0, 0], EqPreset.PureBass => [3, 0, -2, -1, 3], _ => [0, 0, 0, 0, 0] };
                SetCustomEq(jGains);
                return;
            case ProtocolFamily.LogitechCenturion:
                if (_centFeatToIdx.TryGetValue(0x0201, out int eqIdx))
                {
                    byte[] payload = preset switch
                    {
                        EqPreset.OriginalSound => [0x00, 0, 0, 0, 0, 0],
                        EqPreset.PureBass => [0x01, 127, 127, 127, 127, 127],
                        EqPreset.Serenade => [0x02, 0, 25, 102, 127, 76],
                        _ => [0x03, 127, 76, 25, 25, 25]
                    };
                    _send(BuildCenturionSpp(eqIdx, 0x1, NextCenturionSwId(), payload));
                }
                break;
            case ProtocolFamily.EdifierSpp:
                _send(BuildEdifier(0xC5, [preset switch { EqPreset.OriginalSound => (byte)0, EqPreset.Serenade => (byte)1, EqPreset.DeepBass => (byte)2, _ => (byte)3 }]));
                break;
            case ProtocolFamily.OneMoreSpp:
                _send(BuildOneMore(0x0069, NextSeq(), [preset switch { EqPreset.OriginalSound => (byte)0, EqPreset.Serenade => (byte)0x0B, EqPreset.DeepBass => (byte)6, _ => (byte)2 }]));
                break;
            case ProtocolFamily.HuilianSpp:
                _send(BuildHuilian(0x62, [preset switch { EqPreset.OriginalSound => (byte)0, EqPreset.DeepBass => (byte)1, EqPreset.Serenade => (byte)2, _ => (byte)3 }]));
                break;
        }
        _stateChanged();
    }

    public void SetCustomEq(int[] gains)
    {
        State.CustomEqGains = (int[])gains.Clone();
        switch (_model.Family)
        {
            case ProtocolFamily.PixelBudsSpp:
                var eqMs = new MemoryStream();
                for (int i = 0; i < 5; i++)
                {
                    float f = i < gains.Length ? Compat.Clamp(gains[i], -6, 6) : 0f;
                    if (f != 0f) PutFixed32Field(eqMs, i + 1, (uint)Compat.SingleToInt32Bits(f));
                }
                var sv = new MemoryStream();
                PutBytesField(sv, 16, eqMs.ToArray());
                var msg = new MemoryStream();
                PutBytesField(msg, 4, sv.ToArray());
                _send(BuildPixelRpc(_pixelChannel, Hash65599("WriteSetting"), msg.ToArray()));
                break;

            case ProtocolFamily.LogitechCenturion:
                if (_centFeatToIdx.TryGetValue(0x0201, out int cEqIdx))
                {
                    var p = new byte[6];
                    p[0] = 0x04; // CUSTOM
                    for (int i = 0; i < 5; i++)
                    {
                        int db = Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6);
                        p[1 + i] = (byte)(sbyte)Compat.Clamp((int)Math.Round(db * 127.0 / 6.0), -128, 127);
                    }
                    _send(BuildCenturionSpp(cEqIdx, 0x1, NextCenturionSwId(), p));
                }
                break;

            case ProtocolFamily.SonyMdrSpp:
                var sonyP = new byte[10];
                sonyP[0] = 0x58; sonyP[1] = 0x01; sonyP[2] = 0xA0; sonyP[3] = 6;
                for (int i = 0; i < 6; i++) sonyP[4 + i] = (byte)(Compat.Clamp(i < gains.Length ? gains[i] : 0, -10, 10) + 10);
                _send(BuildSony(0x0C, _sonySeq, sonyP));
                break;

            case ProtocolFamily.SoundcoreSpp:
                var sc = new byte[10];
                sc[0] = 0xFE; sc[1] = 0xFE;
                for (int i = 0; i < 8; i++) sc[2 + i] = (byte)Compat.Clamp((i < gains.Length ? gains[i] : 0) * 10 + 120, 0, 255);
                _send(BuildSoundcore(0x0281, sc));
                break;

            case ProtocolFamily.BoseBmapSpp:
                for (int i = 0; i < 3; i++)
                    _send(BuildBose(1, 7, 2, [(byte)Compat.Clamp(i < gains.Length ? gains[i] : 0, -10, 10), (byte)i]));
                break;

            case ProtocolFamily.SennheiserGaiaSpp:
                for (int i = 0; i < 5; i++)
                    _send(BuildSennheiser(0x1001, [(byte)i, (byte)(Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6) * 10)]));
                break;

            case ProtocolFamily.JabraSpp:
                byte[][] tails = [[0x06, 0xC2, 0x02, 0xEE], [0x06, 0x76, 0x0B, 0xB8], [0x06, 0x29, 0x2E, 0xE0], [0x06, 0x3D, 0x59, 0x10], [0x08, 0x28]];
                var jMs = new MemoryStream();
                byte[] jHead = [0x05, 0x00, 0x00, 0x00, 0x00, 0xB4];
                jMs.Write(jHead, 0, jHead.Length);
                for (int i = 0; i < 5; i++)
                {
                    int raw = Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6) * 60;
                    jMs.WriteByte((byte)((raw >> 8) & 0xFF));
                    jMs.WriteByte((byte)(raw & 0xFF));
                    jMs.Write(tails[i], 0, tails[i].Length);
                }
                _send(BuildJabra(0x80, 0x137E, [0x01]));
                _send(BuildJabra(0x80, 0x137D, jMs.ToArray()));
                break;

            case ProtocolFamily.NothingSpp:
                float b = IGain(gains, 0, -6, 6), m = IGain(gains, 1, -6, 6), t = IGain(gains, 2, -6, 6);
                var nMs = new MemoryStream();
                nMs.WriteByte(3);
                WriteFloatLe(nMs, 0f);
                WriteNothingBand(nMs, 0, b, 100f, 0.7f);
                WriteNothingBand(nMs, 1, m, 1000f, 0.7f);
                WriteNothingBand(nMs, 2, t, 6000f, 0.7f);
                _send(BuildNothing(0xF041, nMs.ToArray()));
                break;

            case ProtocolFamily.XiaomiSpp:
                int[] xFreqs = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
                var xMs = new MemoryStream();
                byte[] xHead = [0x01, 0x0A, 0x01, 0x01, 0x01, 0x00, 10];
                xMs.Write(xHead, 0, xHead.Length);
                for (int i = 0; i < 10; i++)
                {
                    int g = Compat.Clamp(i < gains.Length ? gains[i] : 0, -10, 10);
                    xMs.WriteByte((byte)(xFreqs[i] >> 8));
                    xMs.WriteByte((byte)(xFreqs[i] & 0xFF));
                    xMs.WriteByte((byte)(g >= 0 ? g : 128 - g));
                }
                _send(BuildXiaomiSetCfg(0x0037, xMs.ToArray()));
                break;

            case ProtocolFamily.HuaweiSpp:
                var hGains = new byte[10];
                for (int i = 0; i < 10; i++) hGains[i] = (byte)(sbyte)(Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6) * 10);
                _send(BuildHuaweiPairs(0x2B49, [(1, [0x64]), (2, [10]), (3, hGains), (4, Encoding.UTF8.GetBytes("Realness")), (5, [0x01])]));
                break;

            case ProtocolFamily.RealmeTl:
                int[] rFreqs = [62, 250, 1000, 4000, 8000, 16000];
                var rMs = new MemoryStream();
                byte[] rHead = [0x02, 0xFE, 0xFE, 0x01];
                rMs.Write(rHead, 0, rHead.Length);
                var nameBytes = Encoding.UTF8.GetBytes("Realness");
                rMs.WriteByte((byte)nameBytes.Length);
                rMs.Write(nameBytes, 0, nameBytes.Length);
                rMs.WriteByte(6);
                for (int i = 0; i < 6; i++)
                {
                    rMs.WriteByte((byte)(rFreqs[i] & 0xFF));
                    rMs.WriteByte((byte)(rFreqs[i] >> 8));
                    rMs.WriteByte((byte)(sbyte)Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6));
                }
                _send(BuildRealmeTl(0x0418, rMs.ToArray()));
                break;

            case ProtocolFamily.SoundPeatsSpp:
                int[] spFreqs = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
                for (int i = 0; i < 10; i++)
                {
                    int gScaled = Compat.Clamp(i < gains.Length ? gains[i] : 0, -12, 12) * 60;
                    int fScaled = spFreqs[i] * 3;
                    int qScaled = (int)Math.Round(1.41 * 4096.0);
                    _send(BuildSoundPeats(0x0E02, [10, (byte)(i + 1), 0, 0, (byte)(fScaled >> 8), (byte)fScaled, (byte)(gScaled >> 8), (byte)gScaled, (byte)(qScaled >> 8), (byte)qScaled], 0x001D));
                }
                break;

            case ProtocolFamily.OneMoreSpp:
                int[] omFreqs = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
                var om = new byte[70];
                for (int i = 0; i < 10; i++)
                {
                    int raw = 1200 + Compat.Clamp(i < gains.Length ? gains[i] : 0, -3, 3) * 100;
                    int hz = omFreqs[i];
                    int b0 = i * 7;
                    om[b0] = 0x01;
                    om[b0 + 1] = (byte)(raw >> 8); om[b0 + 2] = (byte)raw;
                    om[b0 + 3] = (byte)(hz >> 8); om[b0 + 4] = (byte)hz;
                    om[b0 + 5] = 0; om[b0 + 6] = 70;
                }
                _send(BuildOneMore(0x0053, NextSeq(), om));
                break;
        }
        _stateChanged();
    }

    public void SetSwitchFeature(string feature, bool enabled)
    {
        _log($"Action: SetFeature({feature}={(enabled ? "ON" : "OFF")})");
        switch (feature)
        {
            case "gameMode":
                State.GameMode = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x06, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.HuaweiSpp: _send(BuildHuaweiPairs(0x2B6C, [(1, [(byte)(enabled ? 1 : 0)])])); break;
                    case ProtocolFamily.NothingSpp: _send(BuildNothing(0xF040, [(byte)(enabled ? 1 : 2), 0x00])); break;
                    case ProtocolFamily.GalaxyBudsSpp: _send(BuildGalaxy(0x87, [(byte)(enabled ? 1 : 0)], false)); break;
                    case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(_model.IsSoundcoreLiberty ? 0x1085 : 0x0187, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.XiaomiSpp: _send(BuildXiaomiSetCfg(0x002F, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.EdifierSpp: _send(BuildEdifier(0x09, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SoundPeatsSpp: _send(BuildSoundPeats(0x030F, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.OneMoreSpp: _send(BuildOneMore(0x006B, NextSeq(), [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.EarFunSpp:
                        if (_model.IsEarFunQcc) _send(BuildEarFunQcc(0x12, [(byte)(enabled ? 1 : 0)]));
                        else _send(BuildEarFunEf(0x2035, [(byte)(enabled ? 2 : 1)]));
                        break;
                    case ProtocolFamily.AirohaRace: _send(BuildAiroha(0x0E06, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.HuilianSpp: _send(BuildHuilian(0x6E, [(byte)(enabled ? 1 : 0)])); break;
                }
                break;

            case "spatialAudio":
                State.SpatialAudio = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x1B, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.NothingSpp: _send(BuildNothing(0xF052, [(byte)(enabled ? 1 : 0), 0x00])); break;
                    case ProtocolFamily.GalaxyBudsSpp: _send(BuildGalaxy(0x7C, [(byte)(enabled ? 1 : 0)], false)); break;
                    case ProtocolFamily.BoseBmapSpp: _send(BuildBose(31, 10, 2, [0x00, 0x00, (byte)(enabled ? 1 : 0), (byte)(State.WindNoiseReduction == true ? 1 : 0), (byte)(State.AncMode != AncMode.Off ? 1 : 0)])); break;
                    case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(0x0286, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SennheiserGaiaSpp: _send(BuildSennheiser(0x3604, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.OneMoreSpp: _send(BuildOneMore(0x0082, NextSeq(), [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.EarFunSpp when !_model.IsEarFunQcc: _send(BuildEarFunEf(0x2195, [(byte)(enabled ? 2 : 1)])); break;
                }
                break;

            case "highQuality":
                State.HighQualityAudio = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x18, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.HuaweiSpp: _send(BuildHuaweiPairs(0x2BA2, [(1, [(byte)(enabled ? 1 : 0)])])); break;
                    case ProtocolFamily.SonyMdrSpp: _send(BuildSony(0x0C, _sonySeq, [0xE8, 0x00, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SoundPeatsSpp: _send(BuildSoundPeats(0x0339, [(byte)(enabled ? 1 : 0)])); break;
                }
                break;

            case "dynamicAudio":
                State.DynamicAudio = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x1D, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.PixelBudsSpp: _send(BuildPixelWriteSetting(_pixelChannel, 15, enabled ? 1L : 0L)); break;
                    case ProtocolFamily.XiaomiSpp: _send(BuildXiaomiSetCfg(0x0029, [(byte)(enabled ? 1 : 0)])); break;
                }
                break;

            case "dualConnection":
                State.DualConnection = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x11, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.HuaweiSpp: _send(BuildHuaweiPairs(0x2B2E, [(1, [(byte)(enabled ? 1 : 0)])])); break;
                    case ProtocolFamily.GalaxyBudsSpp: _send(BuildGalaxy(0xAF, [(byte)(enabled ? 0 : 1)], false)); break;
                    case ProtocolFamily.BoseBmapSpp: _send(BuildBose(1, 10, 2, [(byte)(enabled ? 0x07 : 0x00)])); break;
                    case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(0x0B84, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.XiaomiSpp: _send(BuildXiaomiSetCfg(0x0004, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.PixelBudsSpp: _send(BuildPixelWriteSetting(_pixelChannel, 11, enabled ? 1L : 0L)); break;
                    case ProtocolFamily.SoundPeatsSpp: _send(BuildSoundPeats(0x0315, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.OneMoreSpp: _send(BuildOneMore(0x0076, NextSeq(), [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.EarFunSpp:
                        if (_model.IsEarFunQcc) _send(BuildEarFunQcc(0x27, [(byte)(enabled ? 1 : 0)]));
                        else _send(BuildEarFunEf(0x2145, [(byte)(enabled ? 2 : 1)]));
                        break;
                }
                break;

            case "autoPlayPause":
                State.AutoPlayPause = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x04, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.HuaweiSpp: _send(BuildHuaweiPairs(0x2B10, [(1, [(byte)(enabled ? 1 : 0)])])); break;
                    case ProtocolFamily.NothingSpp: _send(BuildNothing(0xF004, [0x01, 0x01, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.GalaxyBudsSpp: _send(BuildGalaxy(0x6C, [(byte)(enabled ? 1 : 0)], false)); break;
                    case ProtocolFamily.BoseBmapSpp: _send(BuildBose(1, 24, 2, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(0x0181, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SennheiserGaiaSpp: _send(BuildSennheiser(0x080C, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.PixelBudsSpp: _send(BuildPixelWriteSetting(_pixelChannel, 2, enabled ? 1L : 0L)); break;
                    case ProtocolFamily.SoundPeatsSpp: _send(BuildSoundPeats(0x030D, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.OneMoreSpp: _send(BuildOneMore(0x0062, NextSeq(), [(byte)(enabled ? 1 : 2)])); break;
                    case ProtocolFamily.HuilianSpp: _send(BuildHuilian(0x65, [(byte)(enabled ? 1 : 0)])); break;
                }
                break;

            case "autoAnswer":
                State.AutoAnswer = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0403, [0x08, (byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.BoseBmapSpp: _send(BuildBose(1, 27, 2, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.XiaomiSpp: _send(BuildXiaomiSetCfg(0x0003, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.SennheiserGaiaSpp: _send(BuildSennheiser(0x080A, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.LogitechCenturion:
                        if (_centFeatToIdx.TryGetValue(0x060F, out int aaIdx))
                            _send(BuildCenturionSpp(aaIdx, 0x1, NextCenturionSwId(), [(byte)(enabled ? 1 : 0)]));
                        break;
                }
                break;

            case "conversationDetection":
                State.ConversationDetection = enabled;
                if (_model.Family == ProtocolFamily.PixelBudsSpp) _send(BuildPixelWriteSetting(_pixelChannel, 22, enabled ? 1L : 0L));
                else if (_model.Family == ProtocolFamily.GalaxyBudsSpp) _send(BuildGalaxy(0x7A, [(byte)(enabled ? 1 : 0)], false));
                break;

            case "touchLock":
                State.TouchLocked = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.PixelBudsSpp: _send(BuildPixelWriteSetting(_pixelChannel, 4, enabled ? 0L : 1L)); break;
                    case ProtocolFamily.SennheiserGaiaSpp: _send(BuildSennheiser(0x1606, [(byte)(enabled ? 0 : 1)])); break;
                    case ProtocolFamily.SoundcoreSpp: _send(BuildSoundcore(0x0486, [(byte)(enabled ? 1 : 0)])); break;
                    case ProtocolFamily.GalaxyBudsSpp:
                        bool adv = _model.Id is "GALAXY_BUDS_2_PRO" or "GALAXY_BUDS_3_PRO";
                        _send(BuildGalaxy(0x90, adv ? [(byte)(enabled ? 0x00 : 0xBF), 0x00] : [(byte)(enabled ? 1 : 0)], _model.IsGalaxyLegacy));
                        break;
                }
                break;

            case "windNoise":
                State.WindNoiseReduction = enabled;
                if (_model.Family == ProtocolFamily.SennheiserGaiaSpp) _send(BuildSennheiser(0x1A00, [0x01, (byte)(enabled ? 1 : 0)]));
                else if (_model.Family == ProtocolFamily.BoseBmapSpp)
                {
                    if (_model.IsBoseAnr) _send(BuildBose(1, 6, 2, [(byte)(enabled ? 2 : 1)]));
                    else _send(BuildBose(31, 10, 2, [0x00, 0x00, (byte)(State.SpatialAudio == true ? 1 : 0), (byte)(enabled ? 1 : 0), (byte)(State.AncMode != AncMode.Off ? 1 : 0)]));
                }
                break;

            case "focusOnVoice":
                State.FocusOnVoice = enabled;
                if (_model.Family == ProtocolFamily.SonyMdrSpp) SetAncMode(State.AncMode ?? AncMode.Transparency);
                else if (_model.Family == ProtocolFamily.HuaweiSpp) _send(BuildHuaweiPairs(0x2B04, [(1, [0x02, (byte)(enabled ? 1 : 2)])]));
                else if (_model.Family == ProtocolFamily.XiaomiSpp) _send(BuildXiaomiSetCfg(0x000B, [0x02, (byte)(enabled ? 1 : 0)]));
                break;

            case "hardwareMono":
                State.HardwareMono = enabled;
                if (_model.Family == ProtocolFamily.PixelBudsSpp) _send(BuildPixelWriteSetting(_pixelChannel, 19, enabled ? 1L : 0L));
                break;

            case "headTracking":
                State.HeadTracking = enabled;
                if (_model.Family == ProtocolFamily.SennheiserGaiaSpp) _send(BuildSennheiser(0x3602, [(byte)(enabled ? 1 : 0)]));
                break;

            case "batteryProtection":
                State.BatteryProtection = enabled;
                if (_model.Family == ProtocolFamily.SennheiserGaiaSpp) _send(BuildSennheiser(0x060A, [(byte)(enabled ? 1 : 0)]));
                else if (_model.Family == ProtocolFamily.LogitechCenturion && _centFeatToIdx.TryGetValue(0x0618, out int ecoIdx))
                    _send(BuildCenturionSpp(ecoIdx, 0x1, NextCenturionSwId(), [(byte)(enabled ? 1 : 0)]));
                break;

            case "ancOneBud":
                State.AncOneEarbud = enabled;
                if (_model.Family == ProtocolFamily.GalaxyBudsSpp) _send(BuildGalaxy(0x6F, [(byte)(enabled ? 1 : 0)], false));
                break;

            case "sidetone":
                State.ProtocolSidetone = enabled;
                switch (_model.Family)
                {
                    case ProtocolFamily.GalaxyBudsSpp: _send(BuildGalaxy(0x8B, [(byte)(enabled ? 1 : 0)], false)); break;
                    case ProtocolFamily.BoseBmapSpp: _send(BuildBose(1, 11, 2, [(byte)(enabled ? 2 : 0)])); break;
                    case ProtocolFamily.JabraSpp: _send(BuildJabra(0x80, 0x137C, [(byte)(enabled ? 0 : 1), 0x00])); break;
                    case ProtocolFamily.LogitechCenturion:
                        if (_centFeatToIdx.TryGetValue(0x0500, out int stIdx))
                            _send(BuildCenturionSpp(stIdx, 0x3, NextCenturionSwId(), [(byte)(enabled ? 0x05 : 0xFF)]));
                        break;
                }
                break;
        }
        _stateChanged();
    }

    public void SetAmbientVolume(int volume)
    {
        State.AmbientVolume = Compat.Clamp(volume, 0, _model.AmbientVolumeMax);
        if (_model.Family == ProtocolFamily.SonyMdrSpp) SetAncMode(State.AncMode ?? AncMode.Transparency);
        else if (_model.Family == ProtocolFamily.GalaxyBudsSpp) _send(BuildGalaxy(0x84, [(byte)Compat.Clamp(volume, 0, 3)], false));
        _stateChanged();
    }

    public void SetAudioBalance(int balance)
    {
        int b = Compat.Clamp(balance, -100, 100);
        State.AudioBalance = b;
        if (_model.Family == ProtocolFamily.PixelBudsSpp)
        {
            long raw = (long)(b > 0 ? ((b - 1) << 1) | 1 : (-b) << 1);
            _send(BuildPixelWriteSetting(_pixelChannel, 17, raw));
        }
        _stateChanged();
    }

    public void SetAutoOffMinutes(int minutes)
    {
        State.AutoOffMinutes = minutes;
        switch (_model.Family)
        {
            case ProtocolFamily.BoseBmapSpp: _send(BuildBose(1, 4, 2, [(byte)Compat.Clamp(minutes, 0, 180)])); break;
            case ProtocolFamily.SennheiserGaiaSpp:
                int secs = Math.Max(0, minutes) * 60;
                _send(BuildSennheiser(0x0600, [0x00, 0x00, (byte)(secs >> 8), (byte)secs]));
                break;
            case ProtocolFamily.JabraSpp:
                _send(BuildJabra(0x80, 0x1390, [(byte)(Math.Max(0, minutes) / 15)]));
                break;
            case ProtocolFamily.LogitechCenturion:
                if (_centFeatToIdx.TryGetValue(0x0108, out int slIdx))
                    _send(BuildCenturionSpp(slIdx, 0x1, NextCenturionSwId(), [(byte)Compat.Clamp(minutes, 0, 240)]));
                break;
        }
        _stateChanged();
    }

    public void SetHardwareFind(bool start, FindChannel channel)
    {
        State.HardwareFindActive = start;
        switch (_model.Family)
        {
            case ProtocolFamily.RealmeTl: _send(BuildRealmeTl(0x0400, [(byte)(start ? 1 : 0)])); break;
            case ProtocolFamily.NothingSpp:
                byte side = channel switch { FindChannel.Left => 0x01, FindChannel.Right => 0x03, _ => 0x06 };
                _send(BuildNothing(0xF002, [side, (byte)(start ? 1 : 0)]));
                break;
            case ProtocolFamily.GalaxyBudsSpp:
                _send(BuildGalaxy(start ? 0xA0 : 0xA1, Array.Empty<byte>(), _model.IsGalaxyLegacy));
                break;
            case ProtocolFamily.OneMoreSpp:
                _send(BuildOneMore(0x005A, NextSeq(), [(byte)(start && channel != FindChannel.Right ? 1 : 0), (byte)(start && channel != FindChannel.Left ? 1 : 0)]));
                break;
            case ProtocolFamily.EarFunSpp:
                if (_model.IsEarFunQcc) _send(BuildEarFunQcc(0x32, [(byte)((start && channel != FindChannel.Right ? 1 : 0) | (start && channel != FindChannel.Left ? 2 : 0))]));
                else _send(BuildEarFunEf(0x2055, [(byte)(start && channel != FindChannel.Right ? 1 : 0), (byte)(start && channel != FindChannel.Left ? 1 : 0)]));
                break;
        }
        _stateChanged();
    }

    public void SetFirmwareRename(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name.Trim());
        if (bytes.Length > 31) bytes = Compat.Slice(bytes, 0, 31);
        if (_model.Family == ProtocolFamily.BoseBmapSpp) _send(BuildBose(1, 2, 2, bytes));
        else if (_model.Family == ProtocolFamily.HuilianSpp) _send(BuildHuilian(0x64, bytes));
        else if (_model.Family == ProtocolFamily.LogitechCenturion && _centFeatToIdx.TryGetValue(0x0101, out int nameIdx))
        {
            var p = new byte[1 + bytes.Length];
            p[0] = (byte)bytes.Length;
            Buffer.BlockCopy(bytes, 0, p, 1, bytes.Length);
            _send(BuildCenturionSpp(nameIdx, 0x1, NextCenturionSwId(), p));
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    // STREAM INGESTION
    // ═════════════════════════════════════════════════════════════════════════

    public void IngestBytes(byte[] chunk)
    {
        lock (_bufLock)
        {
            var merged = new byte[_rxBuf.Length + chunk.Length];
            Buffer.BlockCopy(_rxBuf, 0, merged, 0, _rxBuf.Length);
            Buffer.BlockCopy(chunk, 0, merged, _rxBuf.Length, chunk.Length);
            _rxBuf = merged;

            switch (_model.Family)
            {
                case ProtocolFamily.RealmeTl: ParseRealmeStream(); break;
                case ProtocolFamily.HuaweiSpp:
                case ProtocolFamily.HonorChoiceSpp: ParseHuaweiStream(); break;
                case ProtocolFamily.NothingSpp: ParseNothingStream(); break;
                case ProtocolFamily.GalaxyBudsSpp: ParseGalaxyStream(); break;
                case ProtocolFamily.SonyMdrSpp: ParseSonyStream(); break;
                case ProtocolFamily.BoseBmapSpp: ParseBoseStream(); break;
                case ProtocolFamily.SoundcoreSpp: ParseSoundcoreStream(); break;
                case ProtocolFamily.XiaomiSpp: ParseXiaomiStream(); break;
                case ProtocolFamily.SennheiserGaiaSpp: ParseSennheiserStream(); break;
                case ProtocolFamily.JabraSpp: ParseJabraStream(); break;
                case ProtocolFamily.PixelBudsSpp: ParsePixelStream(); break;
                case ProtocolFamily.LogitechCenturion: ParseCenturionStream(); break;
                case ProtocolFamily.EdifierSpp: ParseEdifierStream(); break;
                case ProtocolFamily.SoundPeatsSpp: ParseSoundPeatsStream(); break;
                case ProtocolFamily.OneMoreSpp: ParseOneMoreStream(); break;
                case ProtocolFamily.EarFunSpp: ParseEarFunStream(); break;
                case ProtocolFamily.AirohaRace: ParseAirohaStream(); break;
                case ProtocolFamily.HuilianSpp: ParseHuilianStream(); break;
            }
            if (_rxBuf.Length > 8192) _rxBuf = Compat.Last(_rxBuf, 2048);
        }
    }

    // ─── Logitech Centurion SPP Parser ──────────────────────────────────────

    private void ParseCenturionStream()
    {
        int off = 0;
        while (off + 5 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0x13 || (_rxBuf[off + 1] & 0xF0) != 0xA0) { off++; continue; }
            int cplLen = ((_rxBuf[off + 1] & 0x0F) << 8) | _rxBuf[off + 2];
            if (cplLen < 3 || cplLen > 512) { off++; continue; }
            int full = 3 + cplLen + 2;
            if (off + full > _rxBuf.Length) break;
            ushort exp = Crc16Mcrf4xx(_rxBuf, off, off + 3 + cplLen);
            ushort act = (ushort)(_rxBuf[off + 3 + cplLen] | (_rxBuf[off + 4 + cplLen] << 8));
            if (act != exp) { off++; continue; }

            int featIdx = _rxBuf[off + 4];
            int fnSw = _rxBuf[off + 5];
            int fn = (fnSw >> 4) & 0x0F;
            int sw = fnSw & 0x0F;
            var payload = cplLen > 3 ? Compat.Slice(_rxBuf, off + 6, cplLen - 3) : Array.Empty<byte>();
            HandleCenturionMessage(featIdx, fn, sw, payload);
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleCenturionMessage(int featIdx, int fn, int sw, byte[] p)
    {
        if (featIdx == 0x00 && fn == 0x0 && p.Length >= 1 && _centPendingDisc.TryRemove(sw, out int fid))
        {
            int foundIdx = p[0];
            if (foundIdx is >= 1 and <= 254)
            {
                _centFeatToIdx[fid] = foundIdx;
                _centIdxToFeat[foundIdx] = fid;
                _log($"RX Zone Vibe Feature 0x{fid:X4} -> idx={foundIdx}");
                if (fid is 0x0104 or 0x0201 or 0x0108 or 0x060F or 0x0618)
                    _send(BuildCenturionSpp(foundIdx, 0x0, NextCenturionSwId()));
                else if (fid == 0x0500)
                    _send(BuildCenturionSpp(foundIdx, 0x2, NextCenturionSwId()));
            }
            return;
        }

        if (!_centIdxToFeat.TryGetValue(featIdx, out int featId)) return;
        switch (featId)
        {
            case 0x0104 when p.Length >= 2:
                int pct = p[1] <= 100 ? p[1] : (p[0] <= 100 ? p[0] : -1);
                bool chg = p.Length >= 3 && (p[2] == 1 || p[2] == 2); // 1=SLOW_CHARGE, 2=FAST_CHARGE
                if (pct >= 0) { State.Left = new(pct, chg); State.Right = new(pct, chg); _stateChanged(); }
                break;
            case 0x0201 when p.Length >= 1:
                State.EqPreset = p[0] switch { 0 => EqPreset.OriginalSound, 1 => EqPreset.PureBass, 2 => EqPreset.Serenade, 3 => EqPreset.DeepBass, _ => null };
                if (p.Length >= 6)
                {
                    State.CustomEqGains = new[]
                    {
                        Compat.Clamp((int)Math.Round((sbyte)p[1] * 6.0 / 127.0), -6, 6),
                        Compat.Clamp((int)Math.Round((sbyte)p[2] * 6.0 / 127.0), -6, 6),
                        Compat.Clamp((int)Math.Round((sbyte)p[3] * 6.0 / 127.0), -6, 6),
                        Compat.Clamp((int)Math.Round((sbyte)p[4] * 6.0 / 127.0), -6, 6),
                        Compat.Clamp((int)Math.Round((sbyte)p[5] * 6.0 / 127.0), -6, 6)
                    };
                }
                _stateChanged();
                break;
            case 0x0500 when p.Length >= 1:
                if (fn == 0x2 || (fn == 0x4 && sw == 0))
                {
                    sbyte st = (sbyte)p[0];
                    State.ProtocolSidetone = st is >= 1 and <= 10;
                    _stateChanged();
                }
                else if (fn == 0x4 || (fn == 0x1 && sw == 0))
                {
                    State.AncMode = p[0] switch { 0 => AncMode.Off, 1 or 3 => AncMode.NoiseReduction, 2 => AncMode.Transparency, 4 => AncMode.Adaptive, _ => State.AncMode };
                    _stateChanged();
                }
                break;
            case 0x0108 when p.Length >= 1:
                State.AutoOffMinutes = p[0]; _stateChanged();
                break;
            case 0x060F when p.Length >= 1:
                State.AutoAnswer = p[0] != 0; _stateChanged();
                break;
            case 0x0618 when p.Length >= 1:
                State.BatteryProtection = p[0] != 0; _stateChanged();
                break;
        }
    }

    // ─── Other Stream Parsers ───────────────────────────────────────────────

    private void ParseRealmeStream()
    {
        int off = 0;
        while (off + 5 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xAA) { off++; continue; }
            int pos = off + 1, len = 0, shift = 0;
            bool ok = true;
            while (pos < _rxBuf.Length)
            {
                byte b = _rxBuf[pos++];
                len |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 21) { ok = false; break; }
            }
            if (!ok || len < 7 || len > 1024) { off++; continue; }
            int fullEnd = pos + len;
            if (fullEnd > _rxBuf.Length) break;
            int skip = (_rxBuf[pos] & 0x03) != 0 ? 3 : 2;
            int tlStart = pos + skip;
            if (tlStart + 5 <= fullEnd)
            {
                int cmd = _rxBuf[tlStart] | (_rxBuf[tlStart + 1] << 8);
                int pLen = _rxBuf[tlStart + 3] | (_rxBuf[tlStart + 4] << 8);
                if (tlStart + 5 + pLen <= fullEnd) HandleRealmePacket(cmd, Compat.Slice(_rxBuf, tlStart + 5, pLen));
            }
            off = fullEnd;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleRealmePacket(int cmd, byte[] p)
    {
        if (cmd == 0x8106 && p.Length >= 2)
        {
            if (p[0] != 0) return;
            int count = p[1];
            // Snapshot semantics (1:1 Android updateBatteryState(isSnapshot = true)):
            // any earbud/case slot omitted from a status==0 response is offline (-1).
            BatteryPart left = new(-1, false), right = new(-1, false), box = new(-1, false);
            for (int i = 0; i < count && 2 + i * 2 + 1 < p.Length; i++)
            {
                byte slot = p[2 + i * 2], val = p[2 + i * 2 + 1];
                int lvl = val & 0x7F;
                bool chg = (val & 0x80) != 0;
                if (val == 0xFF || lvl > 100) lvl = -1;
                if (slot == 1) left = new(lvl, chg);
                else if (slot == 2) right = new(lvl, chg);
                else if (slot == 3) box = new((lvl == 0 && !chg) ? -1 : lvl, chg);
            }
            State.Left = left;
            State.Right = right;
            State.Case = box;
            _log($"RX 0x8106 [{ToHex(p)}] -> L={FmtBat(left)} R={FmtBat(right)} C={FmtBat(box)}");
            _stateChanged();
        }
        else if (cmd == 0x810C && p.Length >= 4)
        {
            State.AncMode = p[3] switch { 0x08 => AncMode.NoiseReduction, 0x02 => AncMode.Transparency, _ => AncMode.Off };
            _log($"RX 0x810C [{ToHex(p)}] -> ANC={State.AncMode}");
            _stateChanged();
        }
        else if (cmd == 0x810F && p.Length >= 2)
        {
            State.EqPreset = p[1] switch { 2 => EqPreset.Serenade, 0 => EqPreset.OriginalSound, 3 => EqPreset.PureBass, _ => EqPreset.DeepBass };
            _log($"RX 0x810F [{ToHex(p)}] -> EQ={State.EqPreset}");
            _stateChanged();
        }
        else if (cmd == 0x8128 && p.Length >= 2 && p[0] == 0)
        {
            int count = p[1];
            int off = 2;
            for (int i = 0; i < count && off + 5 <= p.Length; i++)
            {
                int role = p[off];
                int mins = p[off + 1] | (p[off + 2] << 8) | (p[off + 3] << 16) | (p[off + 4] << 24);
                if (role == 1) State.LeftUseTimeMinutes = mins;
                else if (role == 2) State.RightUseTimeMinutes = mins;
                off += 5;
            }
            _log($"RX 0x8128 UseTime -> L={State.LeftUseTimeMinutes ?? -1}m R={State.RightUseTimeMinutes ?? -1}m");
            _stateChanged();
        }
        else if (cmd == 0x810D && p.Length >= 4)
        {
            bool on = p[3] == 1;
            switch (p[2])
            {
                case 0x04: State.AutoPlayPause = on; break;
                case 0x06: State.GameMode = on; break;
                case 0x08: State.AutoAnswer = on; break;
                case 0x11: State.DualConnection = on; break;
                case 0x18: State.HighQualityAudio = on; break;
                case 0x1B: State.SpatialAudio = on; break;
                case 0x1D: State.DynamicAudio = on; break;
            }
            _log($"RX 0x810D [{ToHex(p)}] -> feat=0x{p[2]:X2} {(on ? "ON" : "OFF")}");
            _stateChanged();
        }
        else if (cmd == 0x0204 && p.Length >= 2)
        {
            _log($"RX Event 0x0204 [{ToHex(p)}]");
            if (p[0] == 0x03) { State.AncMode = p[p.Length - 1] switch { 0x08 => AncMode.NoiseReduction, 0x02 => AncMode.Transparency, _ => AncMode.Off }; _stateChanged(); }
            else if (p[0] == 0x05) { State.GameMode = p[1] == 1; _stateChanged(); }
            else if (p[0] == 0x01 || p[0] == 0x02) { _send(BuildRealmeTl(0x0106)); }
        }
        else
        {
            _log($"RX 0x{cmd:X4} [{ToHex(p)}]");
        }
    }

    private static string FmtBat(BatteryPart b) => b.Level >= 0 ? $"{b.Level}%{(b.IsCharging ? "+" : "")}" : "—";

    private void ParseHuaweiStream()
    {
        int off = 0;
        while (off + 4 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0x5A || _rxBuf[off + 3] != 0x00) { off++; continue; }
            int len = (_rxBuf[off + 1] << 8) | _rxBuf[off + 2];
            if (len < 3 || len > 2048) { off++; continue; }
            int fullLen = len + 5;
            if (off + fullLen > _rxBuf.Length) break;
            int cmd = (_rxBuf[off + 4] << 8) | _rxBuf[off + 5];
            var tlv = ParseHuaweiTlv(Compat.Slice(_rxBuf, off + 6, fullLen - 8));
            HandleHuaweiPacket(cmd, tlv);
            off += fullLen;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleHuaweiPacket(int cmd, Dictionary<int, byte[]> tlv)
    {
        if (cmd is 0x0108 or 0x0127)
        {
            if (tlv.TryGetValue(2, out var b) && b.Length >= 3)
            {
                var chg = tlv.TryGetValue(3, out var c) && c.Length >= 3 ? c : new byte[3];
                State.Left = new(b[0] <= 100 ? b[0] : -1, chg[0] != 0);
                State.Right = new(b[1] <= 100 ? b[1] : -1, chg[1] != 0);
                State.Case = new(b[2] <= 100 ? b[2] : -1, chg[2] != 0);
            }
            else if (tlv.TryGetValue(1, out var g) && g.Length >= 1 && g[0] <= 100) { State.Left = new(g[0], false); State.Right = new(g[0], false); }
            _stateChanged();
        }
        else if (cmd is 0x2B2A or 0x2B03 or 0x2B04 && tlv.TryGetValue(1, out var p) && p.Length >= 1)
        {
            if (p.Length >= 2 && p[0] == 0x01 && p[1] == 0x03) { State.AncMode = AncMode.Adaptive; State.AncLevel = AncLevel.Dynamic; }
            else State.AncMode = p[0] switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, _ => State.AncMode };
            if (p.Length >= 2 && p[0] == 0x01) State.AncLevel = p[1] switch { 1 => AncLevel.Comfort, 0 => AncLevel.General, 2 => AncLevel.Ultra, 3 => AncLevel.Dynamic, _ => State.AncLevel };
            _stateChanged();
        }
        else if (cmd is 0x2B11 or 0x2B10 && tlv.TryGetValue(1, out var ap) && ap.Length > 0) { State.AutoPlayPause = ap[0] == 1; _stateChanged(); }
        else if (cmd == 0x2B6C && tlv.TryGetValue(2, out var ll) && ll.Length > 0) { State.GameMode = ll[0] == 1; _stateChanged(); }
        else if (cmd is 0x2BA3 or 0x2BA2 && tlv.TryGetValue(1, out var sq) && sq.Length > 0) { State.HighQualityAudio = sq[0] == 1; _stateChanged(); }
        else if (cmd is 0x2B2F or 0x2B2E && tlv.TryGetValue(1, out var dc) && dc.Length > 0) { State.DualConnection = dc[0] == 1; _stateChanged(); }
    }

    private void ParseNothingStream()
    {
        int off = 0;
        while (off + 8 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0x55) { off++; continue; }
            int hdr = _rxBuf[off + 1] | (_rxBuf[off + 2] << 8);
            int cmd = _rxBuf[off + 3] | (_rxBuf[off + 4] << 8);
            int pLen = _rxBuf[off + 5] | (_rxBuf[off + 6] << 8);
            if (pLen > 1024) { off++; continue; }
            int total = 8 + pLen + ((hdr & 0x0020) != 0 ? 2 : 0);
            if (off + total > _rxBuf.Length) break;
            HandleNothingPacket(cmd, Compat.Slice(_rxBuf, off + 8, pLen));
            off += total;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleNothingPacket(int cmd, byte[] p)
    {
        if (cmd is 0x4007 or 0xE001 && p.Length >= 1)
        {
            for (int i = 0; i < p[0] && 1 + i * 2 + 1 < p.Length; i++)
            {
                int id = p[1 + i * 2], raw = p[1 + i * 2 + 1];
                int lvl = raw & 0x7F; bool chg = (raw & 0x80) != 0;
                if (lvl > 100) lvl = -1;
                if (id == 2) State.Left = new(lvl, chg);
                else if (id == 3) State.Right = new(lvl, chg);
                else if (id == 4) State.Case = new(lvl, chg);
                else if (id == 6) { State.Left = new(lvl, chg); State.Right = new(lvl, chg); }
            }
            _stateChanged();
        }
        else if (cmd is 0x401E or 0xE003 or 0x6003 && p.Length >= 2)
        {
            (State.AncMode, State.AncLevel) = p[1] switch
            {
                1 => (AncMode.NoiseReduction, AncLevel.Ultra),
                2 => (AncMode.NoiseReduction, AncLevel.General),
                3 => (AncMode.NoiseReduction, AncLevel.Comfort),
                4 => (AncMode.Adaptive, AncLevel.Dynamic),
                5 => (AncMode.Off, (AncLevel?)null),
                7 => (AncMode.Transparency, (AncLevel?)null),
                _ => (State.AncMode, State.AncLevel)
            };
            _stateChanged();
        }
        else if (cmd == 0x400E && p.Length >= 3) { State.AutoPlayPause = p[2] == 1; _stateChanged(); }
        else if (cmd == 0x4041 && p.Length >= 1) { State.GameMode = p[0] == 1; _stateChanged(); }
        else if (cmd == 0x404F && p.Length >= 1) { State.SpatialAudio = p[0] != 0; _stateChanged(); }
    }

    private void ParseGalaxyStream()
    {
        int off = 0;
        while (off + 4 <= _rxBuf.Length)
        {
            byte som = _rxBuf[off];
            if (som != 0xFD && som != 0xFE) { off++; continue; }
            int size = som == 0xFE ? _rxBuf[off + 2] : (_rxBuf[off + 1] | ((_rxBuf[off + 2] & 0x03) << 8));
            if (size < 3 || size > 1024) { off++; continue; }
            int fullLen = 4 + size;
            if (off + fullLen > _rxBuf.Length) break;
            int msgId = _rxBuf[off + 3];
            var p = size > 3 ? Compat.Slice(_rxBuf, off + 4, size - 3) : Array.Empty<byte>();
            HandleGalaxyPacket(msgId, p);
            off += fullLen;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleGalaxyPacket(int msgId, byte[] p)
    {
        if (msgId == 0x61 && p.Length >= 8)
        {
            State.Left = new(p[2] <= 100 ? p[2] : -1, false);
            State.Right = new(p[3] <= 100 ? p[3] : -1, false);
            State.Case = new(p[7] <= 100 ? p[7] : -1, false);
            if (p.Length > 10) State.AncMode = p[10] switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, 3 => AncMode.Adaptive, _ => State.AncMode };
            _stateChanged();
        }
        else if (msgId == 0x60 && p.Length >= 6)
        {
            State.Left = new(p[1] <= 100 ? p[1] : -1, false);
            State.Right = new(p[2] <= 100 ? p[2] : -1, false);
            State.Case = new(p[5] <= 100 ? p[5] : -1, false);
            _stateChanged();
        }
        else if (msgId == 0x77 && p.Length >= 1) { State.AncMode = p[0] switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, 3 => AncMode.Adaptive, _ => State.AncMode }; _stateChanged(); }
        else if (msgId == 0x9B && p.Length >= 1) { State.AncMode = p[0] == 1 ? AncMode.NoiseReduction : AncMode.Off; _stateChanged(); }
        else if (msgId == 0x81 && p.Length >= 1) { State.AncMode = p[0] == 1 ? AncMode.Transparency : AncMode.Off; _stateChanged(); }
    }

    private void ParseSonyStream()
    {
        int off = 0;
        while (off < _rxBuf.Length)
        {
            int start = Array.IndexOf(_rxBuf, (byte)0x3E, off);
            if (start < 0) { _rxBuf = Array.Empty<byte>(); return; }
            int end = Array.IndexOf(_rxBuf, (byte)0x3C, start + 1);
            if (end < 0) { _rxBuf = Compat.Tail(_rxBuf, start); return; }
            var ms = new MemoryStream();
            bool ok = true;
            for (int i = start + 1; i < end; i++)
            {
                if (_rxBuf[i] == 0x3D) { if (++i >= end) { ok = false; break; } ms.WriteByte((byte)(_rxBuf[i] | 0x10)); }
                else ms.WriteByte(_rxBuf[i]);
            }
            if (ok)
            {
                var raw = ms.ToArray();
                if (raw.Length >= 7)
                {
                    int dtype = raw[0], seq = raw[1];
                    int len = (raw[2] << 24) | (raw[3] << 16) | (raw[4] << 8) | raw[5];
                    if (len >= 0 && 6 + len < raw.Length)
                    {
                        if (dtype != 0x01) _send(BuildSony(0x01, 1 - (seq & 1), Array.Empty<byte>()));
                        if (dtype == 0x0C && len > 0) HandleSonyMdr(Compat.Slice(raw, 6, len));
                    }
                }
            }
            off = end + 1;
        }
        _rxBuf = Array.Empty<byte>();
    }

    private void HandleSonyMdr(byte[] p)
    {
        int cmd = p[0];
        if (cmd is 0x23 or 0x25 && p.Length >= 4)
        {
            if (p[1] == 0x00) { int lvl = Compat.Clamp((int)p[2], 0, 100); State.Left = new(lvl, p[3] == 1); State.Right = new(lvl, p[3] == 1); }
            else if (p[1] == 0x01 && p.Length >= 6)
            {
                State.Left = new(p[2] <= 100 ? p[2] : -1, p[3] == 1);
                State.Right = new(p[4] <= 100 ? p[4] : -1, p[5] == 1);
                if (p.Length >= 8) State.Case = new(p[6] <= 100 ? p[6] : -1, p[7] == 1);
            }
            _stateChanged();
        }
        else if (cmd is 0x67 or 0x69 && p.Length >= 7)
        {
            State.AncMode = p[3] == 0 ? AncMode.Off : (p[4] == 1 ? AncMode.Transparency : AncMode.NoiseReduction);
            State.FocusOnVoice = p[5] == 1;
            if (p[6] is >= 1 and <= 20) State.AmbientVolume = p[6];
            _stateChanged();
        }
        else if (cmd is 0xE7 or 0xE9 && p.Length >= 3 && p[1] == 0x00) { State.HighQualityAudio = p[2] == 1; _stateChanged(); }
    }

    private void ParseBoseStream()
    {
        int off = 0;
        while (off + 4 <= _rxBuf.Length)
        {
            int block = _rxBuf[off], func = _rxBuf[off + 1], len = _rxBuf[off + 3];
            if (off + 4 + len > _rxBuf.Length) break;
            var p = Compat.Slice(_rxBuf, off + 4, len);
            if (block == 2 && func == 2 && p.Length >= 1 && p[0] <= 100) { State.Left = new(p[0], false); State.Right = new(p[0], false); _stateChanged(); }
            else if (block == 1 && func == 5 && p.Length >= 2) { State.AncMode = p[1] == 0 ? AncMode.Off : (p[0] >= 8 ? AncMode.Transparency : AncMode.NoiseReduction); _stateChanged(); }
            else if (block == 1 && func == 6 && p.Length >= 1) { State.AncMode = p[0] switch { 0 => AncMode.Off, 3 => AncMode.Transparency, _ => AncMode.NoiseReduction }; if (p[0] == 2) State.WindNoiseReduction = true; _stateChanged(); }
            else if (block == 1 && func == 10 && p.Length >= 1) { State.DualConnection = p[0] != 0; _stateChanged(); }
            else if (block == 1 && func == 11 && p.Length >= 1) { State.ProtocolSidetone = p[0] != 0; _stateChanged(); }
            else if (block == 1 && func == 4 && p.Length >= 1) { State.AutoOffMinutes = p[0]; _stateChanged(); }
            else if (block == 1 && func == 24 && p.Length >= 1) { State.AutoPlayPause = p[0] == 1; _stateChanged(); }
            else if (block == 1 && func == 27 && p.Length >= 1) { State.AutoAnswer = p[0] == 1; _stateChanged(); }
            else if (block == 31 && func == 10 && p.Length >= 5) { State.SpatialAudio = p[2] != 0; State.WindNoiseReduction = p[3] != 0; _stateChanged(); }
            off += 4 + len;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseSoundcoreStream()
    {
        byte[] prefix = [0x09, 0xFF, 0x00, 0x00, 0x01];
        int off = 0;
        while (off + 10 <= _rxBuf.Length)
        {
            if (!Compat.PrefixEquals(_rxBuf, off, prefix)) { off++; continue; }
            int cmd = (_rxBuf[off + 5] << 8) | _rxBuf[off + 6];
            int pktLen = _rxBuf[off + 7] | (_rxBuf[off + 8] << 8);
            if (pktLen < 10 || pktLen > 4096) { off++; continue; }
            if (off + pktLen > _rxBuf.Length) break;
            var body = Compat.Slice(_rxBuf, off + 9, pktLen - 10);
            if (cmd == 0x0101 && body.Length >= 5)
            {
                State.Left = new(ScaleSoundcoreBat(body[1]), body[3] == 1);
                State.Right = new(ScaleSoundcoreBat(body[2]), body[4] == 1);
                if (body.Length >= 10)
                {
                    _lastSoundcoreBody = Compat.Slice(body, body.Length - 4, 4);
                    State.AncMode = _lastSoundcoreBody[0] switch { 0x00 => _model.SupportsAdaptiveAnc && _lastSoundcoreBody[1] == 0x01 ? AncMode.Adaptive : AncMode.NoiseReduction, 0x01 => AncMode.Transparency, _ => AncMode.Off };
                }
                _stateChanged();
            }
            else if (cmd == 0x0103 && body.Length >= 2) { State.Left = new(ScaleSoundcoreBat(body[0]), State.Left.IsCharging); State.Right = new(ScaleSoundcoreBat(body[1]), State.Right.IsCharging); _stateChanged(); }
            else if (cmd == 0x0601 && body.Length >= 4)
            {
                _lastSoundcoreBody = Compat.Slice(body, 0, 4);
                State.AncMode = body[0] switch { 0x00 => _model.SupportsAdaptiveAnc && body[1] == 0x01 ? AncMode.Adaptive : AncMode.NoiseReduction, 0x01 => AncMode.Transparency, _ => AncMode.Off };
                _stateChanged();
            }
            off += pktLen;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseXiaomiStream()
    {
        int off = 0;
        while (off + 8 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xFE || _rxBuf[off + 1] != 0xDC || _rxBuf[off + 2] != 0xBA) { off++; continue; }
            int type = _rxBuf[off + 3], op = _rxBuf[off + 4];
            int len = (_rxBuf[off + 5] << 8) | _rxBuf[off + 6];
            int full = 7 + len + 1;
            if (off + full > _rxBuf.Length) break;
            if (_rxBuf[off + full - 1] != 0xEF) { off++; continue; }
            bool isRsp = (type & 0x40) == 0;
            int headerBody = isRsp ? 2 : 1;
            int seq = isRsp ? _rxBuf[off + 8] : _rxBuf[off + 7];
            var p = len > headerBody ? Compat.Slice(_rxBuf, off + 7 + headerBody, len - headerBody) : Array.Empty<byte>();
            HandleXiaomiPacket(isRsp, op, seq, p);
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleXiaomiPacket(bool isRsp, int op, int seq, byte[] p)
    {
        if (op == 0x50 && !isRsp && p.Length >= 17 && p[0] == 0x00)
        {
            var resp = XiaomiChallengeResponse(Compat.Slice(p, 1, 16));
            var outP = new byte[17]; outP[0] = 0x01;
            Buffer.BlockCopy(resp, 0, outP, 1, 16);
            _send(BuildXiaomiFrame(0x04, 0x50, seq, outP));
        }
        else if (op == 0x51 && !isRsp)
        {
            _send(BuildXiaomiFrame(0x04, 0x51, seq, [0x01]));
            _xiaomiAuthed = true;
            _log("Xiaomi SAFER+ authenticated");
            _send(BuildXiaomiReq(0x02, [0xFF, 0xFF, 0xFF, 0xFF]));
            _send(BuildXiaomiReq(0x09, [0xFF, 0xFF, 0xFF, 0xFF]));
            _send(BuildXiaomiGetCfg(0x002F));
            _send(BuildXiaomiGetCfg(0x0025));
            _send(BuildXiaomiGetCfg(0x0007));
        }
        else if (op is 0x02 or 0x09 or 0x0E && p.Length >= 3)
        {
            int l = p[0] & 0x7F, r = p[1] & 0x7F, c = p[2] & 0x7F;
            if (l <= 100 || r <= 100)
            {
                State.Left = new(l <= 100 ? l : -1, (p[0] & 0x80) != 0);
                State.Right = new(r <= 100 ? r : -1, (p[1] & 0x80) != 0);
                State.Case = new(c <= 100 ? c : -1, (p[2] & 0x80) != 0);
                _stateChanged();
            }
        }
        else if (op is 0xF3 or 0xF4)
        {
            foreach (var kv in ParseXiaomiCfgRecords(p))
            {
                if (kv.Key == 0x002F && kv.Value.Length > 0) State.GameMode = kv.Value[0] == 1;
                else if (kv.Key == 0x0025 && kv.Value.Length > 0 && kv.Value[0] == 1) State.AncMode = AncMode.Adaptive;
                else if (kv.Key == 0x0004 && kv.Value.Length > 0) State.DualConnection = kv.Value[0] == 1;
                else if (kv.Key == 0x0003 && kv.Value.Length > 0) State.AutoAnswer = kv.Value[0] == 1;
                else if (kv.Key == 0x0029 && kv.Value.Length > 0) State.DynamicAudio = kv.Value[0] == 1;
            }
            _stateChanged();
        }
    }

    private void ParseSennheiserStream()
    {
        int off = 0;
        while (off + 8 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xFF) { off++; continue; }
            int flags = _rxBuf[off + 2];
            bool longLen = (flags & 0x02) != 0;
            int hdr = longLen ? 9 : 8;
            if (off + hdr > _rxBuf.Length) break;
            int pLen = longLen ? ((_rxBuf[off + 3] << 8) | _rxBuf[off + 4]) : _rxBuf[off + 3];
            int full = hdr + pLen + ((flags & 0x01) != 0 ? 1 : 0);
            if (pLen > 4096) { off++; continue; }
            if (off + full > _rxBuf.Length) break;
            int vOff = longLen ? off + 5 : off + 4;
            int cmd = ((_rxBuf[vOff + 2] << 8) | _rxBuf[vOff + 3]) & ~0x0180;
            var p = pLen > 0 ? Compat.Slice(_rxBuf, off + hdr, pLen) : Array.Empty<byte>();
            HandleSennheiserPacket(cmd, p);
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void HandleSennheiserPacket(int cmd, byte[] p)
    {
        if (cmd == 0x0603 && p.Length >= 2) { State.Left = new(p[1], State.Left.IsCharging); State.Right = new(p[1], State.Right.IsCharging); _stateChanged(); }
        else if (cmd == 0x0602 && p.Length >= 2) { bool chg = p[1] == 1; State.Left = State.Left with { IsCharging = chg }; State.Right = State.Right with { IsCharging = chg }; _stateChanged(); }
        else if (cmd == 0x1A05 && p.Length >= 2 && p[1] == 1) { State.AncMode = AncMode.NoiseReduction; _stateChanged(); }
        else if (cmd == 0x1805 && p.Length >= 2 && p[1] == 1) { State.AncMode = AncMode.Transparency; _stateChanged(); }
        else if (cmd == 0x1A01 && p.Length >= 3 && p[1] == 0x01) { State.WindNoiseReduction = p[2] == 1; _stateChanged(); }
        else if (cmd == 0x1A01 && p.Length >= 3 && p[1] == 0x03 && p[2] == 1) { State.AncMode = AncMode.Adaptive; _stateChanged(); }
        else if (cmd == 0x080D && p.Length >= 2) { State.AutoPlayPause = p[1] == 1; _stateChanged(); }
        else if (cmd == 0x080B && p.Length >= 2) { State.AutoAnswer = p[1] == 1; _stateChanged(); }
        else if (cmd == 0x1607 && p.Length >= 2) { State.TouchLocked = p[1] == 0; _stateChanged(); }
        else if (cmd == 0x3605 && p.Length >= 2) { State.SpatialAudio = p[1] == 1; _stateChanged(); }
        else if (cmd == 0x3603 && p.Length >= 2) { State.HeadTracking = p[1] == 1; _stateChanged(); }
        else if (cmd == 0x060B && p.Length >= 2) { State.BatteryProtection = p[1] == 1; _stateChanged(); }
    }

    private void ParseJabraStream()
    {
        int off = 0;
        while (off + 6 <= _rxBuf.Length)
        {
            byte a0 = _rxBuf[off], a1 = _rxBuf[off + 1];
            if (!((a0 == 0x09 && a1 == 0x04) || (a0 == 0x04 && a1 == 0x09))) { off++; continue; }
            int len = _rxBuf[off + 3] & 0x3F;
            if (len < 6) { off++; continue; }
            if (off + len > _rxBuf.Length) break;
            int feat = (_rxBuf[off + 4] << 8) | _rxBuf[off + 5];
            var p = len > 6 ? Compat.Slice(_rxBuf, off + 6, len - 6) : Array.Empty<byte>();
            if (feat == 0x1202 && p.Length >= 2 && p[1] <= 100) { bool chg = (p[0] & 1) != 0; State.Left = new(p[1], chg); State.Right = new(p[1], chg); _stateChanged(); }
            else if (feat == 0x13BE && p.Length >= 2) { State.AncMode = p[1] switch { 1 => AncMode.Off, 2 => AncMode.Transparency, 4 => AncMode.NoiseReduction, _ => State.AncMode }; _stateChanged(); }
            else if (feat == 0x137C && p.Length >= 1) { State.ProtocolSidetone = p[0] == 0; _stateChanged(); }
            else if (feat == 0x1390 && p.Length >= 1) { State.AutoOffMinutes = p[0] * 15; _stateChanged(); }
            off += len;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParsePixelStream()
    {
        int off = 0;
        while (off < _rxBuf.Length)
        {
            int start = Array.IndexOf(_rxBuf, (byte)0x7E, off);
            if (start < 0) { _rxBuf = Array.Empty<byte>(); return; }
            int end = Array.IndexOf(_rxBuf, (byte)0x7E, start + 1);
            if (end < 0) { _rxBuf = Compat.Tail(_rxBuf, start); return; }
            if (end > start + 1)
            {
                var unesc = new MemoryStream();
                bool ok = true;
                for (int i = start + 1; i < end; i++)
                {
                    if (_rxBuf[i] == 0x7D) { if (++i >= end) { ok = false; break; } unesc.WriteByte((byte)(_rxBuf[i] ^ 0x20)); }
                    else unesc.WriteByte(_rxBuf[i]);
                }
                var raw = unesc.ToArray();
                if (ok && raw.Length >= 6)
                {
                    int dataEnd = raw.Length - 4, n = 0;
                    while (n < dataEnd && n < 5 && (raw[n] & 1) == 0) n++;
                    int rpcStart = n + 2;
                    if (rpcStart < dataEnd) HandlePixelRpc(Compat.Slice(raw, rpcStart, dataEnd - rpcStart));
                }
            }
            off = end;
        }
        _rxBuf = Array.Empty<byte>();
    }

    private void HandlePixelRpc(byte[] rpcBytes)
    {
        var fields = ReadProtoFields(rpcBytes);
        int ch = 0; uint mth = 0; byte[] p = Array.Empty<byte>();
        foreach (var (num, _, varint, bytes) in fields)
        {
            if (num == 2) ch = (int)varint;
            else if (num == 4) mth = (uint)varint;
            else if (num == 5) p = bytes;
        }
        if (ch > 0 && ch != _pixelChannel)
        {
            _pixelChannel = ch;
            _log($"Pixel Buds Maestro channel locked: {ch}");
            _send(BuildPixelRpc(ch, Hash65599("SubscribeRuntimeInfo")));
            _send(BuildPixelRpc(ch, Hash65599("SubscribeToSettingsChanges")));
            foreach (int sid in new[] { 13, 2, 4, 11, 15, 16, 17, 19, 22 })
                _send(BuildPixelReadSetting(ch, sid));
        }
        if (mth == Hash65599("SubscribeRuntimeInfo"))
        {
            foreach (var f in ReadProtoFields(p))
            {
                if (f.Num == 1 && f.Wire == 2)
                {
                    int lvl = -1, type = -1; bool chg = false;
                    foreach (var bf in ReadProtoFields(f.Bytes))
                    {
                        if (bf.Num == 1) type = (int)bf.Varint;
                        else if (bf.Num == 2) lvl = (int)bf.Varint;
                        else if (bf.Num == 3) chg = bf.Varint != 0;
                    }
                    if (lvl is >= 0 and <= 100)
                    {
                        if (type == 1) State.Left = new(lvl, chg);
                        else if (type == 2) State.Right = new(lvl, chg);
                        else if (type == 3) State.Case = new(lvl, chg);
                    }
                }
            }
            _stateChanged();
        }
        else if (mth == Hash65599("ReadSetting") || mth == Hash65599("SubscribeToSettingsChanges"))
        {
            foreach (var f in ReadProtoFields(p))
            {
                if (f.Wire != 2) continue;
                foreach (var sf in ReadProtoFields(f.Bytes))
                {
                    switch (sf.Num)
                    {
                        case 13: State.AncMode = sf.Varint switch { 1 => AncMode.Off, 2 => AncMode.NoiseReduction, 3 => AncMode.Transparency, 4 => AncMode.Adaptive, _ => State.AncMode }; break;
                        case 2: State.AutoPlayPause = sf.Varint != 0; break;
                        case 4: State.TouchLocked = sf.Varint == 0; break;
                        case 11: State.DualConnection = sf.Varint != 0; break;
                        case 15: State.DynamicAudio = sf.Varint != 0; break;
                        case 17:
                            int raw = (int)sf.Varint; int v = raw >> 1;
                            State.AudioBalance = (raw & 1) != 0 ? Compat.Clamp(v + 1, -100, 100) : Compat.Clamp(-v, -100, 100);
                            break;
                        case 19: State.HardwareMono = sf.Varint != 0; break;
                        case 22: State.ConversationDetection = sf.Varint != 0; break;
                    }
                }
            }
            _stateChanged();
        }
    }

    private void ParseEdifierStream()
    {
        int off = 0;
        while (off + 5 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xBB && _rxBuf[off] != 0xCC) { off++; continue; }
            int len = _rxBuf[off + 1];
            if (len < 1 || len > 128) { off++; continue; }
            int full = 2 + len + 2;
            if (off + full > _rxBuf.Length) break;
            int cmd = _rxBuf[off + 2];
            var p = len > 1 ? Compat.Slice(_rxBuf, off + 3, len - 1) : Array.Empty<byte>();
            if (cmd == 0xD0 && p.Length >= 2)
            {
                State.Left = new((p[0] & 0x7F) <= 100 ? (p[0] & 0x7F) : -1, (p[0] & 0x80) != 0);
                State.Right = new((p[1] & 0x7F) <= 100 ? (p[1] & 0x7F) : -1, (p[1] & 0x80) != 0);
                if (p.Length >= 3) State.Case = new((p[2] & 0x7F) <= 100 ? (p[2] & 0x7F) : -1, (p[2] & 0x80) != 0);
                _stateChanged();
            }
            else if (cmd == 0xC1 && p.Length >= 1) { State.AncMode = p[0] switch { 0 or 1 => AncMode.Off, 2 => AncMode.NoiseReduction, 3 => AncMode.Transparency, _ => State.AncMode }; _stateChanged(); }
            else if (cmd is 0x08 or 0x09 && p.Length >= 1) { State.GameMode = p[0] == 1; _stateChanged(); }
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseSoundPeatsStream()
    {
        int off = 0;
        while (off + 8 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xFF || _rxBuf[off + 1] != 0x04) { off++; continue; }
            int pLen = _rxBuf[off + 3];
            int full = 8 + pLen;
            if (off + full > _rxBuf.Length) break;
            int cmd = (_rxBuf[off + 6] << 8) | _rxBuf[off + 7];
            var p = pLen > 0 ? Compat.Slice(_rxBuf, off + 8, pLen) : Array.Empty<byte>();
            if (cmd == 0x0306 && p.Length >= 1 && p[0] <= 100) { State.Left = new(p[0], false); _stateChanged(); }
            else if (cmd == 0x0307 && p.Length >= 1 && p[0] <= 100) { State.Right = new(p[0], false); _stateChanged(); }
            else if (cmd == 0x0323 && p.Length >= 1 && p[0] <= 100) { State.Case = new(p[0], false); _stateChanged(); }
            else if (cmd == 0x0310 && p.Length >= 1) { State.AncMode = p[0] switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, _ => State.AncMode }; _stateChanged(); }
            else if (cmd == 0x030E && p.Length >= 1) { State.GameMode = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x030C && p.Length >= 1) { State.AutoPlayPause = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x0314 && p.Length >= 1) { State.DualConnection = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x0338 && p.Length >= 1) { State.HighQualityAudio = p[0] == 1; _stateChanged(); }
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseOneMoreStream()
    {
        int off = 0;
        while (off + 9 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0x01) { off++; continue; }
            int cmd = (_rxBuf[off + 2] << 8) | _rxBuf[off + 3];
            int len = (_rxBuf[off + 4] << 8) | _rxBuf[off + 5];
            if (len > 1024) { off++; continue; }
            if (off + 9 + len > _rxBuf.Length) break;
            var p = len > 0 ? Compat.Slice(_rxBuf, off + 9, len) : Array.Empty<byte>();
            if (cmd == 0x004E && p.Length >= 10)
            {
                State.Left = new(p[4] is >= 1 and <= 100 ? p[4] : -1, false);
                State.Right = new(p[8] is >= 1 and <= 100 ? p[8] : -1, false);
                State.Case = new(p[9] is >= 1 and <= 100 ? p[9] : -1, false);
                _stateChanged();
            }
            else if (cmd == 0x005F && p.Length >= 1) { State.AncMode = p[0] switch { 0 => AncMode.Off, 7 => AncMode.Adaptive, 3 or 5 or 6 => AncMode.Transparency, _ => AncMode.NoiseReduction }; _stateChanged(); }
            else if (cmd == 0x006C && p.Length >= 1) { State.GameMode = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x0077 && p.Length >= 1) { State.DualConnection = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x0083 && p.Length >= 1) { State.SpatialAudio = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x0063 && p.Length >= 1) { State.AutoPlayPause = p[0] == 1; _stateChanged(); }
            off += 9 + len;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseEarFunStream()
    {
        int off = 0;
        if (_model.IsEarFunQcc)
        {
            while (off + 6 <= _rxBuf.Length)
            {
                if (_rxBuf[off] != 0xFF) { off++; continue; }
                int flags = _rxBuf[off + 2];
                int n = (flags & 2) != 0 ? ((_rxBuf[off + 3] << 8) | _rxBuf[off + 4]) : _rxBuf[off + 3];
                int hl = (flags & 2) != 0 ? 5 : 4;
                int total = hl + 4 + n + ((flags & 1) != 0 ? 1 : 0);
                if (off + total > _rxBuf.Length) break;
                int cid = _rxBuf[off + hl + 3];
                int dStart = off + hl + 5, dEnd = off + hl + 4 + n;
                if (dEnd > dStart)
                {
                    byte v = _rxBuf[dStart];
                    if (cid == 0x06 && v <= 100) State.Left = new(v, false);
                    else if (cid == 0x07 && v <= 100) State.Right = new(v, false);
                    else if (cid == 0x17 && v <= 100) State.Case = new(v, false);
                    else if (cid == 0x15) State.AncMode = v switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, _ => State.AncMode };
                    else if (cid == 0x13) State.GameMode = v == 1;
                    else if (cid == 0x26) State.DualConnection = v == 1;
                    _stateChanged();
                }
                off += total;
            }
        }
        else
        {
            while (off + 6 <= _rxBuf.Length)
            {
                if (_rxBuf[off] != 0xEF) { off++; continue; }
                int len = _rxBuf[off + 3];
                int total = len + 6;
                if (off + total > _rxBuf.Length) break;
                if (_rxBuf[off + total - 1] != 0xFE) { off++; continue; }
                int cmd = (_rxBuf[off + 1] << 8) | _rxBuf[off + 2];
                var p = len > 0 ? Compat.Slice(_rxBuf, off + 4, len) : Array.Empty<byte>();
                if (cmd == 0x1014 && p.Length >= 2) { State.Left = new(p[0] <= 100 ? p[0] : -1, false); State.Right = new(p[1] <= 100 ? p[1] : -1, false); _stateChanged(); }
                else if (cmd == 0x1018 && p.Length >= 1 && p[0] <= 100) { State.Case = new(p[0], false); _stateChanged(); }
                else if (cmd == 0x2080 && p.Length >= 1) { State.AncMode = p[0] switch { 1 => AncMode.Off, 2 => AncMode.Transparency, _ => AncMode.NoiseReduction }; _stateChanged(); }
                else if (cmd == 0x2030 && p.Length >= 1) { State.GameMode = p[0] == 2; _stateChanged(); }
                else if (cmd == 0x2140 && p.Length >= 1) { State.DualConnection = p[0] == 2; _stateChanged(); }
                else if (cmd == 0x2190 && p.Length >= 1) { State.SpatialAudio = p[0] == 2; _stateChanged(); }
                off += total;
            }
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseAirohaStream()
    {
        int off = 0;
        while (off + 6 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0x05) { off++; continue; }
            int len = _rxBuf[off + 2] | (_rxBuf[off + 3] << 8);
            if (len < 2 || len > 512) { off++; continue; }
            int full = 4 + len;
            if (off + full > _rxBuf.Length) break;
            int cmd = _rxBuf[off + 4] | (_rxBuf[off + 5] << 8);
            var p = len > 2 ? Compat.Slice(_rxBuf, off + 6, len - 2) : Array.Empty<byte>();
            if (cmd == 0x0CD6 && p.Length >= 3 && p[0] == 0 && p[2] <= 100) { if (p[1] == 1) State.Right = new(p[2], false); else State.Left = new(p[2], false); _stateChanged(); }
            else if (cmd == 0x1200 && p.Length >= 2)
            {
                if (p[0] == 0x01) State.AncMode = AncMode.Off;
                else if (p[0] == 0x00) State.AncMode = p.Length >= 4 && p[3] == 0x01 ? AncMode.Transparency : AncMode.NoiseReduction;
                _stateChanged();
            }
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    private void ParseHuilianStream()
    {
        int off = 0;
        while (off + 3 <= _rxBuf.Length)
        {
            if (_rxBuf[off] != 0xC0) { off++; continue; }
            int cmd = _rxBuf[off + 1], len = _rxBuf[off + 2];
            if (len > 220) { off++; continue; }
            int full = 3 + len;
            if (off + full > _rxBuf.Length) break;
            var p = len > 0 ? Compat.Slice(_rxBuf, off + 3, len) : Array.Empty<byte>();
            if (cmd == 0x09 && p.Length >= 3)
            {
                State.Left = new((p[0] & 0x7F) <= 100 ? (p[0] & 0x7F) : -1, (p[0] & 0x80) != 0);
                State.Right = new((p[1] & 0x7F) <= 100 ? (p[1] & 0x7F) : -1, (p[1] & 0x80) != 0);
                State.Case = new((p[2] & 0x7F) <= 100 ? (p[2] & 0x7F) : -1, (p[2] & 0x80) != 0);
                _stateChanged();
            }
            else if (cmd == 0x59 && p.Length >= 1) { State.AncMode = p[0] switch { 0 => AncMode.Off, 1 => AncMode.NoiseReduction, 2 => AncMode.Transparency, 5 => AncMode.Adaptive, _ => State.AncMode }; _stateChanged(); }
            else if (cmd == 0x5E && p.Length >= 1) { State.GameMode = p[0] == 1; _stateChanged(); }
            else if (cmd == 0x55 && p.Length >= 1) { State.AutoPlayPause = p[0] == 1; _stateChanged(); }
            off += full;
        }
        _rxBuf = Compat.Tail(_rxBuf, off);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // FRAME BUILDERS & HELPERS
    // ═════════════════════════════════════════════════════════════════════════

    private int NextSeq() => Interlocked.Increment(ref _seq) & 0xFF;
    private int NextCenturionSwId() => (_centurionSwId = (_centurionSwId % 14) + 1);

    private static byte LevelToNothing(AncLevel? l) => l switch { AncLevel.Comfort => 0x03, AncLevel.General => 0x02, AncLevel.Dynamic => 0x04, _ => 0x01 };
    private static int ScaleSoundcoreBat(int raw) => raw < 0 || raw > 100 ? -1 : (raw <= 5 ? Compat.Clamp(raw * 20, 0, 100) : raw);
    private static float IGain(int[] g, int idx, int min, int max) => idx < g.Length ? Compat.Clamp(g[idx], min, max) : 0f;

    private static byte[] BuildCenturionSpp(int featIdx, int fnId, int swId, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int cplLen = 3 + payload.Length;
        var outBuf = new byte[3 + cplLen + 2];
        outBuf[0] = 0x13;
        outBuf[1] = (byte)(0xA0 | ((cplLen >> 8) & 0x0F));
        outBuf[2] = (byte)(cplLen & 0xFF);
        outBuf[3] = 0x00;
        outBuf[4] = (byte)(featIdx & 0xFF);
        outBuf[5] = (byte)(((fnId & 0x0F) << 4) | (swId & 0x0F));
        if (payload.Length > 0) Buffer.BlockCopy(payload, 0, outBuf, 6, payload.Length);
        ushort crc = Crc16Mcrf4xx(outBuf, 0, 3 + cplLen);
        outBuf[3 + cplLen] = (byte)(crc & 0xFF);
        outBuf[4 + cplLen] = (byte)(crc >> 8);
        return outBuf;
    }

    private static ushort Crc16Mcrf4xx(byte[] data, int start, int endExclusive)
    {
        ushort crc = 0xFFFF;
        for (int i = start; i < endExclusive; i++)
        {
            crc ^= data[i];
            for (int bit = 0; bit < 8; bit++) crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0x8408 : crc >> 1);
        }
        return crc;
    }

    private static byte[] BuildRealmeTl(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int outerLen = 5 + payload.Length + 2;
        var ms = new MemoryStream();
        ms.WriteByte(0xAA);
        int v = outerLen;
        while ((v & ~0x7F) != 0) { ms.WriteByte((byte)((v & 0x7F) | 0x80)); v >>= 7; }
        ms.WriteByte((byte)(v & 0x7F));
        ms.WriteByte(0x00); ms.WriteByte(0x00);
        ms.WriteByte((byte)(cmd & 0xFF)); ms.WriteByte((byte)((cmd >> 8) & 0xFF));
        ms.WriteByte(0x00);
        ms.WriteByte((byte)(payload.Length & 0xFF)); ms.WriteByte((byte)((payload.Length >> 8) & 0xFF));
        if (payload.Length > 0) ms.Write(payload, 0, payload.Length);
        return ms.ToArray();
    }

    private static byte[] BuildHuawei(int cmd, params int[] readTypes)
        => BuildHuaweiPairs(cmd, readTypes.Select(t => (t, Array.Empty<byte>())).ToList());

    private static byte[] BuildHuaweiPairs(int cmd, List<(int Type, byte[] Val)> pairs)
    {
        var body = new MemoryStream();
        body.WriteByte((byte)((cmd >> 8) & 0xFF));
        body.WriteByte((byte)(cmd & 0xFF));
        foreach (var (t, v) in pairs) { body.WriteByte((byte)t); body.WriteByte((byte)v.Length); if (v.Length > 0) body.Write(v, 0, v.Length); }
        var b = body.ToArray();
        int len = b.Length + 1;
        var raw = new byte[4 + b.Length + 2];
        raw[0] = 0x5A; raw[1] = (byte)(len >> 8); raw[2] = (byte)len; raw[3] = 0x00;
        Buffer.BlockCopy(b, 0, raw, 4, b.Length);
        ushort crc = Crc16Xmodem(raw, 4 + b.Length);
        raw[4 + b.Length] = (byte)(crc >> 8); raw[5 + b.Length] = (byte)(crc & 0xFF);
        return raw;
    }

    private static Dictionary<int, byte[]> ParseHuaweiTlv(byte[] data)
    {
        var dict = new Dictionary<int, byte[]>();
        int i = 0;
        while (i + 2 <= data.Length)
        {
            int t = data[i], l = data[i + 1]; i += 2;
            if (i + l > data.Length) break;
            dict[t] = Compat.Slice(data, i, l);
            i += l;
        }
        return dict;
    }

    private byte[] BuildNothing(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int bodyLen = 8 + payload.Length;
        var raw = new byte[bodyLen + 2];
        raw[0] = 0x55; raw[1] = 0x60; raw[2] = 0x01;
        raw[3] = (byte)(cmd & 0xFF); raw[4] = (byte)(cmd >> 8);
        raw[5] = (byte)(payload.Length & 0xFF); raw[6] = (byte)(payload.Length >> 8);
        raw[7] = (byte)NextSeq();
        if (payload.Length > 0) Buffer.BlockCopy(payload, 0, raw, 8, payload.Length);
        ushort crc = 0xFFFF;
        for (int i = 0; i < bodyLen; i++) { crc ^= raw[i]; for (int bit = 0; bit < 8; bit++) crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1); }
        raw[bodyLen] = (byte)(crc & 0xFF); raw[bodyLen + 1] = (byte)(crc >> 8);
        return raw;
    }

    private static byte[] BuildGalaxy(int msgId, byte[] payload, bool legacy)
    {
        int size = 1 + payload.Length + 2;
        var crcBuf = new byte[1 + payload.Length];
        crcBuf[0] = (byte)msgId;
        Buffer.BlockCopy(payload, 0, crcBuf, 1, payload.Length);
        ushort crc = 0;
        foreach (byte b in crcBuf) { crc ^= (ushort)(b << 8); for (int bit = 0; bit < 8; bit++) crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1); }
        var outBuf = new byte[4 + size];
        outBuf[0] = (byte)(legacy ? 0xFE : 0xFD);
        outBuf[1] = (byte)(legacy ? 0x00 : (size & 0xFF));
        outBuf[2] = (byte)(legacy ? (size & 0xFF) : ((size >> 8) & 0x03));
        outBuf[3] = (byte)msgId;
        Buffer.BlockCopy(payload, 0, outBuf, 4, payload.Length);
        outBuf[4 + payload.Length] = (byte)(crc & 0xFF); outBuf[5 + payload.Length] = (byte)(crc >> 8); outBuf[6 + payload.Length] = (byte)(legacy ? 0xEE : 0xDD);
        return outBuf;
    }

    private static byte[] BuildSony(byte dataType, int seq, byte[] payload)
    {
        var raw = new byte[7 + payload.Length];
        raw[0] = dataType; raw[1] = (byte)seq;
        raw[2] = (byte)(payload.Length >> 24); raw[3] = (byte)(payload.Length >> 16);
        raw[4] = (byte)(payload.Length >> 8); raw[5] = (byte)payload.Length;
        Buffer.BlockCopy(payload, 0, raw, 6, payload.Length);
        int sum = 0;
        for (int i = 0; i < 6 + payload.Length; i++) sum = (sum + raw[i]) & 0xFF;
        raw[6 + payload.Length] = (byte)sum;
        var ms = new MemoryStream();
        ms.WriteByte(0x3E);
        foreach (byte b in raw) { if (b is 0x3C or 0x3D or 0x3E) { ms.WriteByte(0x3D); ms.WriteByte((byte)(b & 0xEF)); } else ms.WriteByte(b); }
        ms.WriteByte(0x3C);
        return ms.ToArray();
    }

    private static byte[] BuildBose(byte block, byte func, byte op, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[4 + payload.Length];
        outBuf[0] = block; outBuf[1] = func; outBuf[2] = (byte)(op & 0x0F); outBuf[3] = (byte)payload.Length;
        Buffer.BlockCopy(payload, 0, outBuf, 4, payload.Length);
        return outBuf;
    }

    private static byte[] BuildSoundcore(int cmd, byte[]? body = null)
    {
        body ??= Array.Empty<byte>();
        int total = 10 + body.Length;
        var outBuf = new byte[total];
        outBuf[0] = 0x08; outBuf[1] = 0xEE;
        outBuf[5] = (byte)(cmd >> 8); outBuf[6] = (byte)(cmd & 0xFF);
        outBuf[7] = (byte)(total & 0xFF); outBuf[8] = (byte)(total >> 8);
        Buffer.BlockCopy(body, 0, outBuf, 9, body.Length);
        int sum = 0;
        for (int i = 0; i < total - 1; i++) sum = (sum + outBuf[i]) & 0xFF;
        outBuf[total - 1] = (byte)sum;
        return outBuf;
    }

    private static byte[] BuildSennheiser(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[8 + payload.Length];
        outBuf[0] = 0xFF; outBuf[1] = 0x03; outBuf[2] = 0x00; outBuf[3] = (byte)payload.Length;
        outBuf[4] = 0x04; outBuf[5] = 0x95;
        outBuf[6] = (byte)(cmd >> 8); outBuf[7] = (byte)(cmd & 0xFF);
        Buffer.BlockCopy(payload, 0, outBuf, 8, payload.Length);
        return outBuf;
    }

    private byte[] BuildJabra(int type, int feat, byte[]? data = null)
    {
        data ??= Array.Empty<byte>();
        var outBuf = new byte[6 + data.Length];
        outBuf[0] = 0x04; outBuf[1] = 0x09; outBuf[2] = (byte)NextSeq();
        outBuf[3] = (byte)((type & 0xC0) | ((6 + data.Length) & 0x3F));
        outBuf[4] = (byte)(feat >> 8); outBuf[5] = (byte)(feat & 0xFF);
        Buffer.BlockCopy(data, 0, outBuf, 6, data.Length);
        return outBuf;
    }

    private static byte[] BuildEdifier(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int len = 1 + payload.Length;
        var outBuf = new byte[2 + len + 2];
        outBuf[0] = 0xAA; outBuf[1] = (byte)len; outBuf[2] = (byte)cmd;
        Buffer.BlockCopy(payload, 0, outBuf, 3, payload.Length);
        int sum = 0x2019;
        for (int i = 0; i < 2 + len; i++) sum += outBuf[i];
        outBuf[2 + len] = (byte)(sum >> 8); outBuf[3 + len] = (byte)(sum & 0xFF);
        return outBuf;
    }

    private static byte[] BuildSoundPeats(int cmd, byte[]? payload = null, int vendor = 0x000A)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[8 + payload.Length];
        outBuf[0] = 0xFF; outBuf[1] = 0x04; outBuf[2] = 0x00; outBuf[3] = (byte)payload.Length;
        outBuf[4] = (byte)(vendor >> 8); outBuf[5] = (byte)vendor;
        outBuf[6] = (byte)(cmd >> 8); outBuf[7] = (byte)cmd;
        Buffer.BlockCopy(payload, 0, outBuf, 8, payload.Length);
        return outBuf;
    }

    private static byte[] BuildOneMore(int cmd, int seq, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[9 + payload.Length];
        outBuf[0] = 0x11; outBuf[1] = 0x01;
        outBuf[2] = (byte)(cmd >> 8); outBuf[3] = (byte)cmd;
        outBuf[4] = (byte)(payload.Length >> 8); outBuf[5] = (byte)payload.Length;
        outBuf[6] = (byte)(seq >> 8); outBuf[7] = (byte)seq;
        byte xor = 0; for (int i = 0; i < 8; i++) xor ^= outBuf[i];
        outBuf[8] = xor;
        Buffer.BlockCopy(payload, 0, outBuf, 9, payload.Length);
        return outBuf;
    }

    private static byte[] BuildEarFunEf(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[6 + payload.Length];
        outBuf[0] = 0xEF; outBuf[1] = (byte)(cmd >> 8); outBuf[2] = (byte)cmd; outBuf[3] = (byte)payload.Length;
        int sum = payload.Length;
        for (int i = 0; i < payload.Length; i++) { outBuf[4 + i] = payload[i]; sum += payload[i]; }
        outBuf[4 + payload.Length] = (byte)(sum & 0xFF); outBuf[5 + payload.Length] = 0xFE;
        return outBuf;
    }

    private static byte[] BuildEarFunQcc(int cid, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[8 + payload.Length];
        outBuf[0] = 0xFF; outBuf[1] = 0x04; outBuf[3] = (byte)payload.Length; outBuf[5] = 0x0A; outBuf[6] = 0x03; outBuf[7] = (byte)cid;
        Buffer.BlockCopy(payload, 0, outBuf, 8, payload.Length);
        return outBuf;
    }

    private static byte[] BuildAiroha(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int len = 2 + payload.Length;
        var outBuf = new byte[6 + payload.Length];
        outBuf[0] = 0x05; outBuf[1] = 0x5A; outBuf[2] = (byte)len; outBuf[3] = (byte)(len >> 8);
        outBuf[4] = (byte)cmd; outBuf[5] = (byte)(cmd >> 8);
        Buffer.BlockCopy(payload, 0, outBuf, 6, payload.Length);
        return outBuf;
    }

    private static byte[] BuildHuilian(int cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        var outBuf = new byte[2 + payload.Length];
        outBuf[0] = 0xC0; outBuf[1] = (byte)cmd;
        Buffer.BlockCopy(payload, 0, outBuf, 2, payload.Length);
        return outBuf;
    }

    // ─── Xiaomi SAFER+ & RCSP ───────────────────────────────────────────────

    private byte[] BuildXiaomiAuthStart() { var p = new byte[17]; for (int i = 1; i <= 16; i++) p[i] = (byte)(i * 17); return BuildXiaomiReq(0x50, p); }
    private byte[] BuildXiaomiReq(int op, byte[] payload) => BuildXiaomiFrame(0xC4, op, NextSeq(), payload);
    private byte[] BuildXiaomiGetCfg(int key) => BuildXiaomiReq(0xF3, [(byte)(key >> 8), (byte)key]);
    private byte[] BuildXiaomiSetCfg(int key, byte[] val) { var p = new byte[3 + val.Length]; p[0] = (byte)(2 + val.Length); p[1] = (byte)(key >> 8); p[2] = (byte)key; Buffer.BlockCopy(val, 0, p, 3, val.Length); return BuildXiaomiReq(0xF2, p); }

    private static byte[] BuildXiaomiFrame(int type, int op, int seq, byte[] payload)
    {
        bool isRsp = (type & 0x40) == 0;
        int len = payload.Length + (isRsp ? 2 : 1);
        var outBuf = new byte[7 + len + 1];
        outBuf[0] = 0xFE; outBuf[1] = 0xDC; outBuf[2] = 0xBA; outBuf[3] = (byte)type; outBuf[4] = (byte)op;
        outBuf[5] = (byte)(len >> 8); outBuf[6] = (byte)(len & 0xFF);
        int pos = 7; if (isRsp) outBuf[pos++] = 0x00; outBuf[pos++] = (byte)seq;
        Buffer.BlockCopy(payload, 0, outBuf, pos, payload.Length);
        outBuf[pos + payload.Length] = 0xEF;
        return outBuf;
    }

    private static Dictionary<int, byte[]> ParseXiaomiCfgRecords(byte[] p)
    {
        var res = new Dictionary<int, byte[]>();
        int pos = 0;
        while (pos + 3 <= p.Length)
        {
            int len = p[pos], key = (p[pos + 1] << 8) | p[pos + 2];
            if (len == 0xFF) { if (pos + 5 > p.Length) break; int ext = (p[pos + 3] << 8) | p[pos + 4]; if (pos + 5 + ext > p.Length) break; res[key] = Compat.Slice(p, pos + 5, ext); pos += 5 + ext; }
            else { if (len < 2 || pos + 1 + len > p.Length) break; res[key] = Compat.Slice(p, pos + 3, len - 2); pos += 1 + len; }
        }
        return res;
    }

    private static byte[] XiaomiChallengeResponse(byte[] challenge)
    {
        var exp = new int[256]; var log = new int[256]; var bias = new int[16, 16];
        int PowMod(int b, int e, int m) { int r = 1; b %= m; while (e > 0) { if ((e & 1) != 0) r = r * b % m; b = b * b % m; e >>= 1; } return r; }
        for (int i = 0; i < 256; i++) { int v = PowMod(45, i, 257); exp[i] = v == 256 ? 0 : v; log[exp[i]] = i; }
        for (int k = 0; k < 16; k++) for (int j = 0; j < 16; j++) { int v = PowMod(45, PowMod(45, 17 * (k + 2) + j + 1, 257), 257); bias[k, j] = v == 256 ? 0 : v; }
        int[] input = [0x11, 0x22, 0x33, 0x33, 0x22, 0x11, 0x11, 0x22, 0x33, 0x33, 0x22, 0x11, 0x11, 0x22, 0x33, 0x33];
        var keys = new int[17][]; for (int i = 0; i < 17; i++) keys[i] = new int[16];
        for (int i = 0; i < 16; i++) keys[0][i] = challenge[i]; keys[0][15] ^= 6;
        var reg = new int[17]; for (int i = 0; i < 16; i++) { reg[i] = keys[0][i]; reg[16] ^= keys[0][i]; }
        for (int k = 1; k <= 16; k++) { for (int i = 0; i <= 16; i++) reg[i] = ((reg[i] << 3) | (reg[i] >> 5)) & 0xFF; for (int i = 0; i < 16; i++) keys[k][i] = (reg[(k + i) % 17] + bias[k - 1, i]) & 0xFF; }
        int[] shuffle = [8, 11, 12, 15, 2, 1, 6, 5, 10, 9, 14, 13, 0, 7, 4, 3];
        var vArr = (int[])input.Clone();
        bool XorLane(int i) => ((0x9999 >> i) & 1) != 0;
        for (int r = 0; r < 8; r++)
        {
            if (r == 2) for (int i = 0; i < 16; i++) vArr[i] = XorLane(i) ? (vArr[i] ^ input[i]) : ((vArr[i] + input[i]) & 0xFF);
            for (int i = 0; i < 16; i++) vArr[i] = XorLane(i) ? (exp[vArr[i] ^ keys[2 * r][i]] + keys[2 * r + 1][i]) & 0xFF : (log[(vArr[i] + keys[2 * r][i]) & 0xFF] ^ keys[2 * r + 1][i]);
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < 16; i += 2) { int a = vArr[i], b = vArr[i + 1]; vArr[i] = (2 * a + b) & 0xFF; vArr[i + 1] = (a + b) & 0xFF; }
                if (pass == 3) break;
                var cp = (int[])vArr.Clone(); for (int j = 0; j < 16; j++) vArr[j] = cp[shuffle[j]];
            }
        }
        var outBytes = new byte[16];
        for (int i = 0; i < 16; i++) outBytes[i] = (byte)((XorLane(i) ? (vArr[i] ^ keys[16][i]) : (vArr[i] + keys[16][i])) & 0xFF);
        return outBytes;
    }

    // ─── Pixel Buds Maestro HDLC + Pigweed RPC ──────────────────────────────

    private static uint Hash65599(string s) { uint h = (uint)s.Length, coeff = 65599u; foreach (char c in s) { h += coeff * (byte)c; coeff *= 65599u; } return h; }
    private static byte[] BuildPixelReadSetting(int ch, int sid) { var ms = new MemoryStream(); PutVarintField(ms, 4, (ulong)sid); return BuildPixelRpc(ch, Hash65599("ReadSetting"), ms.ToArray()); }
    private static byte[] BuildPixelWriteSetting(int ch, int sid, long val) { var sv = new MemoryStream(); PutVarintField(sv, sid, (ulong)val); var msg = new MemoryStream(); PutBytesField(msg, 4, sv.ToArray()); return BuildPixelRpc(ch, Hash65599("WriteSetting"), msg.ToArray()); }

    private static byte[] BuildPixelRpc(int channel, uint method, byte[]? payload = null)
    {
        int[] remotes = [2, 3, 5, 4, 6];
        int idx = channel - 18;
        int addr = (idx >= 0 && idx < 10) ? ((idx < 5 ? 10 : 13) << 6) | (remotes[idx % 5] << 10) : 0;
        var rpc = new MemoryStream();
        PutVarintField(rpc, 2, (ulong)channel); PutFixed32Field(rpc, 3, Hash65599("maestro_pw.Maestro")); PutFixed32Field(rpc, 4, method);
        if (payload is { Length: > 0 }) PutBytesField(rpc, 5, payload);
        var body = new MemoryStream();
        while ((addr >> 7) != 0) { body.WriteByte((byte)((addr & 0x7F) << 1)); addr >>= 7; }
        body.WriteByte((byte)(((addr & 0x7F) << 1) | 1)); body.WriteByte(0x03);
        var rpcArr = rpc.ToArray(); body.Write(rpcArr, 0, rpcArr.Length);
        uint crc = Crc32(body.ToArray());
        for (int i = 0; i < 4; i++) body.WriteByte((byte)((crc >> (8 * i)) & 0xFF));
        var outMs = new MemoryStream();
        outMs.WriteByte(0x7E);
        foreach (byte b in body.ToArray()) { if (b is 0x7E or 0x7D) { outMs.WriteByte(0x7D); outMs.WriteByte((byte)(b ^ 0x20)); } else outMs.WriteByte(b); }
        outMs.WriteByte(0x7E);
        return outMs.ToArray();
    }

    private static void PutVarint(Stream s, ulong v) { while ((v >> 7) != 0) { s.WriteByte((byte)((v & 0x7F) | 0x80)); v >>= 7; } s.WriteByte((byte)(v & 0x7F)); }
    private static void PutVarintField(Stream s, int f, ulong v) { PutVarint(s, (ulong)(f << 3)); PutVarint(s, v); }
    private static void PutFixed32Field(Stream s, int f, uint v) { PutVarint(s, (ulong)((f << 3) | 5)); for (int i = 0; i < 4; i++) s.WriteByte((byte)((v >> (8 * i)) & 0xFF)); }
    private static void PutBytesField(Stream s, int f, byte[] b) { PutVarint(s, (ulong)((f << 3) | 2)); PutVarint(s, (ulong)b.Length); s.Write(b, 0, b.Length); }
    private static void WriteFloatLe(Stream s, float f) { var b = BitConverter.GetBytes(f); s.Write(b, 0, b.Length); }
    private static void WriteNothingBand(Stream s, byte type, float gain, float freq, float q) { s.WriteByte(type); WriteFloatLe(s, gain); WriteFloatLe(s, freq); WriteFloatLe(s, q); }

    private static List<(int Num, int Wire, ulong Varint, byte[] Bytes)> ReadProtoFields(byte[] data)
    {
        var list = new List<(int, int, ulong, byte[])>();
        int pos = 0;
        ulong? ReadV() { ulong r = 0; int sh = 0; while (pos < data.Length && sh < 64) { byte b = data[pos++]; r |= (ulong)(b & 0x7F) << sh; if ((b & 0x80) == 0) return r; sh += 7; } return null; }
        while (pos < data.Length)
        {
            var tag = ReadV(); if (tag == null) break;
            int num = (int)(tag.Value >> 3), wire = (int)(tag.Value & 7);
            if (wire == 0) { var v = ReadV(); if (v == null) break; list.Add((num, wire, v.Value, Array.Empty<byte>())); }
            else if (wire == 1) { if (pos + 8 > data.Length) break; pos += 8; }
            else if (wire == 2) { var l = ReadV(); if (l == null || (int)l.Value < 0 || pos + (int)l.Value > data.Length) break; list.Add((num, wire, 0, Compat.Slice(data, pos, (int)l.Value))); pos += (int)l.Value; }
            else if (wire == 5) { if (pos + 4 > data.Length) break; uint v = BitConverter.ToUInt32(data, pos); pos += 4; list.Add((num, wire, v, Array.Empty<byte>())); }
            else break;
        }
        return list;
    }

    private static ushort Crc16Xmodem(byte[] data, int len)
    {
        ushort crc = 0;
        for (int i = 0; i < len; i++) { crc ^= (ushort)(data[i] << 8); for (int b = 0; b < 8; b++) crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1); }
        return crc;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1; }
        return ~crc;
    }
}
