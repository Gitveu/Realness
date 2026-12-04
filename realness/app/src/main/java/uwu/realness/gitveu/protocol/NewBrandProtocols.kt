package uwu.realness.gitveu.protocol

import uwu.realness.gitveu.protocol.BudsProtocol.AncMode
import uwu.realness.gitveu.protocol.BudsProtocol.BatteryInfo
import uwu.realness.gitveu.protocol.BudsProtocol.ComponentRole
import uwu.realness.gitveu.protocol.BudsProtocol.EqPreset
import kotlin.math.roundToInt

/**
 * Verified open-source protocol handlers:
 * 1. Marshall / Zound Industries BLE GATT (c0ffee-audio/marshall-protocol)
 * 2. 1MORE SPP (Omega-Destroyer/PairFree docs/1more/PROTOCOL.md)
 * 3. EarFun SPP — EF framing (ChuiFeng-wind/EarKit & PairFree) + Qualcomm GAIA framing
 * 4. TOZO BLE GATT (GabriWar/tozo-control)
 */

// ═════════════════════════════════════════════════════════════════════════════
// 1. MARSHALL / ZOUND INDUSTRIES (BLE GATT)
// ═════════════════════════════════════════════════════════════════════════════
object MarshallProtocol {
    fun buildAncSet(mode: AncMode): ByteArray {
        val code: Byte = when (mode) {
            AncMode.OFF -> 0x00
            AncMode.NOISE_REDUCTION,
            AncMode.ADAPTIVE -> 0x01
            AncMode.TRANSPARENCY -> 0x02
        }
        return byteArrayOf(code)
    }

    fun parseAncMode(data: ByteArray): AncMode? {
        if (data.isEmpty()) return null
        return when (data[0].toInt() and 0xFF) {
            0x00 -> AncMode.OFF
            0x01 -> AncMode.NOISE_REDUCTION
            0x02 -> AncMode.TRANSPARENCY
            else -> null
        }
    }

    /**
     * Zound EQUALIZER_SETTINGS (00000017-1337-1dea-feed-c0ffee70c0de):
     * 1) Assign preset to step 0: [0x01, 0x00, presetId]
     * 2) Activate step 0:          [0x00, 0x00]
     */
    fun buildEqPresetSteps(preset: EqPreset): Pair<ByteArray, ByteArray> {
        val id: Byte = when (preset) {
            EqPreset.ORIGINAL_SOUND -> 0x00 // FLAT
            EqPreset.SERENADE -> 0x04       // POP / vocal
            EqPreset.DEEP_BASS -> 0x08      // BASS_BOOST
            EqPreset.PURE_BASS -> 0x02      // ROCK
        }
        return byteArrayOf(0x01, 0x00, id) to byteArrayOf(0x00, 0x00)
    }

