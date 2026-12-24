package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.str
import io.github.pedropasinn.mobilepad.R
import android.annotation.SuppressLint
import android.bluetooth.BluetoothClass
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothHidDevice
import android.bluetooth.BluetoothHidDeviceAppQosSettings
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.content.Context
import android.util.Log
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import java.util.concurrent.Executors

/**
 * Phone as a Bluetooth HID device: no app needed on the host. What the host sees is
 * decided by the [HidProfile]: a generic gamepad + keyboard or a Switch Pro Controller over classic
 * Bluetooth, an Xbox or a PlayStation controller over Bluetooth LE ([BleHidServer]).
 * Callers must hold BLUETOOTH_CONNECT (Android 12+).
 */
@SuppressLint("MissingPermission")
class BluetoothGamepad(private val context: Context) {

    sealed interface State {
        data object Off : State
        data object Unsupported : State
        data object Registering : State
        /** Registered and waiting: pair from the host or connect to a paired host. */
        data object Ready : State
        data class Connecting(val name: String) : State
        data class Connected(val name: String) : State
        data class Failed(val reason: String) : State
    }

    private val manager = context.getSystemService(BluetoothManager::class.java)
    private val adapter get() = manager?.adapter
    private val executor = Executors.newSingleThreadExecutor()

    private var hid: BluetoothHidDevice? = null
    private var host: BluetoothDevice? = null

    /** Host currently connected, if any. */
    val connectedHost: BluetoothDevice? get() = host
    private val prefs = context.getSharedPreferences("bluetooth", Context.MODE_PRIVATE)

    /**
     * Name hosts see when pairing in the generic mode; blank: the phone's own name. Saved here,
     * so the keep-alive service uses it too. Applied at once while registered.
     */
    var customName: String
        get() = prefs.getString(KEY_CUSTOM_NAME, null) ?: ""
        set(value) {
            prefs.edit().putString(KEY_CUSTOM_NAME, value.trim()).apply()
            if (hid != null || ble != null) runCatching { applyName() }
        }

    /** The phone's own Bluetooth name, even while a profile or [customName] replaces it. */
    fun phoneName(): String? = prefs.getString(KEY_ORIGINAL_NAME, null) ?: runCatching { adapter?.name }.getOrNull()

    /** Changing it while registered re-registers with the new profile. */
    var profile: HidProfile = GenericGamepadProfile()
        set(value) {
            if (value.id == field.id) return
            val wasOn = hid != null || ble != null
            if (wasOn) stop()
            field = value
            if (wasOn) start()
        }

    private val _state = MutableStateFlow<State>(State.Off)
    val state: StateFlow<State> = _state

    private val _saved = MutableStateFlow(SavedHosts.decode(prefs.getString(KEY_SAVED, null) ?: ""))
    /** Devices this phone was already a controller for, the last one first. */
    val saved: StateFlow<List<SavedHost>> = _saved

    fun forget(host: SavedHost) = save(SavedHosts.forget(_saved.value, host))

    private fun save(hosts: List<SavedHost>) {
        _saved.value = hosts
        prefs.edit().putString(KEY_SAVED, SavedHosts.encode(hosts)).apply()
    }

    private fun remember(device: BluetoothDevice, name: String) = save(SavedHosts.remember(_saved.value, SavedHost(device.address, name, profile.id)))

    /** Asked for before Bluetooth was ready: connected as soon as it is. */
    private var wanted: SavedHost? = null

    private var ble: BleHidServer? = null

    private val _audioShared = MutableStateFlow(false)

    /**
     * The connected host also takes this phone's media audio (A2DP) or calls (HFP). The audio stream
     * shares the link with the gamepad reports, which then arrive late and in bursts: the app tells the
     * player to turn audio and calls off for this host in the phone's Bluetooth settings.
     */
    val audioShared: StateFlow<Boolean> = _audioShared

    private val backoff = ConnectBackoff()
    private val main = android.os.Handler(android.os.Looper.getMainLooper())

    val isSupported: Boolean get() = adapter != null

