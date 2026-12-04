namespace RealnessDesktop.Models;

public enum ProtocolFamily
{
    None,
    RealmeTl,
    HuaweiSpp,
    HonorChoiceSpp,
    NothingSpp,
    GalaxyBudsSpp,
    SonyMdrSpp,
    BoseBmapSpp,
    SoundcoreSpp,
    XiaomiSpp,
    SennheiserGaiaSpp,
    JabraSpp,
    PixelBudsSpp,
    EdifierSpp,
    SoundPeatsSpp,
    OneMoreSpp,
    EarFunSpp,
    AirohaRace,
    HuilianSpp,
    JieliRcsp,
    LogitechHid,
    LogitechCenturion,
    BtStandard
}

public enum AncMode { NoiseReduction, Adaptive, Off, Transparency }
public enum AncLevel { Comfort, General, Ultra, Dynamic }
public enum EqPreset { OriginalSound, Serenade, PureBass, DeepBass }
public enum FindChannel { Left, Both, Right }

public sealed record CustomEqSpec(string[] BandLabels, int[] DefaultFreqs, int MinDb, int MaxDb);
public sealed record BatteryPart(int Level = -1, bool IsCharging = false);

public sealed class BudsModelInfo
{
    public string Id { get; init; } = "UNKNOWN";
    public string Brand { get; init; } = "";
    public string DisplayName { get; init; } = "Unknown";
    public ProtocolFamily Family { get; init; } = ProtocolFamily.None;
    public bool IsSingleBattery { get; init; }
    public bool SupportsAnc { get; init; } = true;
    public bool SupportsAdaptiveAnc { get; init; }
    public bool SupportsAncLevel { get; init; }
    public bool SupportsEq { get; init; } = true;
    public CustomEqSpec? CustomEq { get; init; }
    public bool SupportsGameMode { get; init; }
    public bool SupportsSpatialAudio { get; init; }
    public bool SupportsHighQualityAudio { get; init; }
    public bool SupportsDynamicAudio { get; init; }
    public bool SupportsDualConnection { get; init; }
    public bool SupportsAutoPlayPause { get; init; }
    public bool SupportsAutoAnswer { get; init; }
    public bool SupportsConversationDetection { get; init; }
    public bool SupportsTouchLock { get; init; }
    public bool SupportsAmbientVolume { get; init; }
    public int AmbientVolumeMax { get; init; } = 20;
    public bool SupportsFocusOnVoice { get; init; }
    public bool SupportsWindNoise { get; init; }
    public bool SupportsAudioBalance { get; init; }
    public bool SupportsHardwareMono { get; init; }
    public bool SupportsHeadTracking { get; init; }
    public bool SupportsBatteryProtection { get; init; }
    public bool SupportsAncOneBud { get; init; }
    public bool SupportsSidetone { get; init; }
    public bool SupportsAutoOff { get; init; }
    public bool SupportsHardwareFind { get; init; }
    public bool SupportsFirmwareRename { get; init; }
    public bool SupportsRgbLights { get; init; }
    public bool SupportsLogitechSidetone { get; init; }
    public bool NothingListeningModeEq { get; init; }
    public bool HuaweiPro3Eq { get; init; }
    public bool HuaweiPrivateUuid { get; init; }
    public bool IsOppoOrOnePlus { get; init; }
    public bool IsGalaxyLegacy { get; init; }
    public bool IsGalaxyPlus { get; init; }
    public bool IsGalaxyLive { get; init; }
    public bool IsEarFunQcc { get; init; }
    public bool IsBoseAnr { get; init; }
    public bool IsSoundcoreLiberty { get; init; }
    public bool IsJabraClassic { get; init; }

    public override string ToString() => $"{Brand} — {DisplayName}";
}

