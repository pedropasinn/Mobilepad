package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.motion.MotionSample
import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Feedback
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.zip.CRC32
import kotlin.math.roundToInt

/**
 * DualSense for a PC, phone or TV. The real one speaks classic Bluetooth, where Android does not let an
 * app say who made the controller; Bluetooth LE does, and hosts look only at maker, product and reports.
 * The PlayStation itself also asks for a proof only Sony's hardware can give, so it does not accept it.
 *
 * Like the real one it starts with a short report any host understands; a host that knows the DualSense
 * reads its calibration, and from then on gets the full report with motion.
 */
class DualSenseProfile(private val address: ByteArray) : HidProfile {
    override val id = ID
    override val sdp = null
    override val deviceName = "DualSense Wireless Controller"
    override val ble = BleIdentity(
        "Sony Interactive Entertainment", "DualSense Wireless Controller", 0x054C, 0x0CE6, 0x0100, DESCRIPTOR,
        listOf(REPORT_SHORT, REPORT_FULL).map { BleReport(it, BleReport.Kind.INPUT) } + BleReport(REPORT_FULL, BleReport.Kind.OUTPUT) +
            listOf(FEATURE_CALIBRATION, FEATURE_PAIRING, FEATURE_FIRMWARE).map { BleReport(it, BleReport.Kind.FEATURE) },
    )
    override var onFeedback: ((Feedback) -> Unit)? = null

    @Volatile private var link: HidLink? = null
    @Volatile private var last = ControllerState.NEUTRAL
    @Volatile private var motion: MotionSample? = null
    @Volatile private var full = false
    private var sequence = 0
    private val sender = PacedSender({ XboxProfile.INTERVAL_MS }) { s ->
        link?.let { if (full) it.send(REPORT_FULL, fullReport(s)) else it.send(REPORT_SHORT, shortReport(s)) } ?: false
    }

    override fun attach(link: HidLink) {
        this.link = link
        sender.reset()
        sender.offer(last)
    }

    override fun detach() {
        link = null
        full = false
        onFeedback?.invoke(Feedback(0, 0, 0))
    }

    override fun onState(state: ControllerState) {
        if (state == last) return
        last = state
        if (link != null) sender.offer(state)
    }

    override fun onMotion(sample: MotionSample?) {
        motion = sample
        if (full && link != null) sender.offer(last)
    }

    override fun onGetReport(reportId: Int): ByteArray = when (reportId) {
        FEATURE_CALIBRATION -> { full = true; sign(0xA3, reportId, calibration()) }
        FEATURE_PAIRING -> sign(0xA3, reportId, ByteArray(19).also { address.reversedArray().copyInto(it) })
        FEATURE_FIRMWARE -> sign(0xA3, reportId, firmware())
        REPORT_FULL -> fullReport(last)
        else -> shortReport(last)
    }

    override fun onOutputReport(reportId: Int, data: ByteArray) {
        if (reportId != REPORT_FULL || data.size < 46) return
        full = true
        val flags = data[2].toInt()
        if (flags and 0x03 != 0 || data[40].toInt() and 0x04 != 0) rumble = (data[5].toInt() and 0xFF) to (data[4].toInt() and 0xFF)
        if (data[3].toInt() and 0x10 != 0) player = playerOf(data[45].toInt() and 0x1F)
        onFeedback?.invoke(Feedback(rumble.first, rumble.second, player))
    }

    private var rumble = 0 to 0
    private var player = 0

    @Synchronized
    private fun fullReport(s: ControllerState): ByteArray {
        val b = ByteBuffer.allocate(77).order(ByteOrder.LITTLE_ENDIAN)
        b.put(0x01)
        b.put(stick(s.leftX)).put(stickDown(s.leftY)).put(stick(s.rightX)).put(stickDown(s.rightY))
        b.put(s.leftTrigger.toByte()).put(s.rightTrigger.toByte())
        b.put((sequence++).toByte())
        buttons(s).forEach(b::put)
        b.position(1 + 15)
        // DualSense axes: x right, y out of the face, z towards the player.
        val m = motion
        for (v in floatArrayOf(m?.gyroX ?: 0f, m?.gyroZ ?: 0f, -(m?.gyroY ?: 0f))) b.putShort(raw(v, GYRO_PER_DPS))
        for (v in floatArrayOf(m?.accelX ?: 0f, m?.accelZ ?: 1f, -(m?.accelY ?: 0f))) b.putShort(raw(v, ACCEL_PER_G))
        b.putInt(((m?.timestampNs ?: System.nanoTime()) * 3 / 1000).toInt())
        b.position(1 + 32)
        b.put(0x80.toByte())       // no finger on the touchpad
        b.position(1 + 36)
        b.put(0x80.toByte())
        b.position(1 + 52)
        b.put(0x0A)                // battery full
        return sign(0xA1, REPORT_FULL, b.array())
    }