    /** The phone's Bluetooth itself, whatever this app does with it. */
    val isPhoneOn: Boolean get() = runCatching { adapter?.isEnabled }.getOrNull() == true

    fun start() {
        val adapter = adapter
        if (adapter == null) {
            _state.value = State.Unsupported
            return
        }
        if (!adapter.isEnabled) {
            _state.value = State.Failed(str(R.string.bt_off))
            return
        }
        if (hid != null || ble != null) return
        applyName()
        _state.value = State.Registering
        profile.ble?.let { startBle(it); return }
        val ok = adapter.getProfileProxy(context, object : BluetoothProfile.ServiceListener {
            override fun onServiceConnected(profile: Int, proxy: BluetoothProfile) {
                val device = proxy as BluetoothHidDevice
                hid = device
                val sdp = this@BluetoothGamepad.profile.sdp
                // Turned off, or into a Bluetooth LE controller, while Android was answering.
                if (sdp == null || ble != null) {
                    hid = null
                    adapter.closeProfileProxy(BluetoothProfile.HID_DEVICE, device)
                    return
                }
                device.registerApp(sdp, null, QOS, executor, callback)
            }

            override fun onServiceDisconnected(profile: Int) {
                hid = null
                host = null
                _state.value = State.Off
            }
        }, BluetoothProfile.HID_DEVICE)
        if (!ok) _state.value = State.Unsupported
    }

    private val callback = object : BluetoothHidDevice.Callback() {
        override fun onAppStatusChanged(pluggedDevice: BluetoothDevice?, registered: Boolean) {
            Log.i(TAG, "app registered=$registered plugged=${pluggedDevice?.address}")
            if (!registered) {
                host = null
                if (_state.value !is State.Off) _state.value = State.Failed(str(R.string.hid_rejected))
                return
            }
            _state.value = State.Ready
            if (connectWanted()) return
            // A host that was connected before reconnects by itself; otherwise try it, after a moment.
            pluggedDevice?.let(::connectSoon)
        }

        override fun onConnectionStateChanged(device: BluetoothDevice, state: Int) {
            val name = device.name ?: device.address
            Log.i(TAG, "connection $name -> $state")
            when (state) {
                BluetoothProfile.STATE_CONNECTING -> _state.value = State.Connecting(name)
                BluetoothProfile.STATE_CONNECTED -> {
                    host = device
                    backoff.reset()
                    profile.attach { id, data -> hid?.sendReport(device, id, data) ?: false }
                    wanted = null
                    remember(device, name)
                    _state.value = State.Connected(name)
                    checkAudio(device)
                }
                BluetoothProfile.STATE_DISCONNECTED -> if (host == null || host == device) {
                    host = null
                    _audioShared.value = false
                    profile.detach()
                    if (hid != null) _state.value = State.Ready
                }
            }
        }

        override fun onGetReport(device: BluetoothDevice, type: Byte, id: Byte, bufferSize: Int) {
            hid?.replyReport(device, type, id, profile.onGetReport(id.toInt() and 0xFF))
        }

        override fun onSetReport(device: BluetoothDevice, type: Byte, id: Byte, data: ByteArray) {
            profile.onOutputReport(id.toInt() and 0xFF, data)
            hid?.reportError(device, BluetoothHidDevice.ERROR_RSP_SUCCESS)
        }

        override fun onInterruptData(device: BluetoothDevice, reportId: Byte, data: ByteArray) {
            profile.onOutputReport(reportId.toInt() and 0xFF, data)
        }
    }

    // ---------------------------------------------------------------- Bluetooth LE controllers

    private fun startBle(identity: BleIdentity) {
        val server = BleHidServer(context, identity, bleEvents)
        ble = server
        // The name travels in the announcement, and a new one takes a moment to be in place.
        fun go(tries: Int) {
            if (ble !== server) return
            if (tries > 0 && profile.deviceName != null && adapter?.name != profile.deviceName) { main.postDelayed({ go(tries - 1) }, 200); return }
            if (!server.start()) _state.value = State.Unsupported
        }
        go(NAME_TRIES)
    }

