package uwu.realness.gitveu.ble

import java.util.UUID

/**
 * Конфигурация Bluetooth UUID (SPP RFCOMM и BLE GATT) для Realme Buds T300.
 *
 * Наушники сопрягаются по Bluetooth Classic (A2DP/HFP), и realme Link общается с ними
 * преимущественно через RFCOMM SPP сокет. В случае необходимости поддерживается fallback на GATT.
 */
object BluetoothConfig {

    /**
     * RFCOMM SPP UUIDs (Bluetooth Classic)
     */
    // Основной вендорный UUID realme (из класса BaseBRDevice.L)
    val REALME_VENDOR_SPP_UUID: UUID = UUID.fromString("0000079A-D102-11E1-9B23-00025B00A5A5")

    // Вендорный UUID OnePlus Buds / OPPO Enco (из QuickBuds)
    val OPPO_ONEPLUS_SPP_UUID: UUID = UUID.fromString("00001107-D102-11E1-9B23-00025B00A5A5")

    // Стандартный SPP UUID (Serial Port Profile, BaseBRDevice.K)
    val STANDARD_SPP_UUID: UUID = UUID.fromString("00001101-0000-1000-8000-00805F9B34FB")

    // Airoha RACE RFCOMM SPP UUID (TigerBuilder / HR / FlyCC AirPods replicas)
    val AIROHA_RACE_SPP_UUID: UUID = UUID.fromString("00000000-0000-0000-0099-AABBCCDDEEFF")

    // Zhuhai JieLi (JL_SPP) Vendor RFCOMM SPP UUID (AC697x / AC700x AirPods replicas & TWS)
    val JIELI_VENDOR_SPP_UUID: UUID = UUID.fromString("FE010000-1234-5678-ABCD-00805F9B34FB")

    // JieLi RCSP BLE GATT Service & Characteristics (0xAE00 / 0xAE01 / 0xAE02)
    val JIELI_GATT_SERVICE: UUID = UUID.fromString("0000ae00-0000-1000-8000-00805f9b34fb")
    val JIELI_GATT_WRITE: UUID = UUID.fromString("0000ae01-0000-1000-8000-00805f9b34fb")
    val JIELI_GATT_NOTIFY: UUID = UUID.fromString("0000ae02-0000-1000-8000-00805f9b34fb")

    // Apple Accessory Protocol (AAP Server, BR/EDR L2CAP PSM 0x1001)
    val APPLE_AAP_UUID: UUID = UUID.fromString("74EC2172-0BAD-4D01-8F77-997B2BE0722A")

    // Дополнительные вендорные UUID (BaseBRDevice.I / J)
    val ALT_VENDOR_SPP_UUID_1: UUID = UUID.fromString("db764ac8-4b08-7f25-aafe-59d03c27bae4")
    val ALT_VENDOR_SPP_UUID_2: UUID = UUID.fromString("db764ac8-4b08-7f25-aafe-59d03c27bae3")

    // Huawei / Honor приватный SPP UUID (RFCOMM channel 16 на FreeBuds 4i / 5i / SE / FreeLace Pro)
    val HUAWEI_VENDOR_SPP_UUID: UUID = UUID.fromString("96cc203e-5068-46ad-b32d-e316f5e069ba")

    // Nothing / CMF RFCOMM SPP UUID (swift-nothing-ear / kde-headphones)
    val NOTHING_SPP_UUID: UUID = UUID.fromString("AEAC4A03-DFF5-498F-843A-34487CF133EB")

    // Samsung Galaxy Buds RFCOMM SPP UUIDs (kde-headphones / GalaxyBudsClient)
    val GALAXY_SPP_UUID: UUID = UUID.fromString("2E73A4AD-332D-41FC-90E2-16BEF06523F2")
    val GALAXY_LEGACY_SPP_UUID: UUID = UUID.fromString("00001102-0000-1000-8000-00805F9B34FD")

    // Sony MDR RFCOMM SPP UUIDs (V2 / V1 — SonyHeadphonesClient / kde-headphones)
    val SONY_V2_SPP_UUID: UUID = UUID.fromString("956C7B26-D49A-4BA8-B03F-B17D393CB6E2")
    val SONY_V1_SPP_UUID: UUID = UUID.fromString("96CC203E-5068-46AD-B32D-E316F5E069BA")

