package uwu.realness.gitveu.protocol

import java.io.ByteArrayOutputStream

/**
 * Logitech Centurion protocol for Zone Vibe 100 / 125 / 130 / Wireless (and Zone 950 / 300).
 * Verified from `com.logitech.logue` v3.30.0 (`com.logitech.ue.centurion.*`).
 *
 * Bluetooth Classic SPP (`00001101-0000-1000-8000-00805F9B34FB`):
 *   [0x13] [0xA0 | ((len >> 8) & 0x0F)] [len & 0xFF] [CPL Payload (len B)] [CRC_LO] [CRC_HI]
 *   CPL single chunk: [0x00] [featureIndex] [(functionId << 4) | (swId & 0x0F)] [payload...]
 *   CRC: CRC-16/MCRF4XX (init 0xFFFF, reflected poly 0x8408, LE) over [0 .. 3 + len).
 *
 * USB Dongle HID (`046D:0A90 / 0AF0 / 0AEA..0AEF / 0328`, Usage Page 0xFFA0, Report ID 0x51, 64B):
 *   Direct:     [0x51, cplLen, 0x00, featIdx, (fn<<4)|swId, payload...]
 *   CentBridge: [0x51, 5 + subLen, 0x00, bridgeIdx, (0x1<<4)|swId, 0x00, subLen, 0x00, subFeatIdx, (subFn<<4)|swId, subPayload...]
 */
object LogitechCenturionProtocol {

    const val FEAT_ROOT = 0x0000
    const val FEAT_FEATURE_SET = 0x0001
    const val FEAT_CENT_BRIDGE = 0x0003
    const val FEAT_DEVICE_INFO = 0x0100
    const val FEAT_DEVICE_NAME = 0x0101
    const val FEAT_BATTERY_SOC = 0x0104
    const val FEAT_AUTO_SLEEP = 0x0108
    const val FEAT_EQ_SET = 0x0201
    const val FEAT_HEADSET_AUDIO = 0x0500
    const val FEAT_HEADSET_MISC = 0x0502
    const val FEAT_AI_NOISE_REDUCTION = 0x060E
    const val FEAT_AUTO_CALL_ANSWER = 0x060F
    const val FEAT_BATTERY_SAVER = 0x0618

    const val USB_REPORT_ID: Byte = 0x51
    const val USB_REPORT_LEN = 64

    val DISCOVERY_FEATURES = intArrayOf(
        FEAT_DEVICE_NAME,
        FEAT_BATTERY_SOC,
        FEAT_AUTO_SLEEP,
        FEAT_EQ_SET,
        FEAT_HEADSET_AUDIO,
        FEAT_HEADSET_MISC,
        FEAT_AI_NOISE_REDUCTION,
        FEAT_AUTO_CALL_ANSWER,
        FEAT_BATTERY_SAVER
    )

    data class Message(
        val featureIndex: Int,
        val functionId: Int,
        val swId: Int,
        val payload: ByteArray
    )

    /**
     * Standard reflected CRC-16/MCRF4XX (init 0xFFFF, poly 0x8408, xorOut 0x0000).
     */
    fun crc16Mcrf4xx(data: ByteArray, start: Int = 0, endExclusive: Int = data.size): Int {
        var crc = 0xFFFF
        for (i in start until endExclusive) {
            crc = crc xor (data[i].toInt() and 0xFF)
            for (bit in 0 until 8) {
                crc = if ((crc and 1) != 0) (crc ushr 1) xor 0x8408 else (crc ushr 1)
            }
        }
        return crc and 0xFFFF
    }

    fun buildCenturionMessage(featureIndex: Int, functionId: Int, swId: Int, payload: ByteArray = ByteArray(0)): ByteArray {
        val out = ByteArray(2 + payload.size)
        out[0] = (featureIndex and 0xFF).toByte()
        out[1] = (((functionId and 0x0F) shl 4) or (swId and 0x0F)).toByte()
        if (payload.isNotEmpty()) System.arraycopy(payload, 0, out, 2, payload.size)
        return out
    }