    private val bleEvents = object : BleHidServer.Events {
        override fun onAdvertising() {
            if (host != null) return
            if (_state.value !is State.Connecting) _state.value = State.Ready
            connectWanted()
        }

        override fun onFailed(code: Int) { _state.value = State.Failed(str(R.string.hid_rejected)) }

        override fun onHost(device: BluetoothDevice, name: String?) {
            val shown = name ?: _saved.value.firstOrNull { it.address == device.address }?.name ?: device.address
            host = device
            wanted = null
            profile.attach { id, data -> ble?.send(id, data) ?: false }
            remember(device, shown)
            _state.value = State.Connected(shown)
        }

        override fun onHostGone(device: BluetoothDevice) {
            host = null
            profile.detach()
            if (ble != null) _state.value = State.Ready
        }

        override fun isKnown(device: BluetoothDevice) = _saved.value.any { it.address == device.address && it.profile == profile.id }
        override fun onRead(reportId: Int) = profile.onGetReport(reportId)
        override fun onWrite(reportId: Int, data: ByteArray) = profile.onOutputReport(reportId, data)
    }

    /** Connects to [target] now, or as soon as this is on; the caller has already set its [profile]. */
    fun connectTo(target: SavedHost) {
        wanted = target
        if (_state.value == State.Ready) connectWanted()
    }

    private fun connectWanted(): Boolean {
        val target = wanted ?: return false
        if (target.profile != profile.id) return false
        _state.value = State.Connecting(target.name)
        // A Bluetooth LE host opens the link by itself when it hears the controller; a classic one is called.
        if (ble == null) { wanted = null; adapter?.getRemoteDevice(target.address)?.let { hid?.connect(it) } }
        main.postDelayed({
            if (_state.value == State.Connecting(target.name)) { wanted = null; _state.value = State.Ready }
        }, CONNECT_MS)
        return true
    }

    /**
     * Some hosts only accept specific names (the Switch wants "Pro Controller"). The
     * phone's own name is saved first, so [restoreName] works even after a crash.
     */
    private fun applyName() {
        val adapter = adapter ?: return
        // The Switch only accepts its own name; otherwise the user's choice, if any.
        val wanted = profile.deviceName ?: customName.takeIf { it.isNotBlank() }
        if (wanted == null) {
            restoreName()
            return
        }
        if (!prefs.contains(KEY_ORIGINAL_NAME)) {
            prefs.edit().putString(KEY_ORIGINAL_NAME, adapter.name).apply()
        }
        if (adapter.name != wanted) adapter.setName(wanted)
    }

    /** Puts back the phone's Bluetooth name if a profile changed it. */
    fun restoreName() {
        val original = prefs.getString(KEY_ORIGINAL_NAME, null) ?: return
        adapter?.takeIf { it.name != original }?.setName(original)
        prefs.edit().remove(KEY_ORIGINAL_NAME).apply()
    }

    /**
     * Paired devices that can act as host: computers, phones/tablets and TVs
     * (earbuds, watches, speakers and other controllers are left out).
     */
    fun pairedHosts(): List<BluetoothDevice> = adapter?.bondedDevices.orEmpty().filter { device ->
        if (device.name?.contains("Switch", ignoreCase = true) == true) return@filter true
        val btClass = device.bluetoothClass ?: return@filter true
        canBeHost(btClass.majorDeviceClass, btClass.deviceClass)
    }

    fun connect(device: BluetoothDevice) {
        hid?.connect(device)
    }

    /**
     * Asks [device] to connect after a random moment, unless it connected meanwhile: the host usually
     * reconnects by itself, and both trying at once made hosts refuse and the link bounce.
     */
    private fun connectSoon(device: BluetoothDevice) {
        val wait = backoff.delayMs(android.os.SystemClock.elapsedRealtime()) ?: run {
            Log.i(TAG, "connect to ${device.address}: too many tries in a minute, waiting for the host")
            return
        }
        main.postDelayed({
            val busy = _state.value is State.Connecting || _state.value is State.Connected
            if (hid == null || busy) return@postDelayed
            backoff.tried(android.os.SystemClock.elapsedRealtime())
            hid?.connect(device)
        }, wait)
    }

