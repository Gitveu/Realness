package uwu.realness.gitveu.protocol

import uwu.realness.gitveu.protocol.BudsProtocol.BatteryInfo
import uwu.realness.gitveu.protocol.BudsProtocol.ComponentRole

/**
 * Decoder for Google Fast Pair Service (GFPS) 0xFE2C BLE Service Data battery notifications.
 *
 * Non-discoverable Fast Pair Account Data format:
 *   Octet 0:       0bVVVVFFFF (Version=0, Flags)
 *   Octet 1..:     LTV fields with header byte 0bLLLLTTTT:
 *                    T = 0x0 / 0x2: Account Key Filter (L bytes)
 *                    T = 0x1:       Salt (L bytes)
 *                    T = 0x3 / 0x4: Battery notification (0b0011 = show UI, 0b0100 = hide UI), L = 1..3 values
 *                      Each value byte = 0bSVVVVVVV:
 *                        bit 7 = charging flag
 *                        bits 6..0 = 0..100 (or 0x7F = unknown)
 */
object FastPairProtocol {

    const val TYPE_ACCOUNT_FILTER_SHOW: Int = 0x0
    const val TYPE_SALT: Int = 0x1
    const val TYPE_ACCOUNT_FILTER_HIDE: Int = 0x2
    const val TYPE_BATTERY_SHOW_UI: Int = 0x3
    const val TYPE_BATTERY_HIDE_UI: Int = 0x4

    data class Telemetry(
        val leftLevel: Int,
        val leftCharging: Boolean,
        val rightLevel: Int,
        val rightCharging: Boolean,
        val caseLevel: Int,
        val caseCharging: Boolean,
        val showUi: Boolean,
        val componentCount: Int
    ) {
        fun toBatteries(): List<BatteryInfo> = buildList {
            if (leftLevel in 0..100) add(BatteryInfo(ComponentRole.LEFT_EAR, leftLevel, leftCharging))
            if (rightLevel in 0..100) add(BatteryInfo(ComponentRole.RIGHT_EAR, rightLevel, rightCharging))
            if (caseLevel in 0..100) add(BatteryInfo(ComponentRole.CASE, caseLevel, caseCharging))
        }
    }

    fun parseServiceData(data: ByteArray?): Telemetry? {
        // Discoverable advertisements are strictly 3 bytes (24-bit Model ID) and contain no battery LTV.
        if (data == null || data.size < 5) return null
        val version = (data[0].toInt() ushr 4) and 0x0F
        if (version != 0) return null

        var idx = 1
        while (idx < data.size) {
            val hdr = data[idx].toInt() and 0xFF
            val len = (hdr ushr 4) and 0x0F
            val type = hdr and 0x0F
            val valStart = idx + 1
            if (len == 0 || valStart + len > data.size) break

            if ((type == TYPE_BATTERY_SHOW_UI || type == TYPE_BATTERY_HIDE_UI) && len in 1..3) {
                fun decodeAt(offset: Int): Pair<Int, Boolean> {
                    if (offset >= len) return -1 to false
                    val b = data[valStart + offset].toInt() and 0xFF
                    val raw = b and 0x7F
                    if (raw == 0x7F || raw > 100) return -1 to false
                    return raw to ((b and 0x80) != 0)
                }

                val (lLvl, lChg) = decodeAt(0)
                val (rLvl, rChg) = decodeAt(1)
                val (cLvl, cChg) = decodeAt(2)
                if (lLvl in 0..100 || rLvl in 0..100 || cLvl in 0..100) {
                    return Telemetry(
                        leftLevel = lLvl,
                        leftCharging = lChg,
                        rightLevel = rLvl,
                        rightCharging = rChg,
                        caseLevel = cLvl,
                        caseCharging = cChg,
                        showUi = (type == TYPE_BATTERY_SHOW_UI),
                        componentCount = len
                    )
                }
            }
            idx = valStart + len
        }
        return null
    }
}