    fun wrapSppFrame(centurionMsg: ByteArray): ByteArray {
        val cplLen = 1 + centurionMsg.size
        val out = ByteArray(3 + cplLen + 2)
        out[0] = 0x13
        out[1] = (0xA0 or ((cplLen ushr 8) and 0x0F)).toByte()
        out[2] = (cplLen and 0xFF).toByte()
        out[3] = 0x00 // CPL single-fragment header
        System.arraycopy(centurionMsg, 0, out, 4, centurionMsg.size)
        val crc = crc16Mcrf4xx(out, 0, 3 + cplLen)
        out[3 + cplLen] = (crc and 0xFF).toByte()
        out[4 + cplLen] = ((crc ushr 8) and 0xFF).toByte()
        return out
    }

    fun buildSppCommand(featureIndex: Int, functionId: Int, swId: Int, payload: ByteArray = ByteArray(0)): ByteArray =
        wrapSppFrame(buildCenturionMessage(featureIndex, functionId, swId, payload))

    fun buildRootGetFeatureSpp(featureId: Int, swId: Int): ByteArray =
        buildSppCommand(
            featureIndex = 0x00,
            functionId = 0x0,
            swId = swId,
            payload = byteArrayOf(((featureId ushr 8) and 0xFF).toByte(), (featureId and 0xFF).toByte())
        )

    fun buildUsbDirectReport(featureIndex: Int, functionId: Int, swId: Int, payload: ByteArray = ByteArray(0)): ByteArray {
        val msg = buildCenturionMessage(featureIndex, functionId, swId, payload)
        val cplLen = 1 + msg.size
        val out = ByteArray(USB_REPORT_LEN)
        out[0] = USB_REPORT_ID
        out[1] = (cplLen and 0xFF).toByte()
        out[2] = 0x00 // CPL header
        System.arraycopy(msg, 0, out, 3, minOf(msg.size, USB_REPORT_LEN - 3))
        return out
    }

    fun buildUsbBridgedReport(bridgeIndex: Int, subFeatureIndex: Int, subFunctionId: Int, swId: Int, subPayload: ByteArray = ByteArray(0)): ByteArray {
        val subMsg = buildCenturionMessage(subFeatureIndex, subFunctionId, swId, subPayload)
        val subCplLen = 1 + subMsg.size
        val bridgePayload = ByteArray(2 + subCplLen)
        bridgePayload[0] = 0x00
        bridgePayload[1] = (subCplLen and 0xFF).toByte()
        bridgePayload[2] = 0x00
        System.arraycopy(subMsg, 0, bridgePayload, 3, subMsg.size)
        return buildUsbDirectReport(bridgeIndex, 0x1, swId, bridgePayload)
    }

    fun parseUsbReport(report: ByteArray, bridgeIndex: Int? = null): Message? {
        if (report.size < 5) return null
        val start = if (report[0] == USB_REPORT_ID) 1 else 0
        if (start + 4 > report.size) return null
        val cplLen = report[start].toInt() and 0xFF
        if (cplLen < 3 || start + 1 + cplLen > report.size) return null
        val featIdx = report[start + 2].toInt() and 0xFF
        val fnSw = report[start + 3].toInt() and 0xFF
        val fn = (fnSw ushr 4) and 0x0F
        val sw = fnSw and 0x0F
        val pLen = cplLen - 3
        val payload = if (pLen > 0) report.copyOfRange(start + 4, start + 4 + pLen) else ByteArray(0)

        // Unwrap CentBridge SEND_FRAGMENT response or MESSAGE event
        if (bridgeIndex != null && featIdx == bridgeIndex && payload.size >= 5) {
            val subLen = payload[1].toInt() and 0xFF
            if (subLen >= 3 && 2 + subLen <= payload.size) {
                val subFeat = payload[3].toInt() and 0xFF
                val subFnSw = payload[4].toInt() and 0xFF
                val subPayload = if (subLen > 3) payload.copyOfRange(5, 2 + subLen) else ByteArray(0)
                return Message(subFeat, (subFnSw ushr 4) and 0x0F, subFnSw and 0x0F, subPayload)
            }
        }
        return Message(featIdx, fn, sw, payload)
    }

