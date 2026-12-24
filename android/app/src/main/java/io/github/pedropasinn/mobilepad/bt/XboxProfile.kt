package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Feedback
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Xbox Wireless Controller (Series X|S, model 1914) over Bluetooth LE: what a PC, phone or TV sees when
 * the real one is paired. The Xbox console itself has no Bluetooth for controllers.
 */
class XboxProfile : HidProfile {
    override val id = ID
    override val sdp = null
    override val deviceName = "Xbox Wireless Controller"
    override val ble = BleIdentity(
        "Microsoft", "Xbox Wireless Controller", 0x045E, 0x0B13, 0x0509, DESCRIPTOR,
        listOf(BleReport(REPORT_INPUT, BleReport.Kind.INPUT), BleReport(REPORT_RUMBLE, BleReport.Kind.OUTPUT)),
    )
    override var onFeedback: ((Feedback) -> Unit)? = null

    @Volatile private var link: HidLink? = null
    @Volatile private var last = ControllerState.NEUTRAL
    private val sender = PacedSender({ INTERVAL_MS }) { link?.send(REPORT_INPUT, report(it)) ?: false }

    override fun attach(link: HidLink) {
        this.link = link
        sender.reset()
        sender.offer(last)
    }

    override fun detach() {
        link = null
        onFeedback?.invoke(Feedback(0, 0, 255))
    }

    override fun onState(state: ControllerState) {
        if (state == last) return
        last = state
        if (link != null) sender.offer(state)
    }

    override fun onGetReport(reportId: Int): ByteArray = if (reportId == REPORT_INPUT) report(last) else ByteArray(8)

    /** Which motors, then their strength 0..100: both triggers, strong, weak; then how long. */
    override fun onOutputReport(reportId: Int, data: ByteArray) {
        if (reportId != REPORT_RUMBLE || data.size < 5) return
        fun motor(bit: Int, at: Int) = if (data[0].toInt() and bit != 0) (data[at].toInt() and 0xFF).coerceAtMost(100) * 255 / 100 else 0
        val strong = maxOf(motor(0x02, 3), motor(0x08, 1), motor(0x04, 2))
        val duration = data.getOrNull(5)?.toInt() ?: 1
        onFeedback?.invoke(if (duration == 0) Feedback(0, 0, 255) else Feedback(strong, motor(0x01, 4), 255))
    }

    companion object {
        const val ID = "xbox"
        private const val REPORT_INPUT = 1
        private const val REPORT_RUMBLE = 3
        internal const val INTERVAL_MS = 12

        private val SLOTS = mapOf(
            Buttons.A to 0, Buttons.B to 1, Buttons.X to 3, Buttons.Y to 4,
            Buttons.LEFT_SHOULDER to 6, Buttons.RIGHT_SHOULDER to 7,
            Buttons.BACK to 10, Buttons.START to 11, Buttons.GUIDE to 12,
            Buttons.LEFT_THUMB to 13, Buttons.RIGHT_THUMB to 14,
        )

        /** 16 bytes: sticks 0..65535 (down is more), triggers 0..1023, hat 1..8 (0 = released), buttons, Share. */
        internal fun report(s: ControllerState): ByteArray {
            var buttons = 0
            for ((mask, slot) in SLOTS) if (s.isPressed(mask)) buttons = buttons or (1 shl slot)
            return ByteBuffer.allocate(16).order(ByteOrder.LITTLE_ENDIAN)
                .putShort((s.leftX + 32768).toShort()).putShort((32767 - s.leftY).toShort())
                .putShort((s.rightX + 32768).toShort()).putShort((32767 - s.rightY).toShort())
                .putShort((s.leftTrigger * 1023 / 255).toShort()).putShort((s.rightTrigger * 1023 / 255).toShort())
                .put(((HidDescriptor.hat(s) + 1) % 9).toByte())
                .putShort(buttons.toShort())
                .put(0)
                .array()
        }

        /** Report descriptor of the real controller. */
        val DESCRIPTOR = hex(
            """
            05 01 09 05 a1 01 85 01 09 01 a1 00 09 30 09 31 15 00 27 ff ff 00 00 95 02 75 10 81 02 c0 09 01
            a1 00 09 32 09 35 15 00 27 ff ff 00 00 95 02 75 10 81 02 c0 05 02 09 c5 15 00 26 ff 03 95 01 75
            0a 81 02 15 00 25 00 75 06 95 01 81 03 05 02 09 c4 15 00 26 ff 03 95 01 75 0a 81 02 15 00 25 00
            75 06 95 01 81 03 05 01 09 39 15 01 25 08 35 00 46 3b 01 66 14 00 75 04 95 01 81 42 75 04 95 01
            15 00 25 00 35 00 45 00 65 00 81 03 05 09 19 01 29 0f 15 00 25 01 75 01 95 0f 81 02 15 00 25 00
            75 01 95 01 81 03 05 0c 0a b2 00 15 00 25 01 95 01 75 01 81 02 15 00 25 00 75 07 95 01 81 03 05
            0f 09 21 85 03 a1 02 09 97 15 00 25 01 75 04 95 01 91 02 15 00 25 00 75 04 95 01 91 03 09 70 15
            00 25 64 75 08 95 04 91 02 09 50 66 01 10 55 0e 15 00 26 ff 00 75 08 95 01 91 02 09 a7 15 00 26
            ff 00 75 08 95 01 91 02 65 00 55 00 09 7c 15 00 26 ff 00 75 08 95 01 91 02 c0 c0
            """,
        )
    }
}