    // Xiaomi / Redmi Buds RFCOMM SPP UUID (kde-headphones)
    val XIAOMI_SPP_UUID: UUID = UUID.fromString("0000FD2D-0000-1000-8000-00805F9B34FB")

    // Sennheiser GAIA RFCOMM SPP UUID (kde-headphones)
    val SENNHEISER_SPP_UUID: UUID = UUID.fromString("A2129FF3-081B-4C45-8AFE-469D9C4842EC")

    // Google Pixel Buds Maestro RFCOMM SPP UUID (kde-headphones)
    val PIXEL_BUDS_SPP_UUID: UUID = UUID.fromString("25E97FF7-24CE-4C4C-8951-F764A708F7B5")

    // JBL BLE GATT Service UUID (kde-headphones)
    val JBL_GATT_SERVICE: UUID = UUID.fromString("65786365-6c70-6f69-6e74-2e636f6d0000")

    // QCY BLE GATT Service & Characteristics (hui1601/Quicky)
    val QCY_GATT_SERVICE: UUID = UUID.fromString("0000a001-0000-1000-8000-00805f9b34fb")
    val QCY_GATT_WRITE: UUID = UUID.fromString("00001001-0000-1000-8000-00805f9b34fb")
    val QCY_GATT_NOTIFY: UUID = UUID.fromString("00001002-0000-1000-8000-00805f9b34fb")
    val QCY_GATT_BATTERY: UUID = UUID.fromString("00000008-0000-1000-8000-00805f9b34fb")

    // Qualcomm GAIA BLE GATT Service (SoundPEATS / Moondrop Space Travel)
    val GAIA_BLE_SERVICE: UUID = UUID.fromString("00001100-d102-11e1-9b23-00025b00a5a5")
    val GAIA_BLE_WRITE: UUID = UUID.fromString("00001101-d102-11e1-9b23-00025b00a5a5")
    val GAIA_BLE_NOTIFY: UUID = UUID.fromString("00001102-d102-11e1-9b23-00025b00a5a5")

    // Google Fast Pair Service UUID (0xFE2C)
    val FAST_PAIR_SERVICE_UUID: UUID = UUID.fromString("0000fe2c-0000-1000-8000-00805f9b34fb")

    // Marshall / Zound Industries BLE GATT (c0ffee-audio/marshall-protocol)
    val MARSHALL_PRIMARY_SERVICE: UUID = UUID.fromString("fa302d24-d775-4343-b9ed-8cc68ace3284")
    val MARSHALL_RENAME_CHAR: UUID = UUID.fromString("00000003-1337-1dea-feed-c0ffee70c0de")
    val MARSHALL_ANC_CHAR: UUID = UUID.fromString("00000013-1337-1dea-feed-c0ffee70c0de")
    val MARSHALL_EQ_CHAR: UUID = UUID.fromString("00000017-1337-1dea-feed-c0ffee70c0de")
    val MARSHALL_WEAR_ACTION_CHAR: UUID = UUID.fromString("00000028-1337-1dea-feed-c0ffee70c0de")
    val MARSHALL_SOUNDSTAGE_CHAR: UUID = UUID.fromString("00000033-1337-1dea-feed-c0ffee70c0de")
    // Legacy Zound UUID fallback
    val MARSHALL_RENAME_LEGACY_CHAR: UUID = UUID.fromString("0000aa04-0000-1000-8000-00805f9b34fb")
    val MARSHALL_ANC_LEGACY_CHAR: UUID = UUID.fromString("0000aa20-0000-1000-8000-00805f9b34fb")
    val MARSHALL_EQ_LEGACY_CHAR: UUID = UUID.fromString("0000aa25-0000-1000-8000-00805f9b34fb")
    // Marshall Earbuds (Tymphany SDK) per-component battery characteristics
    val MARSHALL_BAT_RIGHT_CHAR: UUID = UUID.fromString("7a573e5d-9330-4d9b-8660-63c33fc50001")
    val MARSHALL_BAT_LEFT_CHAR: UUID = UUID.fromString("7a573e5d-9330-4d9b-8660-63c33fc50002")
    val MARSHALL_BAT_CASE_CHAR: UUID = UUID.fromString("7a573e5d-9330-4d9b-8660-63c33fc50003")