    fun parsePacketsFromStreamBuffer(buf: ByteArray): Pair<List<Message>, ByteArray> {
        val out = mutableListOf<Message>()
        var off = 0
        val total = buf.size
        while (off + 5 <= total) {
            if ((buf[off].toInt() and 0xFF) != 0x13 || (buf[off + 1].toInt() and 0xF0) != 0xA0) {
                off++
                continue
            }
            val cplLen = ((buf[off + 1].toInt() and 0x0F) shl 8) or (buf[off + 2].toInt() and 0xFF)
            if (cplLen < 3 || cplLen > 512) {
                off++
                continue
            }
            val fullLen = 3 + cplLen + 2
            if (off + fullLen > total) break
            val expectedCrc = crc16Mcrf4xx(buf, off, off + 3 + cplLen)
            val actualCrc = (buf[off + 3 + cplLen].toInt() and 0xFF) or
                ((buf[off + 4 + cplLen].toInt() and 0xFF) shl 8)
            if (actualCrc != expectedCrc) {
                off++
                continue
            }
            // Byte at off+3 is CPL header (0x00 for single fragment)
            val featIdx = buf[off + 4].toInt() and 0xFF
            val fnSw = buf[off + 5].toInt() and 0xFF
            val payloadLen = cplLen - 3
            val payload = if (payloadLen > 0) buf.copyOfRange(off + 6, off + 6 + payloadLen) else ByteArray(0)
            out.add(Message(featIdx, (fnSw ushr 4) and 0x0F, fnSw and 0x0F, payload))
            off += fullLen
        }
        return out to (if (off < total) buf.copyOfRange(off, total) else ByteArray(0))
    }

    const val SIDETONE_LEVEL_MAX = 10
    const val SIDETONE_OFF_VALUE: Byte = 0xFF.toByte() // -1

    const val ANC_OFF: Byte = 0x00
    const val ANC_ON: Byte = 0x01
    const val ANC_TRANSPARENCY: Byte = 0x02
    const val ANC_LOW: Byte = 0x03
    const val ANC_ADAPTIVE: Byte = 0x04

    fun buildAncModePayload(mode: BudsProtocol.AncMode): ByteArray {
        val code: Byte = when (mode) {
            BudsProtocol.AncMode.OFF -> ANC_OFF
            BudsProtocol.AncMode.NOISE_REDUCTION -> ANC_ON
            BudsProtocol.AncMode.TRANSPARENCY -> ANC_TRANSPARENCY
            BudsProtocol.AncMode.ADAPTIVE -> ANC_ADAPTIVE
        }
        return byteArrayOf(code)
    }

    fun parseAncMode(payload: ByteArray): BudsProtocol.AncMode? {
        if (payload.isEmpty()) return null
        return when (payload[0].toInt() and 0xFF) {
            0 -> BudsProtocol.AncMode.OFF
            1, 3 -> BudsProtocol.AncMode.NOISE_REDUCTION
            2 -> BudsProtocol.AncMode.TRANSPARENCY
            4 -> BudsProtocol.AncMode.ADAPTIVE
            else -> null
        }
    }

    fun buildSidetonePayload(enabled: Boolean, level1to10: Int = 5): ByteArray =
        byteArrayOf(if (enabled) level1to10.coerceIn(1, SIDETONE_LEVEL_MAX).toByte() else SIDETONE_OFF_VALUE)