    private fun calibration() = ByteBuffer.allocate(40).order(ByteOrder.LITTLE_ENDIAN).apply {
        repeat(3) { putShort(0) }                                                         // gyro bias
        val turn = (GYRO_PER_DPS * SPEED_DPS).toInt().toShort()
        repeat(3) { putShort(turn); putShort((-turn).toShort()) }                         // ± at the reference speed
        repeat(2) { putShort(SPEED_DPS.toShort()) }
        repeat(3) { putShort(ACCEL_PER_G.toInt().toShort()); putShort((-ACCEL_PER_G.toInt()).toShort()) }
    }.array()

    private fun firmware() = ByteBuffer.allocate(63).order(ByteOrder.LITTLE_ENDIAN).apply {
        put("Jun 19 2023".toByteArray()); put("14:47:34".toByteArray())
        putInt(23, 0x01000208); putInt(27, 0x0110002A); putShort(43, 0x0224)
    }.array()

    companion object {
        const val ID = "playstation"
        private const val REPORT_SHORT = 0x01
        private const val REPORT_FULL = 0x31
        private const val FEATURE_CALIBRATION = 0x05
        private const val FEATURE_PAIRING = 0x09
        private const val FEATURE_FIRMWARE = 0x20
        private const val GYRO_PER_DPS = 16f
        private const val SPEED_DPS = 540
        private const val ACCEL_PER_G = 8192f

        private fun raw(v: Float, scale: Float) = (v * scale).roundToInt().coerceIn(-32768, 32767).toShort()
        private fun stick(v: Short) = ((v + 32768) shr 8).toByte()
        private fun stickDown(v: Short) = ((32767 - v) shr 8).toByte()

        /** Hat (8 = released) and face buttons by position, then shoulders and the rest, then PS. */
        private fun buttons(s: ControllerState): ByteArray {
            fun bit(mask: Int, value: Int) = if (s.isPressed(mask)) value else 0
            return byteArrayOf(
                (HidDescriptor.hat(s) or bit(Buttons.X, 0x10) or bit(Buttons.A, 0x20) or bit(Buttons.B, 0x40) or bit(Buttons.Y, 0x80)).toByte(),
                (bit(Buttons.LEFT_SHOULDER, 0x01) or bit(Buttons.RIGHT_SHOULDER, 0x02) or
                    (if (s.leftTrigger > 0) 0x04 else 0) or (if (s.rightTrigger > 0) 0x08 else 0) or
                    bit(Buttons.BACK, 0x10) or bit(Buttons.START, 0x20) or bit(Buttons.LEFT_THUMB, 0x40) or bit(Buttons.RIGHT_THUMB, 0x80)).toByte(),
                bit(Buttons.GUIDE, 0x01).toByte(),
            )
        }

        internal fun shortReport(s: ControllerState): ByteArray =
            byteArrayOf(stick(s.leftX), stickDown(s.leftY), stick(s.rightX), stickDown(s.rightY)) + buttons(s) +
                byteArrayOf(s.leftTrigger.toByte(), s.rightTrigger.toByte())

        /** The five lights under the touchpad: one lit is player 1, two player 2… */
        internal fun playerOf(lights: Int) = Integer.bitCount(lights)

        /** Writes the checksum over the direction [seed], the id and the data into the last four bytes. */
        internal fun sign(seed: Int, reportId: Int, data: ByteArray): ByteArray {
            val crc = CRC32().apply { update(seed); update(reportId); update(data, 0, data.size - 4) }.value.toInt()
            ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN).putInt(data.size - 4, crc)
            return data
        }

        /** Report descriptor of the real controller. */
        val DESCRIPTOR = hex(
            """
            05 01 09 05 a1 01 85 01 09 30 09 31 09 32 09 35 15 00 26 ff 00 75 08 95 04 81 02 09 39 15 00 25
            07 35 00 46 3b 01 65 14 75 04 95 01 81 42 65 00 05 09 19 01 29 0e 15 00 25 01 75 01 95 0e 81 02
            75 06 95 01 81 01 05 01 09 33 09 34 15 00 26 ff 00 75 08 95 02 81 02 06 00 ff 15 00 26 ff 00 75
            08 95 4d 85 31 09 31 91 02 09 3b 81 02 85 32 09 32 95 8d 91 02 85 33 09 33 95 cd 91 02 85 34 09
            34 96 0d 01 91 02 85 35 09 35 96 4d 01 91 02 85 36 09 36 96 8d 01 91 02 85 37 09 37 96 cd 01 91
            02 85 38 09 38 96 0d 02 91 02 85 39 09 39 96 22 02 91 02 06 80 ff 85 05 09 33 95 28 b1 02 85 08
            09 34 95 2f b1 02 85 09 09 24 95 13 b1 02 85 20 09 26 95 3f b1 02 85 22 09 40 95 3f b1 02 85 80
            09 28 95 3f b1 02 85 81 09 29 95 3f b1 02 85 82 09 2a 95 09 b1 02 85 83 09 2b 95 3f b1 02 85 f1
            09 31 95 3f b1 02 85 f2 09 32 95 0f b1 02 85 f0 09 30 95 3f b1 02 c0
            """,
        )
    }
}
