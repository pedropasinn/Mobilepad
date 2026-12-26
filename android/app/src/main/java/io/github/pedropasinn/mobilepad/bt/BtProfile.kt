package io.github.pedropasinn.mobilepad.bt

/** Available direct Bluetooth profiles, in picker order. IDs also live in preferences and SavedHosts.
 * A registered profile describes what we can send, not which hosts have been verified.
 */
internal enum class BtProfile(val id: String, val transport: Transport) {
    GENERIC(GenericGamepadProfile.ID, Transport.CLASSIC),
    XBOX(XboxProfile.ID, Transport.LE),
    DUALSENSE(DualSenseProfile.ID, Transport.LE),
    SWITCH_PRO(SwitchProProfile.ID, Transport.CLASSIC);

    enum class Transport { CLASSIC, LE }

    /** Keep mutable link state out of the catalogue. An active instance belongs to BluetoothGamepad. */
    fun create(address: ByteArray): HidProfile = when (this) {
        GENERIC -> GenericGamepadProfile()
        XBOX -> XboxProfile()
        DUALSENSE -> DualSenseProfile(address)
        SWITCH_PRO -> SwitchProProfile(address)
    }

    companion object {
        fun fromId(id: String): BtProfile = entries.firstOrNull { it.id == id } ?: GENERIC
    }
}