public sealed class BudsState
{
    public BatteryPart Left { get; set; } = new();
    public BatteryPart Right { get; set; } = new();
    public BatteryPart Case { get; set; } = new();
    public int? VoltageMv { get; set; }
    public float? HoursLeft { get; set; }
    public AncMode? AncMode { get; set; }
    public AncLevel? AncLevel { get; set; }
    public EqPreset? EqPreset { get; set; }
    public int[] CustomEqGains { get; set; } = Array.Empty<int>();
    public bool? GameMode { get; set; }
    public bool? SpatialAudio { get; set; }
    public bool? HighQualityAudio { get; set; }
    public bool? DynamicAudio { get; set; }
    public int BassLevel { get; set; } = 3;
    public bool? DualConnection { get; set; }
    public bool? AutoPlayPause { get; set; }
    public bool? AutoAnswer { get; set; }
    public bool? ConversationDetection { get; set; }
    public bool? TouchLocked { get; set; }
    public int? AmbientVolume { get; set; }
    public bool? FocusOnVoice { get; set; }
    public bool? WindNoiseReduction { get; set; }
    public int? AudioBalance { get; set; }
    public bool? HardwareMono { get; set; }
    public bool? HeadTracking { get; set; }
    public bool? BatteryProtection { get; set; }
    public bool? AncOneEarbud { get; set; }
    public bool? ProtocolSidetone { get; set; }
    public int? AutoOffMinutes { get; set; }
    public int? LogitechSidetone { get; set; }
    public bool? LogitechLights { get; set; }
    public bool HardwareFindActive { get; set; }
    public int? LeftUseTimeMinutes { get; set; }
    public int? RightUseTimeMinutes { get; set; }
}

public sealed record DiscoveredDevice(
    string Name,
    string Address,
    ulong RawAddress,
    bool IsConnected,
    bool IsUsbHid,
    BudsModelInfo AutoModel)
{
    public string DisplayLabel => IsUsbHid
        ? $"{Name} [USB]"
        : $"{Name} ({Address}){(IsConnected ? " ●" : "")}";
}

