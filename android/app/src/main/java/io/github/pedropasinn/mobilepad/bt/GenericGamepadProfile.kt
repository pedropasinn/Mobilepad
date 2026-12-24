package io.github.pedropasinn.mobilepad.bt

import android.bluetooth.BluetoothHidDevice
import android.bluetooth.BluetoothHidDeviceAppSdpSettings
import io.github.pedropasinn.mobilepad.protocol.ControllerState

/**
 * Standard HID gamepad + keyboard: PCs, Macs, Linux, Android phones/tablets and
 * Android/Google TV use it without extra software.
 */
class GenericGamepadProfile : HidProfile {
    override val id = ID

    override val sdp = BluetoothHidDeviceAppSdpSettings(
        "Mobilepad",
        "Gamepad Android",
        "Mobilepad",
        (BluetoothHidDevice.SUBCLASS1_KEYBOARD.toInt() or BluetoothHidDevice.SUBCLASS2_GAMEPAD.toInt()).toByte(),
        HidDescriptor.DESCRIPTOR,
    )

    @Volatile private var link: HidLink? = null
    @Volatile private var lastReport: ByteArray? = null

    /** Most of the gap comes from the Lab analog test: 250 states/s gave P95 ~200 ms unpaced, ~57 at 8 ms, ~35 at 12-20 ms. */
    private val sender = PacedSender({ minIntervalMs }) { state ->
        link?.send(HidDescriptor.GAMEPAD_REPORT_ID, HidDescriptor.gamepadReport(state)) ?: false
    }

    /** The gap between reports in use now. */
    val intervalMs: Int get() = sender.intervalMs

    override fun attach(link: HidLink) {
        this.link = link
        lastReport = null
        sender.reset()
    }

    override fun detach() {
        link = null
    }

    override fun onState(state: ControllerState) {
        if (link == null) return
        val report = HidDescriptor.gamepadReport(state)
        if (report.contentEquals(lastReport)) return
        lastReport = report
        sender.offer(state)
    }

    override fun onKeys(modifiers: Int, keys: List<Int>) {
        link?.send(HidDescriptor.KEYBOARD_REPORT_ID, HidDescriptor.keyboardReport(modifiers, keys))
    }

    override fun onGetReport(reportId: Int): ByteArray = when (reportId) {
        HidDescriptor.KEYBOARD_REPORT_ID -> HidDescriptor.keyboardReport(0, emptyList())
        else -> lastReport ?: HidDescriptor.gamepadReport(ControllerState.NEUTRAL)
    }

    companion object {
        const val ID = "generic"

        /** Minimum gap between gamepad reports (0 = no pacing). Lab knob: `--ei btIntervalMs N`. */
        @Volatile var minIntervalMs = 12
    }
}
