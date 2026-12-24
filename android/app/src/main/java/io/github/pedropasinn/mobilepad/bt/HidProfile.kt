package io.github.pedropasinn.mobilepad.bt

import android.bluetooth.BluetoothHidDeviceAppSdpSettings
import io.github.pedropasinn.mobilepad.protocol.ControllerState

/** Sends one input report (without the report id byte) to the connected host. */
fun interface HidLink {
    fun send(reportId: Int, data: ByteArray): Boolean
}

/** What the phone pretends to be over Bluetooth HID. */
interface HidProfile {
    val id: String

    /** Classic Bluetooth record; null when the controller is a Bluetooth LE one ([ble]). */
    val sdp: BluetoothHidDeviceAppSdpSettings?

    /** Bluetooth LE identity: unlike the classic record it names a maker and a product. */
    val ble: BleIdentity? get() = null

    /** Bluetooth name to advertise while this profile is active; null keeps the phone's name. */
    val deviceName: String? get() = null

    /** A host connected: [link] is valid until [detach]. */
    fun attach(link: HidLink)
    fun detach()

    fun onState(state: ControllerState)
    fun onKeys(modifiers: Int, keys: List<Int>) {}

    /** Latest motion sample for profiles with an IMU; null when gyro passthrough stops. */
    fun onMotion(sample: io.github.pedropasinn.mobilepad.motion.MotionSample?) {}

    /** Answer to a GET_REPORT on the control channel. */
    fun onGetReport(reportId: Int): ByteArray

    /** Where rumble and the player number go, for profiles that receive them. */
    var onFeedback: ((io.github.pedropasinn.mobilepad.protocol.Feedback) -> Unit)?
        get() = null
        set(_) {}

    /** Output report from the host (interrupt channel or SET_REPORT). */
    fun onOutputReport(reportId: Int, data: ByteArray) {}
}

/** A Bluetooth LE controller (HID over GATT) as hosts identify it. [reports]: the ones a host can reach. */
class BleIdentity(
    val manufacturer: String,
    val model: String,
    val vendorId: Int,
    val productId: Int,
    val version: Int,
    val descriptor: ByteArray,
    val reports: List<BleReport>,
)

class BleReport(val id: Int, val kind: Kind) {
    enum class Kind(val code: Int) { INPUT(1), OUTPUT(2), FEATURE(3) }
}

internal fun hex(text: String): ByteArray = text.split(' ', '\n').filter { it.isNotBlank() }.map { it.toInt(16).toByte() }.toByteArray()