/// <summary>
/// Exact per-model capability matrix mirrored 1:1 from Android `BudsProtocol.kt`.
/// No model exposes features its hardware/firmware does not support.
/// </summary>
public static class ModelCatalog
{
    private static readonly CustomEqSpec Eq6 = new(["62", "250", "1k", "4k", "8k", "16k"], [62, 250, 1000, 4000, 8000, 16000], -6, 6);
    private static readonly CustomEqSpec Eq10Hw = new(["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000], -6, 6);
    private static readonly CustomEqSpec Eq10Mi = new(["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000], -10, 10);
    private static readonly CustomEqSpec Eq10Jl = new(["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000], -12, 12);
    private static readonly CustomEqSpec Eq10OneMore = new(["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000], -3, 3);
    private static readonly CustomEqSpec Eq3Nothing = new(["Bass", "Mid", "Treble"], [100, 1000, 6000], -6, 6);
    private static readonly CustomEqSpec Eq3Bose = new(["Bass", "Mid", "Treble"], [100, 1000, 8000], -10, 10);
    private static readonly CustomEqSpec Eq6Sony = new(["Bass", "400", "1k", "2.5k", "6.3k", "16k"], [60, 400, 1000, 2500, 6300, 16000], -10, 10);
    private static readonly CustomEqSpec Eq8Soundcore = new(["100", "200", "400", "800", "1.6k", "3.2k", "6.4k", "12.8k"], [100, 200, 400, 800, 1600, 3200, 6400, 12800], -6, 6);
    private static readonly CustomEqSpec Eq5Senn = new(["63", "250", "1k", "4k", "8k"], [63, 250, 1000, 4000, 8000], -6, 6);
    private static readonly CustomEqSpec Eq5Pixel = new(["Sub", "Bass", "Mid", "High", "Air"], [60, 200, 1000, 4000, 12000], -6, 6);
    private static readonly CustomEqSpec Eq5Jabra = new(["60", "250", "1k", "4k", "8k"], [60, 250, 1000, 4000, 8000], -6, 6);
    private static readonly CustomEqSpec Eq5ZoneVibe = new(["64", "250", "1k", "4k", "16k"], [64, 250, 1000, 4000, 16000], -6, 6);

    public static readonly BudsModelInfo Unknown = new()
    {
        Id = "UNKNOWN", Brand = "Bluetooth", DisplayName = "Generic Bluetooth", Family = ProtocolFamily.BtStandard,
        IsSingleBattery = true, SupportsAnc = false, SupportsEq = false
    };

    public static readonly IReadOnlyList<BudsModelInfo> All = new List<BudsModelInfo>
    {
        // realme / DIZO — exact per-model capabilities from BudsProtocol.kt
        new() { Id = "REALME_T300", Brand = "realme / DIZO", DisplayName = "realme Buds T300", Family = ProtocolFamily.RealmeTl, SupportsAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHardwareFind = true },
        new() { Id = "REALME_T310", Brand = "realme / DIZO", DisplayName = "realme Buds T310 / T200 / T500", Family = ProtocolFamily.RealmeTl, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDynamicAudio = true, SupportsDualConnection = true, SupportsHardwareFind = true },
        new() { Id = "REALME_T110", Brand = "realme / DIZO", DisplayName = "realme Buds T110 / T100 / Q2 / Clip", Family = ProtocolFamily.RealmeTl, SupportsAnc = false, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHardwareFind = true },
        new() { Id = "REALME_AIR_5_6", Brand = "realme / DIZO", DisplayName = "realme Buds Air 5 / 6 / Air 5–6 Pro", Family = ProtocolFamily.RealmeTl, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDynamicAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },
        new() { Id = "REALME_AIR_7_8_PRO", Brand = "realme / DIZO", DisplayName = "realme Buds Air 7 / 8 Pro", Family = ProtocolFamily.RealmeTl, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDynamicAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsAutoAnswer = true, SupportsHardwareFind = true },
        new() { Id = "REALME_AIR_3", Brand = "realme / DIZO", DisplayName = "realme Buds Air 3 / Air 2 / Wireless / DIZO", Family = ProtocolFamily.RealmeTl, SupportsAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHardwareFind = true },

        // OnePlus
        new() { Id = "ONEPLUS_NORD", Brand = "OnePlus", DisplayName = "OnePlus Nord Buds / 2 / 3 / Z2", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHardwareFind = true },
        new() { Id = "ONEPLUS_NORD_PRO", Brand = "OnePlus", DisplayName = "OnePlus Nord Buds 3 Pro / 4", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsHardwareFind = true },
        new() { Id = "ONEPLUS_BUDS_PRO", Brand = "OnePlus", DisplayName = "OnePlus Buds 3 / 4 / Pro 2 / Pro 3 / Pro 4", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },

        // OPPO
        new() { Id = "OPPO_ENCO_BUDS", Brand = "OPPO", DisplayName = "OPPO Enco Buds / 2 / Air / Air2", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = false, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHardwareFind = true },
        new() { Id = "OPPO_ENCO_AIR_PRO", Brand = "OPPO", DisplayName = "OPPO Enco Air3 / Air4 / Air5 Pro", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsHardwareFind = true },
        new() { Id = "OPPO_ENCO_X", Brand = "OPPO", DisplayName = "OPPO Enco X / X2 / X3 / X4", Family = ProtocolFamily.RealmeTl, IsOppoOrOnePlus = true, SupportsAnc = true, SupportsAncLevel = true, SupportsAdaptiveAnc = true, CustomEq = Eq6, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },

        // Google Pixel Buds
        new() { Id = "PIXEL_BUDS_PRO_2", Brand = "Google", DisplayName = "Pixel Buds Pro 2", Family = ProtocolFamily.PixelBudsSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsEq = false, CustomEq = Eq5Pixel, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsConversationDetection = true, SupportsDynamicAudio = true, SupportsTouchLock = true, SupportsAudioBalance = true, SupportsHardwareMono = true },
        new() { Id = "PIXEL_BUDS_PRO", Brand = "Google", DisplayName = "Pixel Buds Pro", Family = ProtocolFamily.PixelBudsSpp, SupportsAnc = true, SupportsEq = false, CustomEq = Eq5Pixel, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsConversationDetection = true, SupportsDynamicAudio = true, SupportsTouchLock = true, SupportsAudioBalance = true, SupportsHardwareMono = true },
        new() { Id = "PIXEL_BUDS_A", Brand = "Google", DisplayName = "Pixel Buds A-Series / 2a", Family = ProtocolFamily.PixelBudsSpp, SupportsAnc = false, SupportsEq = false, CustomEq = Eq5Pixel, SupportsAutoPlayPause = true, SupportsTouchLock = true },

        // HUAWEI & HONOR
        new() { Id = "HUAWEI_FREEBUDS_PRO", Brand = "HUAWEI", DisplayName = "FreeBuds Pro 2 / 3 / 4 / 5 / 6i", Family = ProtocolFamily.HuaweiSpp, HuaweiPro3Eq = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq10Hw, SupportsGameMode = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsFocusOnVoice = true },
        new() { Id = "HUAWEI_FREEBUDS_5I", Brand = "HUAWEI", DisplayName = "FreeBuds 5i", Family = ProtocolFamily.HuaweiSpp, HuaweiPrivateUuid = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq10Hw, SupportsGameMode = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsFocusOnVoice = true },
        new() { Id = "HUAWEI_FREEBUDS_4I", Brand = "HUAWEI", DisplayName = "FreeBuds 4i", Family = ProtocolFamily.HuaweiSpp, HuaweiPrivateUuid = true, SupportsAnc = true, SupportsEq = false, SupportsAutoPlayPause = true },
        new() { Id = "HUAWEI_FREEBUDS_SE", Brand = "HUAWEI", DisplayName = "FreeBuds SE / SE 2 / FreeClip", Family = ProtocolFamily.HuaweiSpp, HuaweiPrivateUuid = true, SupportsAnc = false, SupportsEq = true, SupportsGameMode = true },
        new() { Id = "HONOR_CHOICE", Brand = "HONOR", DisplayName = "HONOR CHOICE Earbuds (X8 / X5 / X3)", Family = ProtocolFamily.HonorChoiceSpp, SupportsAnc = true, SupportsEq = true },
        new() { Id = "HONOR_CHOICE_X2", Brand = "HONOR", DisplayName = "HONOR CHOICE Earbuds X2", Family = ProtocolFamily.HonorChoiceSpp, SupportsAnc = false, SupportsEq = true },

        // Nothing / CMF
        new() { Id = "NOTHING_EAR_1", Brand = "Nothing / CMF", DisplayName = "Nothing Ear (1)", Family = ProtocolFamily.NothingSpp, SupportsAnc = true, SupportsAncLevel = true, CustomEq = Eq3Nothing, SupportsGameMode = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },
        new() { Id = "NOTHING_EAR", Brand = "Nothing / CMF", DisplayName = "Nothing Ear / Ear (2) / (a) / (3)", Family = ProtocolFamily.NothingSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq3Nothing, SupportsGameMode = true, SupportsDynamicAudio = true, SupportsSpatialAudio = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },
        new() { Id = "NOTHING_OPEN", Brand = "Nothing / CMF", DisplayName = "Nothing Ear (stick) / Ear (open)", Family = ProtocolFamily.NothingSpp, SupportsAnc = false, CustomEq = Eq3Nothing, SupportsGameMode = true, SupportsHardwareFind = true },
        new() { Id = "CMF_BUDS", Brand = "Nothing / CMF", DisplayName = "CMF Buds / Buds 2 / Pro 2", Family = ProtocolFamily.NothingSpp, NothingListeningModeEq = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq3Nothing, SupportsGameMode = true, SupportsDynamicAudio = true, SupportsSpatialAudio = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },

        // Samsung Galaxy Buds
        new() { Id = "GALAXY_BUDS_3_PRO", Brand = "Samsung", DisplayName = "Galaxy Buds3 Pro / Buds4 Pro", Family = ProtocolFamily.GalaxyBudsSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsConversationDetection = true, SupportsTouchLock = true, SupportsAmbientVolume = true, AmbientVolumeMax = 3, SupportsAncOneBud = true, SupportsSidetone = true, SupportsHardwareFind = true },
        new() { Id = "GALAXY_BUDS_2_PRO", Brand = "Samsung", DisplayName = "Galaxy Buds Pro / Buds2 Pro", Family = ProtocolFamily.GalaxyBudsSpp, SupportsAnc = true, SupportsAncLevel = true, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsConversationDetection = true, SupportsTouchLock = true, SupportsAmbientVolume = true, AmbientVolumeMax = 3, SupportsAncOneBud = true, SupportsSidetone = true, SupportsHardwareFind = true },
        new() { Id = "GALAXY_BUDS_2_FE", Brand = "Samsung", DisplayName = "Galaxy Buds2 / Buds FE", Family = ProtocolFamily.GalaxyBudsSpp, SupportsAnc = true, SupportsGameMode = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsTouchLock = true, SupportsAmbientVolume = true, AmbientVolumeMax = 3, SupportsAncOneBud = true, SupportsSidetone = true, SupportsHardwareFind = true },
        new() { Id = "GALAXY_BUDS_PLUS", Brand = "Samsung", DisplayName = "Galaxy Buds+ / Live", Family = ProtocolFamily.GalaxyBudsSpp, IsGalaxyPlus = true, SupportsAnc = true, SupportsGameMode = true, SupportsTouchLock = true, SupportsAmbientVolume = true, AmbientVolumeMax = 3, SupportsHardwareFind = true },
        new() { Id = "GALAXY_BUDS_LEGACY", Brand = "Samsung", DisplayName = "Galaxy Buds (2019)", Family = ProtocolFamily.GalaxyBudsSpp, IsGalaxyLegacy = true, SupportsAnc = true, SupportsTouchLock = true, SupportsHardwareFind = true },

        // Sony
        new() { Id = "SONY_WH", Brand = "Sony", DisplayName = "WH-1000XM3 / XM4 / XM5 / ULT / CH720N", Family = ProtocolFamily.SonyMdrSpp, IsSingleBattery = true, SupportsAnc = true, CustomEq = Eq6Sony, SupportsHighQualityAudio = true, SupportsAmbientVolume = true, AmbientVolumeMax = 20, SupportsFocusOnVoice = true },
        new() { Id = "SONY_WF", Brand = "Sony", DisplayName = "WF-1000XM3 / XM4 / XM5 / LinkBuds", Family = ProtocolFamily.SonyMdrSpp, SupportsAnc = true, CustomEq = Eq6Sony, SupportsHighQualityAudio = true, SupportsAmbientVolume = true, AmbientVolumeMax = 20, SupportsFocusOnVoice = true },

        // Bose
        new() { Id = "BOSE_QC_ULTRA", Brand = "Bose", DisplayName = "QuietComfort Ultra / NC 700 / QC Earbuds", Family = ProtocolFamily.BoseBmapSpp, IsSingleBattery = true, SupportsAnc = true, SupportsAncLevel = true, SupportsEq = false, CustomEq = Eq3Bose, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsAutoAnswer = true, SupportsWindNoise = true, SupportsSidetone = true, SupportsAutoOff = true, SupportsFirmwareRename = true },
        new() { Id = "BOSE_QC_45_35", Brand = "Bose", DisplayName = "QuietComfort 45 / 35 / 35 II", Family = ProtocolFamily.BoseBmapSpp, IsSingleBattery = true, IsBoseAnr = true, SupportsAnc = true, SupportsEq = false, CustomEq = Eq3Bose, SupportsDualConnection = true, SupportsWindNoise = true, SupportsSidetone = true, SupportsAutoOff = true, SupportsFirmwareRename = true },

        // Anker Soundcore
        new() { Id = "SOUNDCORE_LIBERTY", Brand = "Anker Soundcore", DisplayName = "Liberty 4 NC / Space A40 / P30i", Family = ProtocolFamily.SoundcoreSpp, IsSoundcoreLiberty = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, SupportsEq = false, CustomEq = Eq8Soundcore, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsTouchLock = true },
        new() { Id = "SOUNDCORE_OVER_EAR", Brand = "Anker Soundcore", DisplayName = "Space Q45 / Space One / Life Q30 / Q35", Family = ProtocolFamily.SoundcoreSpp, IsSingleBattery = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, SupportsEq = false, CustomEq = Eq8Soundcore, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsTouchLock = true },

        // Xiaomi / Redmi
        new() { Id = "XIAOMI_REDMI_PRO", Brand = "Xiaomi / Redmi", DisplayName = "Redmi Buds 3 / 5 / 6 Pro / Xiaomi Buds", Family = ProtocolFamily.XiaomiSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq10Mi, SupportsGameMode = true, SupportsDynamicAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsAutoAnswer = true, SupportsFocusOnVoice = true },
        new() { Id = "XIAOMI_REDMI_ACTIVE", Brand = "Xiaomi / Redmi", DisplayName = "Redmi Buds 4 / 6 / 8 Active", Family = ProtocolFamily.XiaomiSpp, SupportsAnc = false, CustomEq = Eq10Mi, SupportsGameMode = true, SupportsDualConnection = true },

        // Sennheiser & Jabra
        new() { Id = "SENNHEISER_MOMENTUM", Brand = "Sennheiser", DisplayName = "MOMENTUM 4 / TW 3-4 / ACCENTUM", Family = ProtocolFamily.SennheiserGaiaSpp, IsSingleBattery = true, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, SupportsEq = false, CustomEq = Eq5Senn, SupportsSpatialAudio = true, SupportsHeadTracking = true, SupportsDynamicAudio = true, SupportsAutoPlayPause = true, SupportsAutoAnswer = true, SupportsTouchLock = true, SupportsWindNoise = true, SupportsBatteryProtection = true, SupportsAutoOff = true },
        new() { Id = "JABRA_ELITE", Brand = "Jabra", DisplayName = "Jabra Elite 7 / 8 / 10 / 85t / Evolve2", Family = ProtocolFamily.JabraSpp, SupportsAnc = true, CustomEq = Eq5Jabra, SupportsSidetone = true, SupportsAutoOff = true },
        new() { Id = "JABRA_CLASSIC", Brand = "Jabra", DisplayName = "Jabra Elite 4 / 5 / 65t / 75t", Family = ProtocolFamily.JabraSpp, IsJabraClassic = true, SupportsAnc = true, CustomEq = Eq5Jabra, SupportsSidetone = true, SupportsAutoOff = true },

        // Edifier, SoundPEATS, 1MORE, EarFun
        new() { Id = "EDIFIER", Brand = "Edifier", DisplayName = "Edifier NeoBuds / W820NB / TWS", Family = ProtocolFamily.EdifierSpp, SupportsAnc = true, SupportsGameMode = true },
        new() { Id = "SOUNDPEATS", Brand = "SoundPEATS", DisplayName = "SoundPEATS Air4 Pro / Capsule3 Pro", Family = ProtocolFamily.SoundPeatsSpp, SupportsAnc = true, SupportsEq = false, CustomEq = Eq10Jl, SupportsGameMode = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true },
        new() { Id = "ONEMORE", Brand = "1MORE", DisplayName = "1MORE EVO / Aero / SonoFlow / ComfoBuds", Family = ProtocolFamily.OneMoreSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsAncLevel = true, CustomEq = Eq10OneMore, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsHighQualityAudio = true, SupportsDualConnection = true, SupportsAutoPlayPause = true, SupportsHardwareFind = true },
        new() { Id = "EARFUN_QCC", Brand = "EarFun", DisplayName = "EarFun Air Pro 3 / 4 / Free Pro 3", Family = ProtocolFamily.EarFunSpp, IsEarFunQcc = true, SupportsAnc = true, SupportsEq = false, SupportsGameMode = true, SupportsDualConnection = true, SupportsHardwareFind = true },
        new() { Id = "EARFUN_EF", Brand = "EarFun", DisplayName = "EarFun Air 2 NC / Air Pro 4i / Wave Life", Family = ProtocolFamily.EarFunSpp, SupportsAnc = true, CustomEq = Eq10Hw, SupportsGameMode = true, SupportsSpatialAudio = true, SupportsDualConnection = true, SupportsHardwareFind = true },

        // AirPods Replicas
        new() { Id = "AIRPODS_AIROHA", Brand = "AirPods Replicas", DisplayName = "Replica (Airoha 1562 / FlyCC)", Family = ProtocolFamily.AirohaRace, SupportsAnc = true, SupportsEq = false, SupportsGameMode = true },
        new() { Id = "AIRPODS_HUILIAN", Brand = "AirPods Replicas", DisplayName = "Replica (Huilian StarFun)", Family = ProtocolFamily.HuilianSpp, SupportsAnc = true, SupportsAdaptiveAnc = true, SupportsGameMode = true, SupportsAutoPlayPause = true, SupportsFirmwareRename = true },
        new() { Id = "AIRPODS_JIELI", Brand = "AirPods Replicas", DisplayName = "Replica (JieLi RCSP)", Family = ProtocolFamily.JieliRcsp, SupportsAnc = true, CustomEq = Eq10Jl, SupportsGameMode = true, SupportsHardwareFind = true, SupportsFirmwareRename = true },

        // Logitech G & Zone Vibe (USB Dongle & Bluetooth Centurion)
        new() { Id = "LOGITECH_G733", Brand = "Logitech", DisplayName = "Logitech G733 LIGHTSPEED (USB)", Family = ProtocolFamily.LogitechHid, IsSingleBattery = true, SupportsAnc = false, SupportsEq = false, SupportsLogitechSidetone = true, SupportsRgbLights = true, SupportsAutoOff = true },
        new() { Id = "LOGITECH_G435", Brand = "Logitech", DisplayName = "Logitech G435 LIGHTSPEED / BT", Family = ProtocolFamily.LogitechHid, IsSingleBattery = true, SupportsAnc = false, SupportsEq = false },
        new() { Id = "LOGITECH_ZONE_VIBE_100", Brand = "Logitech", DisplayName = "Logitech Zone Vibe 100 (BT)", Family = ProtocolFamily.LogitechCenturion, IsSingleBattery = true, SupportsAnc = false, SupportsEq = true, CustomEq = Eq5ZoneVibe, SupportsSidetone = true, SupportsAutoOff = true, SupportsAutoAnswer = true, SupportsBatteryProtection = true, SupportsFirmwareRename = true },
        new() { Id = "LOGITECH_ZONE_VIBE_125", Brand = "Logitech", DisplayName = "Logitech Zone Vibe 125 (BT / USB)", Family = ProtocolFamily.LogitechCenturion, IsSingleBattery = true, SupportsAnc = false, SupportsEq = true, CustomEq = Eq5ZoneVibe, SupportsSidetone = true, SupportsAutoOff = true, SupportsAutoAnswer = true, SupportsBatteryProtection = true, SupportsFirmwareRename = true },
        new() { Id = "LOGITECH_ZONE_VIBE_130", Brand = "Logitech", DisplayName = "Logitech Zone Vibe 130 (BT / USB)", Family = ProtocolFamily.LogitechCenturion, IsSingleBattery = true, SupportsAnc = false, SupportsEq = true, CustomEq = Eq5ZoneVibe, SupportsSidetone = true, SupportsAutoOff = true, SupportsAutoAnswer = true, SupportsBatteryProtection = true, SupportsFirmwareRename = true },
        new() { Id = "LOGITECH_ZONE_VIBE_WIRELESS", Brand = "Logitech", DisplayName = "Logitech Zone Vibe Wireless (BT / USB)", Family = ProtocolFamily.LogitechCenturion, IsSingleBattery = true, SupportsAnc = false, SupportsEq = true, CustomEq = Eq5ZoneVibe, SupportsSidetone = true, SupportsAutoOff = true, SupportsAutoAnswer = true, SupportsBatteryProtection = true, SupportsFirmwareRename = true }
    };

    public static BudsModelInfo DetectByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Unknown;
        var n = name!.Trim().ToLowerInvariant();
        if (n.Contains("zone vibe"))
        {
            if (n.Contains("100")) return ById("LOGITECH_ZONE_VIBE_100");
            if (n.Contains("125")) return ById("LOGITECH_ZONE_VIBE_125");
            if (n.Contains("130")) return ById("LOGITECH_ZONE_VIBE_130");
            return ById("LOGITECH_ZONE_VIBE_WIRELESS");
        }
        if (n.Contains("g733")) return ById("LOGITECH_G733");
        if (n.Contains("g435")) return ById("LOGITECH_G435");
        if (n.Contains("pixel buds"))
        {
            if (n.Contains("pro 2") || n.Contains("pro2")) return ById("PIXEL_BUDS_PRO_2");
            if (n.Contains("pro")) return ById("PIXEL_BUDS_PRO");
            return ById("PIXEL_BUDS_A");
        }
        if (n.Contains("earfun")) return (n.Contains("2 nc") || n.Contains("4i") || n.Contains("wave life")) ? ById("EARFUN_EF") : ById("EARFUN_QCC");
        if (n.Contains("1more") || n.Contains("sonoflow") || n.Contains("comfobuds")) return ById("ONEMORE");
        if (n.Contains("edifier")) return ById("EDIFIER");
        if (n.Contains("soundpeats")) return ById("SOUNDPEATS");
        if (n.Contains("wh-1000") || n.Contains("ult wear") || n.Contains("wh-ch")) return ById("SONY_WH");
        if (n.Contains("wf-1000") || n.Contains("linkbuds") || n.Contains("wf-c") || n.StartsWith("sony ")) return ById("SONY_WF");
        if (n.Contains("bose") || n.Contains("quietcomfort") || n.Contains("qc35") || n.Contains("qc45") || n.Contains("nc 700"))
            return (n.Contains("35") || n.Contains("45")) ? ById("BOSE_QC_45_35") : ById("BOSE_QC_ULTRA");
        if (n.Contains("soundcore")) return (n.Contains("q30") || n.Contains("q35") || n.Contains("q45") || n.Contains("space one")) ? ById("SOUNDCORE_OVER_EAR") : ById("SOUNDCORE_LIBERTY");
        if (n.Contains("redmi buds") || n.Contains("xiaomi buds") || n.Contains("poco buds"))
            return (n.Contains("active") || n.Contains("lite")) ? ById("XIAOMI_REDMI_ACTIVE") : ById("XIAOMI_REDMI_PRO");
        if (n.Contains("sennheiser") || n.Contains("momentum") || n.Contains("accentum")) return ById("SENNHEISER_MOMENTUM");
        if (n.Contains("jabra")) return (n.Contains("65t") || n.Contains("75t") || n.Contains("elite 4") || n.Contains("elite 5")) ? ById("JABRA_CLASSIC") : ById("JABRA_ELITE");
        if (n.Contains("galaxy buds") || n.Contains("buds2") || n.Contains("buds3") || n.Contains("buds4") || n.Contains("buds fe") || n.Contains("buds live"))
        {
            if (n.Contains("buds3 pro") || n.Contains("buds 3 pro") || n.Contains("buds4")) return ById("GALAXY_BUDS_3_PRO");
            if (n.Contains("buds2 pro") || n.Contains("buds 2 pro") || n.Contains("buds pro")) return ById("GALAXY_BUDS_2_PRO");
            if (n.Contains("buds+") || n.Contains("buds plus") || n.Contains("live")) return ById("GALAXY_BUDS_PLUS");
            if (n == "galaxy buds") return ById("GALAXY_BUDS_LEGACY");
            return ById("GALAXY_BUDS_2_FE");
        }
        if (n.Contains("cmf")) return ById("CMF_BUDS");
        if (n.Contains("nothing") || n.StartsWith("ear (") || n == "ear")
        {
            if (n.Contains("stick") || n.Contains("open")) return ById("NOTHING_OPEN");
            if (n.Contains("(1)")) return ById("NOTHING_EAR_1");
            return ById("NOTHING_EAR");
        }
        if (n.Contains("huawei") || n.Contains("freebuds") || n.Contains("freeclip") || n.Contains("freelace"))
        {
            if (n.Contains("4i")) return ById("HUAWEI_FREEBUDS_4I");
            if (n.Contains("5i")) return ById("HUAWEI_FREEBUDS_5I");
            if (n.Contains("se") || n.Contains("freeclip")) return ById("HUAWEI_FREEBUDS_SE");
            return ById("HUAWEI_FREEBUDS_PRO");
        }
        if (n.Contains("honor") || n.Contains("moecen")) return n.Contains("x2") ? ById("HONOR_CHOICE_X2") : ById("HONOR_CHOICE");
        if (n.Contains("oneplus") || n.Contains("nord buds"))
        {
            if (n.Contains("nord")) return (n.Contains("3 pro") || n.Contains("4")) ? ById("ONEPLUS_NORD_PRO") : ById("ONEPLUS_NORD");
            return ById("ONEPLUS_BUDS_PRO");
        }
        if (n.Contains("oppo") || n.Contains("enco"))
        {
            if (n.Contains("enco x")) return ById("OPPO_ENCO_X");
            if (n.Contains("air3") || n.Contains("air 3") || n.Contains("air4") || n.Contains("air 4") || n.Contains("air5")) return ById("OPPO_ENCO_AIR_PRO");
            return ById("OPPO_ENCO_BUDS");
        }
        if (n.Contains("realme") || n.Contains("dizo"))
        {
            if (n.Contains("t300")) return ById("REALME_T300");
            if (n.Contains("t310") || n.Contains("t200") || n.Contains("t500")) return ById("REALME_T310");
            if (n.Contains("t110") || n.Contains("t100") || n.Contains("t01") || n.Contains("q2") || n.Contains("clip")) return ById("REALME_T110");
            if (n.Contains("air 7") || n.Contains("air7") || n.Contains("air 8") || n.Contains("air8")) return ById("REALME_AIR_7_8_PRO");
            if (n.Contains("air 5") || n.Contains("air5") || n.Contains("air 6") || n.Contains("air6")) return ById("REALME_AIR_5_6");
            return ById("REALME_AIR_3");
        }
        if (n.Contains("huilian") || n.Contains("starfun")) return ById("AIRPODS_HUILIAN");
        if (n.Contains("airoha") || n.Contains("a.pods") || n.Contains("air pro")) return ById("AIRPODS_AIROHA");
        return Unknown;
    }

    public static BudsModelInfo ById(string id) => All.FirstOrDefault(m => m.Id == id) ?? Unknown;
}