    fun parseSidetoneEnabled(payload: ByteArray): Boolean? {
        if (payload.isEmpty()) return null
        val signed = payload[0].toInt() // signed int8 (-1 = OFF, 0 = 0%, 1..10 = ON)
        return signed in 1..SIDETONE_LEVEL_MAX
    }

    /**
     * Exact EQSet (0x0201) preset payloads from decompiled `hf3.b()` (signed int8 -128..127 scale):
     * - DEFAULT (0):      [0, 0, 0, 0, 0]
     * - VOLUME_BOOST (1): [127, 127, 127, 127, 127]
     * - PODCAST (2):      [0, 25, 102, 127, 76]
     * - BASS_BOOST (3):   [127, 76, 25, 25, 25]
     */
    fun buildEqPresetPayload(preset: BudsProtocol.EqPreset): ByteArray = when (preset) {
        BudsProtocol.EqPreset.ORIGINAL_SOUND -> byteArrayOf(0x00, 0, 0, 0, 0, 0)
        BudsProtocol.EqPreset.PURE_BASS -> byteArrayOf(0x01, 127, 127, 127, 127, 127)
        BudsProtocol.EqPreset.SERENADE -> byteArrayOf(0x02, 0, 25, 102, 127, 76)
        BudsProtocol.EqPreset.DEEP_BASS -> byteArrayOf(0x03, 127, 76, 25, 25, 25)
    }

    /**
     * Maps UI -6..+6 dB bands to Centurion signed int8 (-128..127) scale.
     */
    fun buildCustomEqPayload(gainsDb: List<Int>): ByteArray {
        val out = ByteArray(6)
        out[0] = 0x04 // CUSTOM
        for (i in 0 until 5) {
            val db = gainsDb.getOrElse(i) { 0 }.coerceIn(-6, 6)
            val scaled = kotlin.math.round(db * 127.0 / 6.0).toInt().coerceIn(-128, 127)
            out[1 + i] = scaled.toByte()
        }
        return out
    }

    fun parseBatteryStatus(payload: ByteArray): Triple<Int, Boolean, Int?>? {
        // [realSOC, userSOC, chargingState]
        // chargingState: 0=NOT_CHARGING, 1=SLOW_CHARGE, 2=FAST_CHARGE, 3=FULL_CHARGE, 4=CHARGE_ERROR, 0xFF=UNKNOWN
        if (payload.size < 2) return null
        val realSoc = payload[0].toInt() and 0xFF
        val userSoc = payload[1].toInt() and 0xFF
        val pct = if (userSoc in 0..100) userSoc else if (realSoc in 0..100) realSoc else return null
        val chgState = if (payload.size >= 3) (payload[2].toInt() and 0xFF) else 0
        val chg = chgState == 1 || chgState == 2
        return Triple(pct, chg, null)
    }

    fun parseEqPreset(payload: ByteArray): Pair<BudsProtocol.EqPreset?, List<Int>?> {
        if (payload.isEmpty()) return null to null
        val preset = when (payload[0].toInt() and 0xFF) {
            0 -> BudsProtocol.EqPreset.ORIGINAL_SOUND
            1 -> BudsProtocol.EqPreset.PURE_BASS
            2 -> BudsProtocol.EqPreset.SERENADE
            3 -> BudsProtocol.EqPreset.DEEP_BASS
            else -> null
        }
        val bands = if (payload.size >= 6) {
            (0 until 5).map { idx ->
                val raw = payload[1 + idx].toInt() // signed int8 (-128..127)
                kotlin.math.round(raw * 6.0 / 127.0).toInt().coerceIn(-6, 6)
            }
        } else null
        return preset to bands
    }

    fun buildNamePayload(name: String): ByteArray {
        val bytes = name.trim().toByteArray(Charsets.UTF_8).let { if (it.size > 31) it.copyOf(31) else it }
        val out = ByteArray(1 + bytes.size)
        out[0] = bytes.size.toByte()
        System.arraycopy(bytes, 0, out, 1, bytes.size)
        return out
    }
}