    /** Sets [audioShared] from the A2DP and headset profiles: is [host] also an audio device of this phone? */
    private fun checkAudio(host: BluetoothDevice) {
        val adapter = adapter ?: return
        for (kind in intArrayOf(BluetoothProfile.A2DP, BluetoothProfile.HEADSET)) {
            adapter.getProfileProxy(context, object : BluetoothProfile.ServiceListener {
                override fun onServiceConnected(profile: Int, proxy: BluetoothProfile) {
                    val shared = runCatching { host in proxy.connectedDevices }.getOrDefault(false)
                    if (shared && this@BluetoothGamepad.host == host) _audioShared.value = true
                    adapter.closeProfileProxy(profile, proxy)
                }

                override fun onServiceDisconnected(profile: Int) {}
            }, kind)
        }
    }

    /** Drops the current host but stays registered (visible and reconnectable). */
    fun disconnectHost() {
        // A Bluetooth LE host comes back at once while it still hears the controller: that one goes silent.
        if (ble != null) stop() else host?.let { hid?.disconnect(it) }
    }

    fun send(state: ControllerState) {
        profile.onState(state)
    }

    fun sendMotion(sample: io.github.pedropasinn.mobilepad.motion.MotionSample?) {
        profile.onMotion(sample)
    }

    /** Keyboard keys (HID usage codes) and modifier bits; send an empty list to release. */
    fun sendKeys(modifiers: Int, keys: List<Int>) {
        if (host != null) profile.onKeys(modifiers, keys)
    }

    fun stop() {
        ble?.let { server ->
            ble = null
            main.removeCallbacksAndMessages(null)
            server.stop()
            host = null
            wanted = null
            profile.detach()
            restoreName()
            _state.value = State.Off
            return
        }
        val device = hid ?: return
        host?.let { device.disconnect(it) }
        device.unregisterApp()
        adapter?.closeProfileProxy(BluetoothProfile.HID_DEVICE, device)
        hid = null
        host = null
        _audioShared.value = false
        main.removeCallbacksAndMessages(null)
        profile.detach()
        restoreName()
        _state.value = State.Off
    }

    companion object {
        /**
         * Whether a paired device of this class may take a controller. MISC is what a Linux computer says
         * when nobody told it what it is (BlueZ without a chassis type): left out, that computer never
         * showed up in the list and could not be connected (23/12/2026).
         */
        internal fun canBeHost(major: Int, deviceClass: Int): Boolean = when (major) {
            BluetoothClass.Device.Major.COMPUTER, BluetoothClass.Device.Major.PHONE,
            BluetoothClass.Device.Major.MISC, BluetoothClass.Device.Major.UNCATEGORIZED -> true
            BluetoothClass.Device.Major.AUDIO_VIDEO -> deviceClass in TV_CLASSES
            else -> false
        }

        private const val KEY_ORIGINAL_NAME = "original_name"
        private const val KEY_CUSTOM_NAME = "custom_name"
        private const val KEY_SAVED = "saved_hosts"
        private const val NAME_TRIES = 10
        private const val CONNECT_MS = 20_000L
        private const val TAG = "BluetoothGamepad"

        private val TV_CLASSES = setOf(
            BluetoothClass.Device.AUDIO_VIDEO_VIDEO_DISPLAY_AND_LOUDSPEAKER,
            BluetoothClass.Device.AUDIO_VIDEO_VIDEO_MONITOR,
            BluetoothClass.Device.AUDIO_VIDEO_SET_TOP_BOX,
            BluetoothClass.Device.AUDIO_VIDEO_VCR,
            BluetoothClass.Device.AUDIO_VIDEO_VIDEO_GAMING_TOY,
        )


        // Same values as Remote Gamepad: best effort, ~11 ms latency.
        private val QOS = BluetoothHidDeviceAppQosSettings(
            BluetoothHidDeviceAppQosSettings.SERVICE_BEST_EFFORT, 800, 9, 0, 11250,
            BluetoothHidDeviceAppQosSettings.MAX,
        )
    }
}