    fun parseEqPreset(data: ByteArray): EqPreset? {
        if (data.size < 3) return null
        return when (data[2].toInt() and 0xFF) {
            0 -> EqPreset.ORIGINAL_SOUND
            4, 7, 9 -> EqPreset.SERENADE
            5, 6, 8 -> EqPreset.DEEP_BASS
            2, 3, 10, 11 -> EqPreset.PURE_BASS
            else -> null
        }
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// 2. 1MORE (RFCOMM SPP 0x00001101)
// Frame: [head(2), cmd(2), len(2), seq(2), xor(0..7), payload...]
// ═════════════════════════════════════════════════════════════════════════════
object OneMoreProtocol {
    const val HEAD_SENT_H: Int = 0x11
    const val HEAD_SENT_L: Int = 0x01
    const val HEAD_REPLY_H: Int = 0x01

    const val CMD_HANDSHAKE: Int = 0x004D
    const val CMD_BATTERY_GET: Int = 0x004E
    const val CMD_EQ_PARAMS_SET: Int = 0x0053
    const val CMD_EQ_PARAMS_GET: Int = 0x0054
    const val CMD_FIND_RING: Int = 0x005A
    const val CMD_FIND_SUPPORT: Int = 0x005B
    const val CMD_ANC_SET: Int = 0x005E
    const val CMD_ANC_GET: Int = 0x005F
    const val CMD_AUTOPLAY_SET: Int = 0x0062
    const val CMD_AUTOPLAY_GET: Int = 0x0063
    const val CMD_EQ_PRESET_SET: Int = 0x0069
    const val CMD_EQ_PRESET_GET: Int = 0x006A
    const val CMD_CONN_MODE_SET: Int = 0x006B
    const val CMD_CONN_MODE_GET: Int = 0x006C
    const val CMD_DUAL_SET: Int = 0x0076
    const val CMD_DUAL_GET: Int = 0x0077
    const val CMD_SPATIAL_SET: Int = 0x0082
    const val CMD_SPATIAL_GET: Int = 0x0083

    val EQ_FREQS_10: IntArray = intArrayOf(31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000)
    val EQ_QS_10: IntArray = intArrayOf(70, 70, 70, 70, 70, 70, 70, 70, 70, 70)

    data class Packet(val cmd: Int, val seq: Int, val payload: ByteArray)

    fun buildPacket(cmd: Int, seq: Int, payload: ByteArray = ByteArray(0), declaredLen: Int = payload.size): ByteArray {
        val header = byteArrayOf(
            HEAD_SENT_H.toByte(),
            HEAD_SENT_L.toByte(),
            ((cmd ushr 8) and 0xFF).toByte(),
            (cmd and 0xFF).toByte(),
            ((declaredLen ushr 8) and 0xFF).toByte(),
            (declaredLen and 0xFF).toByte(),
            ((seq ushr 8) and 0xFF).toByte(),
            (seq and 0xFF).toByte()
        )
        var xor = 0
        for (b in header) xor = xor xor (b.toInt() and 0xFF)
        return header + byteArrayOf((xor and 0xFF).toByte()) + payload
    }

    fun buildHandshake(seq: Int): ByteArray = buildPacket(CMD_HANDSHAKE, seq, byteArrayOf(0x01))
    fun buildBatteryReq(seq: Int): ByteArray = buildPacket(CMD_BATTERY_GET, seq)
    fun buildAncReq(seq: Int): ByteArray = buildPacket(CMD_ANC_GET, seq)
    fun buildAncSet(seq: Int, mode: AncMode): ByteArray {
        val code: Byte = when (mode) {
            AncMode.OFF -> 0x00
            AncMode.NOISE_REDUCTION -> 0x01
            AncMode.TRANSPARENCY -> 0x03
            AncMode.ADAPTIVE -> 0x07 // 1MORE Adaptive ANC (EVO / Aero / SonoFlow)
        }
        return buildPacket(CMD_ANC_SET, seq, byteArrayOf(code))
    }

    fun buildAncLevelSet(seq: Int, level: HuaweiProtocol.AncLevel): ByteArray {
        val code: Byte = when (level) {
            HuaweiProtocol.AncLevel.COMFORT -> 0x02 // Mild
            HuaweiProtocol.AncLevel.GENERAL -> 0x04 // WNR / Wind Noise Reduction
            HuaweiProtocol.AncLevel.ULTRA -> 0x01   // Strong
            HuaweiProtocol.AncLevel.DYNAMIC -> 0x07 // Adaptive
        }
        return buildPacket(CMD_ANC_SET, seq, byteArrayOf(code))
    }

    fun buildConnModeReq(seq: Int): ByteArray = buildPacket(CMD_CONN_MODE_GET, seq)
    fun buildGameModeSet(seq: Int, enabled: Boolean): ByteArray =
        buildPacket(CMD_CONN_MODE_SET, seq, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildDualReq(seq: Int): ByteArray = buildPacket(CMD_DUAL_GET, seq)
    fun buildDualSet(seq: Int, enabled: Boolean): ByteArray =
        buildPacket(CMD_DUAL_SET, seq, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildSpatialReq(seq: Int): ByteArray = buildPacket(CMD_SPATIAL_GET, seq)
    fun buildSpatialSet(seq: Int, enabled: Boolean): ByteArray =
        buildPacket(CMD_SPATIAL_SET, seq, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildAutoPlayReq(seq: Int): ByteArray = buildPacket(CMD_AUTOPLAY_GET, seq)
    fun buildAutoPlaySet(seq: Int, enabled: Boolean): ByteArray =
        buildPacket(CMD_AUTOPLAY_SET, seq, byteArrayOf(if (enabled) 0x01 else 0x02))

    fun buildFindReq(seq: Int): ByteArray = buildPacket(CMD_FIND_SUPPORT, seq, byteArrayOf(0x01))
    fun buildFindRing(seq: Int, left: Boolean, right: Boolean): ByteArray =
        buildPacket(CMD_FIND_RING, seq, byteArrayOf(if (left) 0x01 else 0x00, if (right) 0x01 else 0x00))

    fun buildEqPresetReq(seq: Int): ByteArray = buildPacket(CMD_EQ_PRESET_GET, seq)
    fun buildEqPresetSet(seq: Int, preset: EqPreset): ByteArray {
        val id: Byte = when (preset) {
            EqPreset.ORIGINAL_SOUND -> 0x00 // Studio
            EqPreset.SERENADE -> 0x0B       // Loud / Vocal enhancement
            EqPreset.DEEP_BASS -> 0x06      // Deep
            EqPreset.PURE_BASS -> 0x02      // Bass booster
        }
        return buildPacket(CMD_EQ_PRESET_SET, seq, byteArrayOf(id))
    }

    fun buildEqParamsReq(seq: Int): ByteArray {
        val payload = ByteArray(EQ_FREQS_10.size * 2)
        for (i in EQ_FREQS_10.indices) {
            val f = EQ_FREQS_10[i]
            payload[i * 2] = ((f ushr 8) and 0xFF).toByte()
            payload[i * 2 + 1] = (f and 0xFF).toByte()
        }
        return buildPacket(CMD_EQ_PARAMS_GET, seq, payload, declaredLen = 20)
    }

    fun buildEqCustomSet(seq: Int, gainsDb: List<Int>): ByteArray {
        val payload = ByteArray(10 * 7)
        for (i in 0 until 10) {
            val g = gainsDb.getOrElse(i) { 0 }.coerceIn(-3, 3)
            val raw = 1200 + g * 100
            val hz = EQ_FREQS_10[i]
            val q = EQ_QS_10[i]
            val base = i * 7
            payload[base] = 0x01
            payload[base + 1] = ((raw ushr 8) and 0xFF).toByte()
            payload[base + 2] = (raw and 0xFF).toByte()
            payload[base + 3] = ((hz ushr 8) and 0xFF).toByte()
            payload[base + 4] = (hz and 0xFF).toByte()
            payload[base + 5] = ((q ushr 8) and 0xFF).toByte()
            payload[base + 6] = (q and 0xFF).toByte()
        }
        return buildPacket(CMD_EQ_PARAMS_SET, seq, payload)
    }

    fun parsePacketsFromStreamBuffer(buf: ByteArray): Pair<List<Packet>, ByteArray> {
        val out = mutableListOf<Packet>()
        var off = 0
        while (off + 9 <= buf.size) {
            if ((buf[off].toInt() and 0xFF) != HEAD_REPLY_H) {
                off++
                continue
            }
            val headLow = buf[off + 1].toInt() and 0xFF
            val cmd = ((buf[off + 2].toInt() and 0xFF) shl 8) or (buf[off + 3].toInt() and 0xFF)
            val len = ((buf[off + 4].toInt() and 0xFF) shl 8) or (buf[off + 5].toInt() and 0xFF)
            val seq = ((buf[off + 6].toInt() and 0xFF) shl 8) or (buf[off + 7].toInt() and 0xFF)
            var xor = 0
            for (i in 0 until 8) xor = xor xor (buf[off + i].toInt() and 0xFF)
            val xorOk = (xor and 0xFF) == (buf[off + 8].toInt() and 0xFF)
            val knownCmd = cmd in setOf(
                CMD_HANDSHAKE, CMD_BATTERY_GET, CMD_EQ_PARAMS_GET, CMD_EQ_PARAMS_SET,
                CMD_FIND_RING, CMD_FIND_SUPPORT, CMD_ANC_GET, CMD_ANC_SET,
                CMD_AUTOPLAY_GET, CMD_AUTOPLAY_SET, CMD_EQ_PRESET_GET, CMD_EQ_PRESET_SET,
                CMD_CONN_MODE_GET, CMD_CONN_MODE_SET, CMD_DUAL_GET, CMD_DUAL_SET,
                CMD_SPATIAL_GET, CMD_SPATIAL_SET
            )
            if (len > 1024 || (!xorOk && !(headLow <= 1 && knownCmd))) {
                off++
                continue
            }
            if (off + 9 + len > buf.size) break
            val payload = if (len > 0) buf.copyOfRange(off + 9, off + 9 + len) else ByteArray(0)
            out.add(Packet(cmd, seq, payload))
            off += 9 + len
        }
        return out to (if (off < buf.size) buf.copyOfRange(off, buf.size) else ByteArray(0))
    }

    fun parseBattery(payload: ByteArray, singleHeadset: Boolean): List<BatteryInfo> {
        if (payload.size < 10) return emptyList()
        val l = (payload[4].toInt() and 0xFF).let { if (it in 1..100) it else -1 }
        val r = (payload[8].toInt() and 0xFF).let { if (it in 1..100) it else -1 }
        val c = (payload[9].toInt() and 0xFF).let { if (it in 1..100) it else -1 }
        return if (singleHeadset) {
            val main = if (l >= 0) l else r
            listOf(BatteryInfo(ComponentRole.LEFT_EAR, main, false))
        } else {
            listOf(
                BatteryInfo(ComponentRole.LEFT_EAR, l, false),
                BatteryInfo(ComponentRole.RIGHT_EAR, r, false),
                BatteryInfo(ComponentRole.CASE, c, false)
            )
        }
    }

    fun parseAncMode(payload: ByteArray): Pair<AncMode, HuaweiProtocol.AncLevel?>? {
        if (payload.isEmpty()) return null
        return when (payload[0].toInt() and 0xFF) {
            0x00 -> AncMode.OFF to null
            0x01 -> AncMode.NOISE_REDUCTION to HuaweiProtocol.AncLevel.ULTRA
            0x02 -> AncMode.NOISE_REDUCTION to HuaweiProtocol.AncLevel.COMFORT
            0x04 -> AncMode.NOISE_REDUCTION to HuaweiProtocol.AncLevel.GENERAL
            0x07 -> AncMode.ADAPTIVE to HuaweiProtocol.AncLevel.DYNAMIC
            0x03, 0x05, 0x06 -> AncMode.TRANSPARENCY to null
            else -> null
        }
    }

    fun parseEqPreset(payload: ByteArray): EqPreset? {
        if (payload.isEmpty()) return null
        return when (payload[0].toInt() and 0xFF) {
            0x00, 0x03, 0x04, 0x09, 0x0A -> EqPreset.ORIGINAL_SOUND
            0x05, 0x0B -> EqPreset.SERENADE
            0x01, 0x06 -> EqPreset.DEEP_BASS
            0x02, 0x07, 0x08 -> EqPreset.PURE_BASS
            else -> null
        }
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// 3. EARFUN (EF 0xEF..0xFE framing + Qualcomm GAIA 0xFF 0x04 framing)
// ═════════════════════════════════════════════════════════════════════════════
object EarFunProtocol {
    // EF commands
    const val EF_BATTERY_GET: Int = 0x1014
    const val EF_CHARGING_GET: Int = 0x1016
    const val EF_BOX_GET: Int = 0x1018
    const val EF_GAME_GET: Int = 0x2030
    const val EF_GAME_SET: Int = 0x2035
    const val EF_FIND_SET: Int = 0x2055
    const val EF_ANC_GET: Int = 0x2080
    const val EF_ANC_SET: Int = 0x2085
    const val EF_EQ_SET: Int = 0x2095
    const val EF_DUAL_GET: Int = 0x2140
    const val EF_DUAL_SET: Int = 0x2145
    const val EF_SPATIAL_GET: Int = 0x2190
    const val EF_SPATIAL_SET: Int = 0x2195

    // Qualcomm GAIA command IDs (vendor 0x000A, type 0x03)
    const val QCC_BAT_LEFT: Int = 0x06
    const val QCC_BAT_RIGHT: Int = 0x07
    const val QCC_GAME_SET: Int = 0x12
    const val QCC_GAME_GET: Int = 0x13
    const val QCC_ANC_SET: Int = 0x14
    const val QCC_ANC_GET: Int = 0x15
    const val QCC_BAT_BOX: Int = 0x17
    const val QCC_DUAL_GET: Int = 0x26
    const val QCC_DUAL_SET: Int = 0x27
    const val QCC_FIND_SET: Int = 0x32

    private val FREQS_10 = intArrayOf(31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000)

    sealed class Packet {
        data class Ef(val cmd: Int, val payload: ByteArray) : Packet()
        data class Qcc(val cid: Int, val payload: ByteArray) : Packet()
    }

    fun buildEf(cmd: Int, payload: ByteArray = ByteArray(0)): ByteArray {
        val out = ByteArray(payload.size + 6)
        out[0] = 0xEF.toByte()
        out[1] = ((cmd ushr 8) and 0xFF).toByte()
        out[2] = (cmd and 0xFF).toByte()
        out[3] = (payload.size and 0xFF).toByte()
        var sum = payload.size
        for (i in payload.indices) {
            out[4 + i] = payload[i]
            sum += payload[i].toInt() and 0xFF
        }
        out[4 + payload.size] = (sum and 0xFF).toByte()
        out[5 + payload.size] = 0xFE.toByte()
        return out
    }

    fun buildQcc(cid: Int, payload: ByteArray = ByteArray(0)): ByteArray {
        val out = ByteArray(8 + payload.size)
        out[0] = 0xFF.toByte()
        out[1] = 0x04
        out[2] = 0x00
        out[3] = (payload.size and 0xFF).toByte()
        out[4] = 0x00
        out[5] = 0x0A
        out[6] = 0x03
        out[7] = (cid and 0xFF).toByte()
        if (payload.isNotEmpty()) System.arraycopy(payload, 0, out, 8, payload.size)
        return out
    }

    fun buildQueryList(isQcc: Boolean, singleHeadset: Boolean, hasSpatial: Boolean): List<ByteArray> = if (isQcc) {
        buildList {
            add(buildQcc(QCC_BAT_LEFT))
            if (!singleHeadset) {
                add(buildQcc(QCC_BAT_RIGHT))
                add(buildQcc(QCC_BAT_BOX))
            }
            add(buildQcc(QCC_ANC_GET))
            add(buildQcc(QCC_GAME_GET))
            add(buildQcc(QCC_DUAL_GET))
        }
    } else {
        buildList {
            add(buildEf(EF_BATTERY_GET))
            if (!singleHeadset) {
                add(buildEf(EF_BOX_GET))
                add(buildEf(EF_CHARGING_GET))
            }
            add(buildEf(EF_ANC_GET))
            add(buildEf(EF_GAME_GET))
            add(buildEf(EF_DUAL_GET))
            if (hasSpatial) add(buildEf(EF_SPATIAL_GET))
        }
    }

    fun buildAncSet(isQcc: Boolean, isHeadphoneEf: Boolean, isAirPro4i: Boolean, mode: AncMode): ByteArray {
        if (isQcc) {
            val v: Byte = when (mode) {
                AncMode.OFF -> 0x00
                AncMode.NOISE_REDUCTION,
                AncMode.ADAPTIVE -> 0x01
                AncMode.TRANSPARENCY -> 0x02
            }
            return buildQcc(QCC_ANC_SET, byteArrayOf(v))
        }
        val v: Byte = when (mode) {
            AncMode.OFF -> 0x01
            AncMode.TRANSPARENCY -> 0x02
            AncMode.NOISE_REDUCTION,
            AncMode.ADAPTIVE -> when {
                isAirPro4i -> 0x03
                isHeadphoneEf -> 0x05
                else -> 0x04
            }
        }
        return buildEf(EF_ANC_SET, byteArrayOf(v))
    }

    fun buildGameSet(isQcc: Boolean, enabled: Boolean): ByteArray = if (isQcc) {
        buildQcc(QCC_GAME_SET, byteArrayOf(if (enabled) 0x01 else 0x00))
    } else {
        buildEf(EF_GAME_SET, byteArrayOf(if (enabled) 0x02 else 0x01))
    }

    fun buildDualSet(isQcc: Boolean, enabled: Boolean): ByteArray = if (isQcc) {
        buildQcc(QCC_DUAL_SET, byteArrayOf(if (enabled) 0x01 else 0x00))
    } else {
        buildEf(EF_DUAL_SET, byteArrayOf(if (enabled) 0x02 else 0x01))
    }

    fun buildSpatialSet(enabled: Boolean): ByteArray =
        buildEf(EF_SPATIAL_SET, byteArrayOf(if (enabled) 0x02 else 0x01))

    fun buildFindSet(isQcc: Boolean, left: Boolean, right: Boolean): ByteArray = if (isQcc) {
        val bits = ((if (right) 1 else 0) shl 1) or (if (left) 1 else 0)
        buildQcc(QCC_FIND_SET, byteArrayOf(bits.toByte()))
    } else {
        buildEf(EF_FIND_SET, byteArrayOf(if (left) 0x01 else 0x00, if (right) 0x01 else 0x00))
    }

    fun buildEfCustomEqFrames(gainsDb: List<Int>): List<ByteArray> {
        val clamped = List(10) { i -> gainsDb.getOrElse(i) { 0 }.coerceIn(-6, 6) }
        val maxGain = clamped.maxOrNull() ?: 0
        val masterRaw = (-2 - maxOf(0, maxGain)) * 60
        val qRaw = (0.7 * 4096.0).roundToInt()
        return clamped.indices.map { i ->
            val fRaw = FREQS_10[i] * 3
            val gRaw = clamped[i] * 60
            val p = byteArrayOf(
                10,
                (i + 1).toByte(),
                ((masterRaw ushr 8) and 0xFF).toByte(),
                (masterRaw and 0xFF).toByte(),
                ((fRaw ushr 8) and 0xFF).toByte(),
                (fRaw and 0xFF).toByte(),
                ((gRaw ushr 8) and 0xFF).toByte(),
                (gRaw and 0xFF).toByte(),
                ((qRaw ushr 8) and 0xFF).toByte(),
                (qRaw and 0xFF).toByte()
            )
            buildEf(EF_EQ_SET, p)
        }
    }

    fun parsePacketsFromStreamBuffer(buf: ByteArray, isQcc: Boolean): Pair<List<Packet>, ByteArray> {
        val out = mutableListOf<Packet>()
        var off = 0
        if (isQcc) {
            while (off + 6 <= buf.size) {
                if ((buf[off].toInt() and 0xFF) != 0xFF) {
                    off++
                    continue
                }
                val ver = buf[off + 1].toInt() and 0xFF
                if (ver != 0x03 && ver != 0x04) {
                    off++
                    continue
                }
                val flags = buf[off + 2].toInt() and 0xFF
                val n: Int
                val hl: Int
                if ((flags and 2) != 0) {
                    if (off + 5 > buf.size) break
                    n = ((buf[off + 3].toInt() and 0xFF) shl 8) or (buf[off + 4].toInt() and 0xFF)
                    hl = 5
                } else {
                    n = buf[off + 3].toInt() and 0xFF
                    hl = 4
                }
                val total = hl + 4 + n + (if ((flags and 1) != 0) 1 else 0)
                if (off + total > buf.size) break
                val vendor = ((buf[off + hl].toInt() and 0xFF) shl 8) or (buf[off + hl + 1].toInt() and 0xFF)
                val bType = buf[off + hl + 2].toInt() and 0xFF
                val cid = buf[off + hl + 3].toInt() and 0xFF
                if (vendor == 0x000A && (bType == 0x83 || bType == 0x03)) {
                    val dataStart = off + hl + 5 // skip status byte
                    val dataEnd = off + hl + 4 + n
                    val payload = if (dataEnd > dataStart) buf.copyOfRange(dataStart, dataEnd) else ByteArray(0)
                    out.add(Packet.Qcc(cid, payload))
                }
                off += total
            }
        } else {
            while (off + 6 <= buf.size) {
                if ((buf[off].toInt() and 0xFF) != 0xEF) {
                    off++
                    continue
                }
                val len = buf[off + 3].toInt() and 0xFF
                val total = len + 6
                if (off + total > buf.size) break
                if ((buf[off + total - 1].toInt() and 0xFF) != 0xFE) {
                    off++
                    continue
                }
                val cmd = ((buf[off + 1].toInt() and 0xFF) shl 8) or (buf[off + 2].toInt() and 0xFF)
                val payload = if (len > 0) buf.copyOfRange(off + 4, off + 4 + len) else ByteArray(0)
                out.add(Packet.Ef(cmd, payload))
                off += total
            }
        }
        return out to (if (off < buf.size) buf.copyOfRange(off, buf.size) else ByteArray(0))
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// 4. TOZO (BLE GATT B610/B611/B612 & FAA0/FAA1/FAA2, GabriWar/tozo-control)
// GET: [0x00, paramId, 0x00, 0x00]
// SET: [0x10, paramId, payload.size, payload..., sum(payload) & 0xFF]
// ═════════════════════════════════════════════════════════════════════════════
object TozoProtocol {
    const val PARAM_BATTERY: Int = 0x02
    const val PARAM_ANC_TOGGLE: Int = 0x04
    const val PARAM_TRANSPARENCY: Int = 0x05
    const val PARAM_GAME_MODE: Int = 0x06
    const val PARAM_EQ: Int = 0x0B
    const val PARAM_EQ_RESET: Int = 0x0C
    const val PARAM_WEAR_DETECTION: Int = 0x16
    const val PARAM_MULTIPOINT: Int = 0x25
    const val PARAM_LDAC: Int = 0x29
    const val PARAM_ANC_MODE: Int = 0x30

    private val DEFAULT_QS = intArrayOf(5, 6, 7, 8, 10, 12, 14, 16, 18, 20)

    fun buildGet(paramId: Int): ByteArray =
        byteArrayOf(0x00, paramId.toByte(), 0x00, 0x00)

    fun buildSet(paramId: Int, payload: ByteArray): ByteArray {
        val out = ByteArray(4 + payload.size)
        out[0] = 0x10
        out[1] = paramId.toByte()
        out[2] = payload.size.toByte()
        var sum = 0
        for (i in payload.indices) {
            out[3 + i] = payload[i]
            sum += payload[i].toInt() and 0xFF
        }
        out[3 + payload.size] = (sum and 0xFF).toByte()
        return out
    }

    fun buildBatteryReq(): ByteArray = buildGet(PARAM_BATTERY)
    fun buildGameModeReq(): ByteArray = buildGet(PARAM_GAME_MODE)
    fun buildGameModeSet(enabled: Boolean): ByteArray =
        buildSet(PARAM_GAME_MODE, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildAncReq(): ByteArray = buildGet(PARAM_ANC_MODE)
    fun buildAncSet(mode: AncMode): ByteArray {
        val v: Byte = when (mode) {
            AncMode.OFF -> 0x00
            AncMode.NOISE_REDUCTION,
            AncMode.ADAPTIVE -> 0x01
            AncMode.TRANSPARENCY -> 0x02
        }
        return buildSet(PARAM_ANC_MODE, byteArrayOf(v))
    }

    fun buildWearSet(enabled: Boolean): ByteArray =
        buildSet(PARAM_WEAR_DETECTION, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildDualSet(enabled: Boolean): ByteArray =
        buildSet(PARAM_MULTIPOINT, byteArrayOf(if (enabled) 0x01 else 0x00))

    fun buildLdacSet(enabled: Boolean): ByteArray =
        buildSet(PARAM_LDAC, byteArrayOf(if (enabled) 0x01 else 0x00))

    /** Hardware range 0..50 where 50 = 0 dB and 0 = -5 dB */
    fun buildCustomEqSet(gainsDb: List<Int>, qs: IntArray = DEFAULT_QS): ByteArray {
        val payload = ByteArray(20)
        for (i in 0 until 10) {
            val db = gainsDb.getOrElse(i) { 0 }.coerceIn(-5, 0)
            payload[i] = (50 + db * 10).coerceIn(0, 50).toByte()
            payload[10 + i] = qs.getOrElse(i) { DEFAULT_QS[i] }.toByte()
        }
        return buildSet(PARAM_EQ, payload)
    }

    fun buildEqPresetSet(preset: EqPreset): ByteArray {
        val rawGains = when (preset) {
            EqPreset.ORIGINAL_SOUND -> return buildSet(PARAM_EQ_RESET, byteArrayOf(0x00))
            EqPreset.DEEP_BASS -> intArrayOf(50, 45, 38, 25, 25, 25, 25, 25, 25, 25)
            EqPreset.PURE_BASS -> intArrayOf(45, 40, 30, 20, 18, 18, 20, 32, 42, 48)
            EqPreset.SERENADE -> intArrayOf(20, 22, 30, 40, 45, 45, 38, 28, 22, 20)
        }
        val payload = ByteArray(20)
        for (i in 0 until 10) {
            payload[i] = rawGains[i].toByte()
            payload[10 + i] = DEFAULT_QS[i].toByte()
        }
        return buildSet(PARAM_EQ, payload)
    }

    data class Packet(val paramId: Int, val payload: ByteArray)

    fun parseNotification(raw: ByteArray): Packet? {
        if (raw.size < 4) return null
        val paramId = raw[1].toInt() and 0xFF
        val payload = raw.copyOfRange(3, raw.size)
        return Packet(paramId, payload)
    }
}