    // TOZO BLE GATT Service & Characteristics (GabriWar/tozo-control)
    val TOZO_GATT_SERVICE: UUID = UUID.fromString("0000b610-0000-1000-8000-00805f9b34fb")
    val TOZO_GATT_WRITE: UUID = UUID.fromString("0000b611-0000-1000-8000-00805f9b34fb")
    val TOZO_GATT_NOTIFY: UUID = UUID.fromString("0000b612-0000-1000-8000-00805f9b34fb")
    val TOZO_LEGACY_SERVICE: UUID = UUID.fromString("0000faa0-0000-1000-8000-00805f9b34fb")
    val TOZO_LEGACY_WRITE: UUID = UUID.fromString("0000faa1-0000-1000-8000-00805f9b34fb")
    val TOZO_LEGACY_NOTIFY: UUID = UUID.fromString("0000faa2-0000-1000-8000-00805f9b34fb")

    // Standard BLE Battery Service (used by Logitech G435 in Bluetooth mode)
    val BATTERY_SERVICE: UUID = UUID.fromString("0000180F-0000-1000-8000-00805F9B34FB")
    val BATTERY_LEVEL_CHAR: UUID = UUID.fromString("00002A19-0000-1000-8000-00805F9B34FB")

    val KNOWN_SPP_UUIDS = listOf(
        REALME_VENDOR_SPP_UUID,
        OPPO_ONEPLUS_SPP_UUID,
        STANDARD_SPP_UUID,
        ALT_VENDOR_SPP_UUID_1,
        ALT_VENDOR_SPP_UUID_2
    )

    val OPPO_ONEPLUS_SPP_UUIDS = listOf(
        OPPO_ONEPLUS_SPP_UUID,
        REALME_VENDOR_SPP_UUID,
        STANDARD_SPP_UUID,
        ALT_VENDOR_SPP_UUID_1,
        ALT_VENDOR_SPP_UUID_2
    )

    val HUAWEI_SPP_UUIDS_PORT1_FIRST = listOf(
        STANDARD_SPP_UUID,
        HUAWEI_VENDOR_SPP_UUID
    )

    val HUAWEI_SPP_UUIDS_PORT16_FIRST = listOf(
        HUAWEI_VENDOR_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val NOTHING_SPP_UUIDS = listOf(
        NOTHING_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val GALAXY_MODERN_SPP_UUIDS = listOf(
        GALAXY_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val GALAXY_LEGACY_SPP_UUIDS = listOf(
        GALAXY_LEGACY_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val GALAXY_PLUS_SPP_UUIDS = listOf(
        STANDARD_SPP_UUID,
        GALAXY_SPP_UUID
    )

    val SONY_SPP_UUIDS = listOf(
        SONY_V2_SPP_UUID,
        SONY_V1_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val XIAOMI_SPP_UUIDS = listOf(
        XIAOMI_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val SENNHEISER_SPP_UUIDS = listOf(
        SENNHEISER_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val PIXEL_BUDS_SPP_UUIDS = listOf(
        PIXEL_BUDS_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val STANDARD_SPP_ONLY_UUIDS = listOf(
        STANDARD_SPP_UUID
    )

    val AIROHA_RACE_SPP_UUIDS = listOf(
        AIROHA_RACE_SPP_UUID,
        STANDARD_SPP_UUID
    )

    val JIELI_SPP_UUIDS = listOf(
        JIELI_VENDOR_SPP_UUID,
        STANDARD_SPP_UUID
    )

    /**
     * BLE GATT UUIDs
     */
    val CCCD_UUID: UUID = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb")
    val NORDIC_UART_SERVICE: UUID = UUID.fromString("6e400001-b5a3-f393-e0a9-e50424dcca9e")
    val NORDIC_UART_RX_WRITE: UUID = UUID.fromString("6e400002-b5a3-f393-e0a9-e50424dcca9e")
    val NORDIC_UART_TX_NOTIFY: UUID = UUID.fromString("6e400003-b5a3-f393-e0a9-e50424dcca9e")

    val AIROHA_SERVICE: UUID = UUID.fromString("5052494D-2DAB-0341-6972-6F6861424C45")
    val AIROHA_WRITE: UUID = UUID.fromString("43484152-2DAB-3241-6972-6F6861424C45")
    val AIROHA_NOTIFY: UUID = UUID.fromString("43484152-2DAB-3141-6972-6F6861424C45")

    val KNOWN_CANDIDATE_SERVICES = listOf(
        NORDIC_UART_SERVICE,
        AIROHA_SERVICE
    )

    const val AUTO_DETECT_FALLBACK = true
}
