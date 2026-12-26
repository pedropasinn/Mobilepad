package io.github.pedropasinn.mobilepad.protocol

import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Wire format compatible with the Remote Gamepad PC app (phone v1.9, PC v1.22).
 *
 * Phone -> PC header (7 bytes, little-endian):
 *   u16 length (whole packet, header included) | u8 major | u8 minor | u16 sequence | u8 type
 * PC -> phone header (5 bytes): same without the sequence.
 */
object Wire {
    const val MAJOR: Byte = 1
    const val MINOR: Byte = 9
    const val HEADER_SIZE = 7
    const val RX_HEADER_SIZE = 5

    const val TYPE_HELLO = 0
    const val TYPE_STATE = 1
    const val TYPE_FEEDBACK = 2
    /** Mobilepad extension: u8 modifiers, u8 count, count × u8 HID key usages. */
    const val TYPE_KEYBOARD = 16
    /** Mobilepad extension, over UDP: one motion sample, see [io.github.pedropasinn.mobilepad.motion.MotionSample]. */
    const val TYPE_MOTION = 17
    /** Motion sensor: the controller's current position becomes neutral (angle reset). */
    const val TYPE_MOTION_RECENTER = 23
    /** Programs the PC companion can start for the phone: see [io.github.pedropasinn.mobilepad.net.PcLauncher]. */
    const val TYPE_LAUNCH_LIST_REQUEST = 30
    /** Host → phone: UTF-8 JSON array of { id, name, layout? }. */
    const val TYPE_LAUNCH_LIST = 31
    /** Phone → host: UTF-8 id of the entry to start. */
    const val TYPE_LAUNCH = 32
    /** Host → phone: u8 1 started / 0 failed, then the UTF-8 id. */
    const val TYPE_LAUNCH_RESULT = 33
    /** Host → phone: UTF-8 name of the controller layout to switch to. */
    const val TYPE_LAYOUT = 34
    /**
     * Host → phone every ~500 ms on the control channel (Mobilepad companion only): u32 host time in
     * ms, u16 last round trip in 0.1 ms (0xFFFF unknown), u8 flags ([HEARTBEAT_STALLED]). Once one has
     * arrived, silence means the host is gone even if TCP never reports it.
     */
    const val TYPE_HEARTBEAT = 35
    /** Phone → host: the u32 of the heartbeat it answers (the host measures the round trip). */
    const val TYPE_HEARTBEAT_ECHO = 36
    /** Phone → host, empty: the user disconnected; the host unplugs the pad instead of keeping it for a reconnection. */
    const val TYPE_GOODBYE = 37
    /** Host → phone, once after the handshake: UTF-8 name of the computer (over the cable the phone has no other way to know it). */
    const val TYPE_HOST_NAME = 38
    const val TYPE_MOTION_PREVIEW = 39
    /** Heartbeat flag: the host received no state for a while and set its pad to neutral. */
    const val HEARTBEAT_STALLED = 1

    /** Appended to hello and reply when both sides are Mobilepad. */
    val EXTENSION_MAGIC = "MBP".toByteArray(Charsets.US_ASCII)
    const val EXTENSION_VERSION: Byte = 1

    fun frame(type: Int, sequence: Int, payload: ByteArray): ByteArray {
        val total = HEADER_SIZE + payload.size
        return ByteBuffer.allocate(total).order(ByteOrder.LITTLE_ENDIAN)
            .putShort(total.toShort())
            .put(MAJOR)
            .put(MINOR)
            // floorMod: the counter is an Int that eventually wraps negative.
            .putShort(Math.floorMod(sequence, 65535).toShort())
            .put(type.toByte())
            .put(payload)
            .array()
    }

    /** Parses one complete packet received from the PC (length prefix included). */
    fun parse(packet: ByteArray, length: Int = packet.size): Message? {
        if (length < RX_HEADER_SIZE) return null
        val buf = ByteBuffer.wrap(packet, 0, length).order(ByteOrder.LITTLE_ENDIAN)
        val declared = buf.short.toInt() and 0xFFFF
        if (declared < RX_HEADER_SIZE || declared > length) return null
        val major = buf.get().toInt() and 0xFF
        val minor = buf.get().toInt() and 0xFF
        val type = buf.get().toInt() and 0xFF
        val payload = packet.copyOfRange(RX_HEADER_SIZE, declared)
        return Message(major, minor, type, payload)
    }
}

class Message(
    val major: Int,
    val minor: Int,
    val type: Int,
    val payload: ByteArray,
) {
    fun payloadBuffer(): ByteBuffer = ByteBuffer.wrap(payload).order(ByteOrder.LITTLE_ENDIAN)

    override fun toString() = "Message(v$major.$minor, type=$type, ${payload.size} bytes)"
}

/** Rumble and player-LED notification sent by the PC (type 2). */
data class Feedback(val largeMotor: Int, val smallMotor: Int, val ledNumber: Int) {
    companion object {
        fun from(message: Message): Feedback? {
            if (message.type != Wire.TYPE_FEEDBACK || message.payload.size < 3) return null
            val p = message.payload
            return Feedback(p[0].toInt() and 0xFF, p[1].toInt() and 0xFF, p[2].toInt() and 0xFF)
        }
    }
}
