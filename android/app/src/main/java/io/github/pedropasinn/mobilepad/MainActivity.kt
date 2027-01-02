package io.github.pedropasinn.mobilepad

import android.Manifest
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.content.BroadcastReceiver
import android.content.Context
import android.content.pm.ActivityInfo
import android.content.IntentFilter
import androidx.core.content.ContextCompat
import androidx.core.content.IntentCompat
import android.content.Intent
import android.content.pm.PackageManager
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.WindowManager
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import io.github.pedropasinn.mobilepad.bt.BluetoothGamepad
import io.github.pedropasinn.mobilepad.bt.BtProfile
import io.github.pedropasinn.mobilepad.bt.SavedHost
import io.github.pedropasinn.mobilepad.bt.SwitchProProfile
import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.input.LatencyTest
import io.github.pedropasinn.mobilepad.lab.LabAppInfo
import io.github.pedropasinn.mobilepad.lab.LabHost
import io.github.pedropasinn.mobilepad.lab.LabParams
import io.github.pedropasinn.mobilepad.lab.LabRunner
import io.github.pedropasinn.mobilepad.macro.MacroConfig
import io.github.pedropasinn.mobilepad.macro.MacroEngine
import io.github.pedropasinn.mobilepad.input.PhysicalGamepad
import io.github.pedropasinn.mobilepad.motion.AxisPreset
import io.github.pedropasinn.mobilepad.motion.MotionController
import io.github.pedropasinn.mobilepad.motion.MotionSettings
import io.github.pedropasinn.mobilepad.net.ConnectTarget
import io.github.pedropasinn.mobilepad.net.ConnectionStatus
import io.github.pedropasinn.mobilepad.net.WifiConnection
import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.Feedback
import io.github.pedropasinn.mobilepad.protocol.Wire
import io.github.pedropasinn.mobilepad.screen.ShizukuScreen
import io.github.pedropasinn.mobilepad.ui.BluetoothPanel
import io.github.pedropasinn.mobilepad.ui.HomeScreen
import io.github.pedropasinn.mobilepad.ui.StatusKind
import io.github.pedropasinn.mobilepad.ui.ControllerScreen
import io.github.pedropasinn.mobilepad.ui.MacroEditorScreen
import io.github.pedropasinn.mobilepad.ui.editor.MacroHomeScreen
import io.github.pedropasinn.mobilepad.protocol.ControllerState

class MainActivity : ComponentActivity() {
    private val input = GamepadInput()
    private val physical = PhysicalGamepad(input)
    private lateinit var prefs: Prefs
    private lateinit var connection: WifiConnection
    private lateinit var shizuku: ShizukuScreen
    private lateinit var bluetooth: BluetoothGamepad
    private lateinit var macros: MacroEngine
    private lateinit var motion: MotionController

    private var showPad by mutableStateOf(false)
    /** A layout preset asked for over ADB (`--es preset NINTENDO_SWITCH`), applied once the screen size is known. */
    private val presetRequests = kotlinx.coroutines.channels.Channel<String>(kotlinx.coroutines.channels.Channel.UNLIMITED)
    /** Programs the connected PC offers to start (empty: none, or not a Mobilepad companion). */
    private var pcLaunchers by mutableStateOf<List<io.github.pedropasinn.mobilepad.net.PcLauncher>>(emptyList())
    private var rumbleOn by mutableStateOf(true)
    private var orientation by mutableStateOf(ScreenOrientation.LANDSCAPE)
    private var theme by mutableStateOf(io.github.pedropasinn.mobilepad.ui.AppTheme.DARK)
    private var skin by mutableStateOf(io.github.pedropasinn.mobilepad.ui.SkinId.VIOLET)
    private var deltaSkinId by mutableStateOf("")
    private var previewSkinId by mutableStateOf<String?>(null)
    private var remap by mutableStateOf<Map<Int, Int>>(emptyMap())
    private var layoutLand by mutableStateOf(io.github.pedropasinn.mobilepad.ui.PadLayout())
    private var layoutPort by mutableStateOf(io.github.pedropasinn.mobilepad.ui.PadLayout())
    private var editLayout by mutableStateOf(false)
    private var altLand by mutableStateOf(io.github.pedropasinn.mobilepad.ui.PadLayout())
    private var altPort by mutableStateOf(io.github.pedropasinn.mobilepad.ui.PadLayout())
    /** Bumped when the Bluetooth name changes, so the panel reads it again. */
    private var btNameTick by mutableStateOf(0)
    private var profiles by mutableStateOf<List<GameProfile>>(emptyList())
    private var activeProfile by mutableStateOf("")
    private var buttonNames by mutableStateOf(io.github.pedropasinn.mobilepad.ui.ButtonNames.AUTO)
    /** The editor was opened from the Controller page: Done goes back there. */
    private var editFromHome = false
    private val skinLibrary by lazy { io.github.pedropasinn.mobilepad.skin.DeltaSkinLibrary(filesDir) }
    private var language by mutableStateOf("")
    private var homeSection by mutableStateOf(io.github.pedropasinn.mobilepad.ui.Section.CONNECT)
    /** The player went back to the home screen with the link up: a reconnection must not take them out of it. */
    private var stayHome = false
    /** Name of the computer a tap on Play is trying now; null: no attempt under way. */
    private var trying by mutableStateOf<String?>(null)
    private var playJob: Job? = null
    /** Why the last attempt failed, shown on the Play page. */
    private var playError by mutableStateOf("")
    private var playTargets by mutableStateOf(emptyList<io.github.pedropasinn.mobilepad.net.PlayTarget>())
    /** The next Bluetooth failure answers a tap: at start-up it is not worth a message. */
    private var bluetoothAsked = false
    private var phoneBluetoothOn by mutableStateOf(false)
    /** The setup guide over the home screen, and where it starts; null: closed. */
    private var guide by mutableStateOf<io.github.pedropasinn.mobilepad.ui.GuideStart?>(null)
    /** Entry of the Connect page the guide asked to unfold. */
    private var connectCard by mutableStateOf<String?>(null)
    private var autoPlay by mutableStateOf(false)
    private var awayLimit by mutableStateOf(AwayLimit.DEFAULT)
    private var showMacros by mutableStateOf(false)
    private var showJson by mutableStateOf(false)
    private var foundHosts by mutableStateOf(emptyList<io.github.pedropasinn.mobilepad.net.FoundHost>())
    private var searching by mutableStateOf(false)
    /** Computers connected to before over Wi-Fi, most recent first. */
    private var knownHosts by mutableStateOf(emptyList<io.github.pedropasinn.mobilepad.net.FoundHost>())
    private var macroConfig by mutableStateOf(MacroConfig.EMPTY)
    private var shizukuState by mutableStateOf(ShizukuScreen.Availability.NOT_RUNNING)
    private var playerLed by mutableStateOf(0)
    private var switchPlayer by mutableStateOf(0)
    private var bluetoothMode by mutableStateOf(BtProfile.GENERIC)
    private var switchJobs: List<Job> = emptyList()

    private val skinFiles = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNotEmpty()) lifecycleScope.launch {
            val result = skinLibrary.import(contentResolver, uris)
            toast(str(R.string.skin_imported, result.added) +
                if (result.skipped > 0) " · " + str(R.string.skin_skipped, result.skipped) else "")
            // A single new skin opens in a preview, from which it can be put to use.
            if (result.added == 1 && uris.size == 1) skinLibrary.skins.value.maxByOrNull { it.dir.lastModified() }?.let {
                previewSkinId = it.dir.name
            }
        }
    }

    private val setupExport = registerForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        if (uri != null) lifecycleScope.launch {
            val text = prefs.exportSetup()
            val ok = withContext(Dispatchers.IO) {
                runCatching { contentResolver.openOutputStream(uri, "wt")!!.use { it.write(text.toByteArray()) } }.isSuccess
            }
            toast(str(if (ok) R.string.setup_exported else R.string.setup_export_failed))
        }
    }

    private val setupImport = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) lifecycleScope.launch {
            val text = withContext(Dispatchers.IO) {
                runCatching {
                    contentResolver.openInputStream(uri)!!.bufferedReader().use { r ->
                        // One more than allowed is enough for the file to be refused.
                        val out = StringBuilder(); val part = CharArray(8192)
                        while (out.length <= SetupFile.MAX_CHARS) { val n = r.read(part); if (n < 0) break; out.append(part, 0, n) }
                        out.toString()
                    }
                }.getOrNull()
            }
            if (text != null && prefs.importSetup(text)) {
                useImportedSetup()
                toast(str(R.string.setup_imported))
            } else toast(str(R.string.setup_invalid))
        }
    }

    private val scanner = registerForActivityResult(ScanContract()) { result ->
        result.contents?.let(::connectTo)
    }

    private val notificationPermission =
        registerForActivityResult(ActivityResultContracts.RequestPermission()) { granted -> if (granted) LinkService.refresh() }

    private val bluetoothPermissions =
        registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { granted ->
            // Notifications are optional: only the Bluetooth permissions are required.
            if (hasBluetoothPermission()) { if (bluetoothForPad) startBluetooth() else switchPhoneBluetooth(true) }
            else toast(str(R.string.bt_perm_needed))
        }

    /**
     * Switch pairing: the console gives up if the "just works" request is not confirmed
     * within a few seconds, so in Switch mode it is confirmed at once through Shizuku.
     */
    private val pairingReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (intent.action == BluetoothAdapter.ACTION_STATE_CHANGED) {
                val now = intent.getIntExtra(BluetoothAdapter.EXTRA_STATE, 0)
                phoneBluetoothOn = now == BluetoothAdapter.STATE_ON
                // Turned on, here or outside the app: the page kept saying it was off.
                if (phoneBluetoothOn && prefs.bluetoothEnabled && hasBluetoothPermission()) bluetooth.start()
                if (now == BluetoothAdapter.STATE_TURNING_OFF) disableBluetooth()
                return
            }
            // Any pairing change: the list of hosts on the Bluetooth page is read again.
            if (intent.action == BluetoothDevice.ACTION_BOND_STATE_CHANGED) btNameTick++
            if (bluetoothMode != BtProfile.SWITCH_PRO) return
            val device = IntentCompat.getParcelableExtra(intent, BluetoothDevice.EXTRA_DEVICE, BluetoothDevice::class.java)
                ?: return
            val bondState = intent.getIntExtra(BluetoothDevice.EXTRA_BOND_STATE, -1)
            val starting = intent.action == BluetoothDevice.ACTION_PAIRING_REQUEST || bondState == BluetoothDevice.BOND_BONDING
            val name = runCatching { device.name }.getOrNull().orEmpty()
            // The console calls before Android knows its name.
            if (name.isNotEmpty() && !(name.contains("Switch", true) || name.contains("Nintendo", true))) return
            if (intent.action == ACTION_ENCRYPTION_CHANGE) {
                // Pairing accepted: Android says "bonded" only seconds later, after the console gave up.
                if (intent.getBooleanExtra(EXTRA_ENCRYPTION_ENABLED, false)) openSwitchChannels(device)
                return
            }
            if (bondState == BluetoothDevice.BOND_BONDED) {
                // A real controller opens the HID channels itself right after pairing;
                // the console closes the link if nothing arrives.
                android.util.Log.i("MainActivity", "paired with ${device.address}, connecting HID")
                bluetooth.connect(device)
                return
            }
            if (!starting) return
            if (shizukuState != ShizukuScreen.Availability.READY) {
                if (intent.action == BluetoothDevice.ACTION_PAIRING_REQUEST) toast(str(R.string.confirm_pair))
                return
            }
            lifecycleScope.launch {
                // The request may not be ready yet when bonding starts: retry briefly.
                repeat(10) {
                    if (shizuku.confirmPairing(device.address)) {
                        // Android announces BOND_BONDED seconds later, after its own service
                        // discovery; the console drops the link long before. Open the HID
                        // channels right away, as a real controller would.
                        openSwitchChannels(device)
                        return@launch
                    }
                    delay(150)
                }
            }
        }
    }

    private var switchChannels: Job? = null

    /** Opens the controller channels at once, as a real Pro Controller does after pairing. */
    private fun openSwitchChannels(device: BluetoothDevice) {
        if (switchChannels?.isActive == true) return
        switchChannels = lifecycleScope.launch {
            repeat(5) { attempt ->
                delay(if (attempt == 0) 60L else 250L)
                if (bluetooth.state.value is BluetoothGamepad.State.Connected) return@launch
                android.util.Log.i("MainActivity", "paired ${device.address}, connecting HID (#$attempt)")
                bluetooth.connect(device)
            }
        }
    }

    /** Bluetooth was asked for to play, not just switched on in the settings. */
    private var bluetoothForPad = false

    /** Android's own question "turn Bluetooth on?": an app cannot do it without asking. */
    private val turnOnBluetooth =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
            if (result.resultCode == RESULT_OK) { if (bluetoothForPad) enableBluetooth() }
            else if (!bluetooth.isPhoneOn) { prefs.bluetoothEnabled = false; toast(str(R.string.bt_off)) }
        }

    private val turnOffBluetooth =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { }

    private val discoverable =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = Prefs(this)
        knownHosts = io.github.pedropasinn.mobilepad.net.KnownHosts.decode(prefs.knownHosts)
        connection = WifiConnection(prefs.deviceId)
        shizuku = ShizukuScreen(this)
        bluetooth = (application as MobilepadApp).bluetooth
        useBluetoothProfile(prefs.bluetoothProfile)
        phoneBluetoothOn = bluetooth.isPhoneOn
        (application as MobilepadApp).links = links
        macros = MacroEngine(lifecycleScope)
        macros.openedByTouch = { input.touchHeld() }
        applyMacros(
            runCatching { MacroConfig.parse(prefs.macroJson) }.getOrElse {
                toast(str(R.string.macro_invalid, it.message ?: ""))
                MacroConfig.EMPTY
            },
            save = false,
        )

        motion = MotionController(this, input, MotionSettings.parse(prefs.motionJson), { prefs.motionJson = it.toJson() }, controllerAddress())
        connection.motionPreview = motion::preview
        // Gyro passthrough: type 17 to the Switch sysmodule, IMU fields of the Bluetooth Pro Controller.
        motion.onSample = { sample ->
            sample?.let {
                // The axis preset only concerns the Switch sysmodule (the Bluetooth Pro Controller
                // and DSU have their own conversions).
                val s = motion.settings.value
                connection.sendMotion(if (s.axes == AxisPreset.CAPPY) it.flippedAccelXY() else it.scaledGyro(s.kartGain))
            }
            if (!companionTakesInput()) bluetooth.sendMotion(sample)
        }

        // The screen stays on only on the controller; elsewhere the phone locks as usual.
        readSetup()
        lifecycleScope.launch { skinLibrary.load() }
        language = prefs.language
        lifecycleScope.launch {
            snapshotFlow { showPad to orientation }.collect { (pad, chosen) ->
                if (pad) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                requestedOrientation = if (pad) chosen.android else ActivityInfo.SCREEN_ORIENTATION_FULL_USER
            }
        }
        hideSystemBars()
        // First launch (and the first one after an update that brings the guide): the introduction,
        // unless the app was started by automation (screenshots, lab and latency runs).
        if (!prefs.onboardingDone && !startedByAutomation(intent)) guide = io.github.pedropasinn.mobilepad.ui.GuideStart.WELCOME

        // touch + controller -> macro engine -> PC
        // While editing macros the controller is used for recording combos: nothing reaches the PC.
        lifecycleScope.launch {
            input.states.collect { macros.onInput(if (showMacros) ControllerState.NEUTRAL else it) }
        }
        lifecycleScope.launch {
            macros.outputs.collect { state ->
                connection.send(state)
                if (!companionTakesInput()) bluetooth.send(state)
                motion.onPadState(state)
            }
        }
        lifecycleScope.launch {
            macros.keyboard.collect { keys ->
                connection.sendKeys(keys)
                if (!companionTakesInput()) bluetooth.sendKeys(keys.modifiers, keys.keys)
            }
        }
        lifecycleScope.launch {
            bluetooth.state.collect { state ->
                if (state is BluetoothGamepad.State.Connected) closeGuide()
                if (state is BluetoothGamepad.State.Connected && !stayHome) showPad = true
                if (state is BluetoothGamepad.State.Failed && bluetoothAsked) toast("Bluetooth: ${state.reason}")
            }
        }
        lifecycleScope.launch {
            bluetooth.audioShared.collect { shared -> if (shared) toast(str(R.string.bt_audio_shared)) }
        }
        // One phone, one controller: connected to the companion (cable or Wi-Fi) it stops playing
        // over Bluetooth too, or the same PC would see two controllers moving together (13/12/2026).
        lifecycleScope.launch {
            kotlinx.coroutines.flow.combine(connection.status, bluetooth.state) { c, b ->
                c is ConnectionStatus.Connected && b is BluetoothGamepad.State.Connected
            }.collect { both ->
                if (!both) return@collect
                bluetooth.send(ControllerState.NEUTRAL)
                bluetooth.sendKeys(0, emptyList())
                toast(str(R.string.bt_paused_companion))
            }
        }
        lifecycleScope.launch {
            kotlinx.coroutines.flow.combine(connection.status, bluetooth.state) { c, b ->
                when {
                    !LinkService.isUp(c, b) -> null
                    c is ConnectionStatus.Connected -> str(R.string.connected_to, nameOf(c))
                    c is ConnectionStatus.Connecting && c.attempt > 0 -> str(R.string.connecting_to, c.target)
                    b is BluetoothGamepad.State.Connected -> str(R.string.connected_to, b.name)
                    else -> str(R.string.bt_active)
                }
            }.collectLatest {
                // A link that drops shows as failed for an instant before it starts reconnecting. Ended in
                // that instant, the service could not start again with the app in the background.
                if (it == null && connection.status.value is ConnectionStatus.Failed) delay(SERVICE_LINGER_MS)
                LinkService.show(this@MainActivity, it)
                (application as MobilepadApp).away.check()
                if (it != null) askNotifications()
            }
        }
        lifecycleScope.launch { connection.feedback.collect(::onFeedback) }
        lifecycleScope.launch {
            connection.status.collect { status ->
                if (status is ConnectionStatus.Connected) wifiLock.acquire() else if (wifiLock.isHeld) wifiLock.release()
                if (status is ConnectionStatus.Connected) {
                    playError = ""
                    // The guide ends with the controller in hand.
                    closeGuide()
                    if (!stayHome) showPad = true
                }
                if (status is ConnectionStatus.Connected && status.target != "USB") rememberHost(status.host)
                // What the PC can start for us; a host that does not know the request ignores it.
                if (status is ConnectionStatus.Connected) connection.sendControl(Wire.TYPE_LAUNCH_LIST_REQUEST, ByteArray(0))
                else pcLaunchers = emptyList()
                // The second screen comes from the same PC as the controller's link.
                (status as? ConnectionStatus.Connected)?.let {
                    io.github.pedropasinn.mobilepad.auxscreen.AuxScreenClient.host =
                        if (it.target == "USB") "127.0.0.1" else it.host.ifEmpty { it.target.substringBeforeLast(':') }
                }
                // Stick moves reach the PC as soon as the screen samples them (not once per frame).
                io.github.pedropasinn.mobilepad.ui.TouchDispatch.unbuffered = status is ConnectionStatus.Connected
                if (status is ConnectionStatus.Failed) {
                    // The Play page says it where the button is; elsewhere it takes a message.
                    playError = status.reason
                    if (trying == null && (showPad || homeSection != io.github.pedropasinn.mobilepad.ui.Section.CONNECT)) toast(status.reason)
                }
            }
        }
        ContextCompat.registerReceiver(
            this,
            pairingReceiver,
            IntentFilter().apply {
                addAction(BluetoothDevice.ACTION_BOND_STATE_CHANGED)
                addAction(BluetoothDevice.ACTION_PAIRING_REQUEST)
                addAction(BluetoothAdapter.ACTION_STATE_CHANGED)
                addAction(ACTION_ENCRYPTION_CHANGE)
            },
            ContextCompat.RECEIVER_EXPORTED,
        )
        lifecycleScope.launch {
            connection.hostMessages.collect { m ->
                when (m.type) {
                    Wire.TYPE_LAUNCH_LIST -> pcLaunchers = io.github.pedropasinn.mobilepad.net.PcLauncher.parseList(m.payload)
                    Wire.TYPE_LAUNCH_RESULT -> if (m.payload.firstOrNull() != 1.toByte()) {
                        val id = String(m.payload, 1, (m.payload.size - 1).coerceAtLeast(0), Charsets.UTF_8)
                        toast(str(R.string.pc_launch_failed, pcLaunchers.firstOrNull { it.id == id }?.name ?: id))
                    }
                    Wire.TYPE_HOST_NAME -> rememberName(String(m.payload, Charsets.UTF_8).trim())
                    // A game launcher on the PC picks the layout that suits what it is opening.
                    Wire.TYPE_LAYOUT -> presetRequests.trySend(String(m.payload, Charsets.UTF_8).trim())
                }
            }
        }
        if (prefs.bluetoothEnabled && hasBluetoothPermission()) enableBluetooth()
        if (savedInstanceState == null) playByCable(intent)
        if (BuildConfig.DEBUG) applyTestExtras()
        watchForComputers(autoPlay = prefs.autoPlay && savedInstanceState == null && !startedByAutomation(intent))
        startLatencyTest(intent)
        LabRunner.busyElsewhere = { LatencyTest.running }
        // A lab run keeps the screen on (leaving the foreground stops it).
        lifecycleScope.launch {
            LabRunner.active.collect { active ->
                if (active) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                else if (!showPad) window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            }
        }
        if (savedInstanceState == null) startLab(intent)

        setContent {
            val presetScreen = io.github.pedropasinn.mobilepad.ui.rememberPresetScreen()
            val presetScreenNow by androidx.compose.runtime.rememberUpdatedState(presetScreen)
            // A queue, not a state: every request is applied, in order, even two in a row.
            androidx.compose.runtime.LaunchedEffect(Unit) {
                for (wanted in presetRequests) {
                    val preset = io.github.pedropasinn.mobilepad.ui.LayoutPreset.entries.firstOrNull { it.name.equals(wanted, ignoreCase = true) } ?: continue
                    val sc = presetScreenNow
                    // What the user changed in a preset is theirs: a request for the preset already in
                    // use changes nothing, one for the other layout switches to it, and a preset that
                    // was edited before comes back as it was left.
                    fun layout(p: io.github.pedropasinn.mobilepad.ui.LayoutPreset, portrait: Boolean) =
                        prefs.editedPreset(p.name, portrait)?.let { if (p.hasScreen) it.withScreenSlot() else it }
                            ?: if (portrait) p.build(sc.portW, sc.portH, true) else p.build(sc.landW, sc.landH, false)
                    val how = when (preset.name) {
                        prefs.presetName -> "kept"
                        prefs.altPresetName -> { swapLayouts(); "switched to" }
                        else -> {
                            layoutLand = layout(preset, false); prefs.layoutLandscape = layoutLand
                            layoutPort = layout(preset, true); prefs.layoutPortrait = layoutPort
                            prefs.presetName = preset.name
                            "applied"
                        }
                    }
                    // A race layout brings the layout its MENUS button switches to.
                    preset.menus?.takeIf { it.name != prefs.altPresetName }?.let { menus ->
                        altLand = layout(menus, false); prefs.altLandscape = altLand
                        altPort = layout(menus, true); prefs.altPortrait = altPort
                        prefs.altPresetName = menus.name
                    }
                    android.util.Log.i("MobilepadPreset", "$how ${preset.name}")
                }
            }
            io.github.pedropasinn.mobilepad.ui.MobilepadTheme(theme) {
                // A new language rebuilds the screens, so every text is read again.
                androidx.compose.foundation.layout.Box(androidx.compose.ui.Modifier.fillMaxSize()) {
                    androidx.compose.runtime.key(language) { Screens() }
                    LabIndicator()
                }
            }
        }
    }

    /** The preferences into what is on screen: at the start and after a setup file came in. */
    private fun readSetup() {
        rumbleOn = prefs.rumble
        orientation = prefs.orientation
        theme = prefs.theme
        autoPlay = prefs.autoPlay
        awayLimit = prefs.awayLimit
        skin = prefs.skin
        deltaSkinId = prefs.deltaSkin
        remap = prefs.remap
        layoutLand = prefs.layoutLandscape
        altLand = prefs.altLandscape
        altPort = prefs.altPortrait
        profiles = prefs.profiles
        activeProfile = prefs.activeProfile
        buttonNames = prefs.buttonNames
        layoutPort = prefs.layoutPortrait
        // Layouts saved before the second screen had a place of its own: a screen preset keeps it.
        fun screenPreset(name: String) = io.github.pedropasinn.mobilepad.ui.LayoutPreset.entries.any { it.name == name && it.hasScreen }
        if (screenPreset(prefs.presetName)) {
            layoutLand = layoutLand.withScreenSlot(); prefs.layoutLandscape = layoutLand
            layoutPort = layoutPort.withScreenSlot(); prefs.layoutPortrait = layoutPort
        }
        if (screenPreset(prefs.altPresetName)) {
            altLand = altLand.withScreenSlot(); prefs.altLandscape = altLand
            altPort = altPort.withScreenSlot(); prefs.altPortrait = altPort
        }
        input.remap = remap
    }

    /** An imported setup, put to use without rebuilding the activity: that would end the link. */
    private fun useImportedSetup() {
        readSetup()
        input.resetTouch()
        applyMacros(runCatching { MacroConfig.parse(prefs.macroJson) }.getOrDefault(MacroConfig.EMPTY), save = false)
        val imported = MotionSettings.parse(prefs.motionJson)
        motion.update { imported }
    }

    @androidx.compose.runtime.Composable
    private fun Screens() {
        run {
            val status by connection.status.collectAsState()
            val btState by bluetooth.state.collectAsState()
            val btSaved by bluetooth.saved.collectAsState()
            val statusText = (btState as? BluetoothGamepad.State.Connected)?.takeIf { status !is ConnectionStatus.Connected }?.let {
                if (bluetoothMode == BtProfile.SWITCH_PRO) {
                    "Switch: ${it.name}" + if (switchPlayer > 0) " · " + str(R.string.player, switchPlayer) else ""
                } else {
                    "Bluetooth: ${it.name}"
                }
            } ?: describe(status)
            val health by connection.health.collectAsState()
            // Who is on the other side, by name when it is known.
            val peer = trying ?: when (val s = status) {
                is ConnectionStatus.Connected -> nameOf(s)
                is ConnectionStatus.Connecting -> s.target
                else -> (btState as? BluetoothGamepad.State.Connected)?.name.orEmpty()
            }
            val statusKind = when {
                btState is BluetoothGamepad.State.Connected || status is ConnectionStatus.Connected -> StatusKind.CONNECTED
                status is ConnectionStatus.Failed -> StatusKind.ERROR
                status is ConnectionStatus.Connecting -> StatusKind.BUSY
                else -> StatusKind.IDLE
            }
            val onSwitch = (bluetoothMode == BtProfile.SWITCH_PRO && btState is BluetoothGamepad.State.Connected) ||
                (status as? ConnectionStatus.Connected)?.pcOs?.startsWith("Switch") == true
            val onPlayStation = bluetoothMode == BtProfile.DUALSENSE && btState is BluetoothGamepad.State.Connected
            val resolvedNames = when (buttonNames) {
                io.github.pedropasinn.mobilepad.ui.ButtonNames.AUTO ->
                    if (onSwitch) io.github.pedropasinn.mobilepad.ui.ButtonNames.NINTENDO
                    else if (onPlayStation) io.github.pedropasinn.mobilepad.ui.ButtonNames.PLAYSTATION
                    else io.github.pedropasinn.mobilepad.ui.ButtonNames.XBOX
                else -> buttonNames
            }
            androidx.compose.runtime.SideEffect { io.github.pedropasinn.mobilepad.ui.ActiveButtonNames.value = resolvedNames }
            val link = when {
                (status as? ConnectionStatus.Connected)?.target == "USB" -> io.github.pedropasinn.mobilepad.ui.Link.USB
                status is ConnectionStatus.Connected -> io.github.pedropasinn.mobilepad.ui.Link.WIFI
                btState is BluetoothGamepad.State.Connected -> io.github.pedropasinn.mobilepad.ui.Link.BLUETOOTH
                else -> io.github.pedropasinn.mobilepad.ui.Link.NONE
            }
            val rtt = health.rttMs?.takeIf { status is ConnectionStatus.Connected }
            // While a profile is in use, whatever changes is saved into it.
            val motionNow by motion.settings.collectAsState()
            androidx.compose.runtime.LaunchedEffect(activeProfile, skin, deltaSkinId, layoutLand, layoutPort, altLand, altPort, buttonNames, remap, macroConfig, motionNow) {
                val current = profiles.firstOrNull { it.id == activeProfile } ?: return@LaunchedEffect
                val now = snapshotProfile(current.id, current.name)
                if (now != current) saveProfiles(profiles.map { if (it.id == current.id) now else it })
            }
            val deltaSkins by skinLibrary.skins.collectAsState()
            val activeDelta = deltaSkins.firstOrNull { it.dir.name == deltaSkinId }
            val builtInName = str(skin.nameRes)
            val padStyle = activeDelta?.let { io.github.pedropasinn.mobilepad.ui.rememberDeltaStyle(it) }
                ?: io.github.pedropasinn.mobilepad.ui.builtInStyle(skin, builtInName)
            val radial by macros.radial.collectAsState()
            val motionSettings by motion.settings.collectAsState()
            if (showMacros && showJson) {
                MacroEditorScreen(
                    initial = macroConfig.toJson(),
                    onSave = { json ->
                        try {
                            applyMacros(MacroConfig.parse(json), save = true)
                            null
                        } catch (e: IllegalArgumentException) {
                            e.message ?: str(R.string.invalid_config)
                        }
                    },
                    onClose = { showJson = false },
                )
            } else if (showMacros) {
                MacroHomeScreen(
                    config = macroConfig,
                    rawInput = input.state,
                    onConfig = { applyMacros(it, save = true) },
                    onAdvanced = { showJson = true },
                    dynamicRadials = macros.dynamicRadialIds,
                    onClose = { showMacros = false },
                )
            } else if (showPad) {
                androidx.compose.runtime.LaunchedEffect(Unit) {
                    if (!prefs.homeHintShown) { prefs.homeHintShown = true; toast(str(R.string.home_hint)) }
                }
                ControllerScreen(
                    input = input,
                    // By cable or Wi-Fi: the computer and the link; Bluetooth and errors have their own line.
                    status = if (status is ConnectionStatus.Connected) listOfNotNull(
                        peer, io.github.pedropasinn.mobilepad.ui.linkWords(link),
                        if (playerLed > 0) str(R.string.player, playerLed) else null,
                    ).joinToString(" · ") else statusText,
                    rttMs = rtt,
                    radial = radial,
                    style = padStyle,
                    statusKind = statusKind,
                    link = link,
                    nintendoLayout = resolvedNames == io.github.pedropasinn.mobilepad.ui.ButtonNames.NINTENDO,
                    onDisconnect = ::disconnectAll,
                    onHome = {
                        input.releaseAll()
                        stayHome = true
                        homeSection = io.github.pedropasinn.mobilepad.ui.Section.CONNECT
                        showPad = false
                    },
                    onLayoutPreset = ::useLayouts,
                    onRadialTap = macros::tapSlice,
                    onRadialBack = macros::radialBack,
                    steering = motionSettings.steering && motion.hasTilt,
                    onSteering = if (motion.hasTilt) ({ motion.update { it.copy(steering = !it.steering) } }) else null,
                    onRecenter = {
                        // Sensor: the console takes the current position as neutral; steering: the app does.
                        if (motionSettings.gyro) connection.sendControl(Wire.TYPE_MOTION_RECENTER, ByteArray(0))
                        else motion.recenter()
                    },
                    motionSensor = motionSettings.gyro,
                    motionReachesTarget = onSwitch || onPlayStation,
                    onMotionSensor = if (motion.hasGyro) ({
                        motion.update { it.copy(gyro = !it.gyro) }
                        if (motion.settings.value.gyro && !prefs.motionHintShown) {
                            prefs.motionHintShown = true
                            toast(str(R.string.sensor_hint))
                        }
                    }) else null,
                    axisPreset = motionSettings.axes.takeIf { motionSettings.gyro },
                    onAxisPreset = { preset -> motion.update { it.copy(axes = preset) } },
                    rumble = rumbleOn,
                    onRumble = {
                        rumbleOn = !rumbleOn
                        prefs.rumble = rumbleOn
                        if (!rumbleOn) vibrator()?.cancel()
                    },
                    macroConfig = macroConfig,
                    onEditMacros = { showMacros = true },
                    onOpenWheel = { id -> macros.openRadial(id) },
                    landscapeLayout = layoutLand,
                    portraitLayout = layoutPort,
                    onLayout = { portrait, l ->
                        if (portrait) { layoutPort = l; prefs.layoutPortrait = l } else { layoutLand = l; prefs.layoutLandscape = l }
                        // An edit to a preset the PC asked for is kept for the next time it asks.
                        if (prefs.presetName.isNotEmpty()) prefs.setEditedPreset(prefs.presetName, portrait, l)
                    },
                    editingLayout = editLayout,
                    onEditLayout = { editLayout = true },
                    onSwapLayout = ::swapLayouts,
                    pcLaunchers = pcLaunchers,
                    onPcLaunch = ::launchOnPc,
                    onEditLayoutDone = {
                        editLayout = false
                        if (editFromHome) { editFromHome = false; showPad = false }
                    },
                )
            } else if (guide != null) {
                io.github.pedropasinn.mobilepad.ui.SetupGuideScreen(
                    start = guide ?: io.github.pedropasinn.mobilepad.ui.GuideStart.HOSTS,
                    connection = io.github.pedropasinn.mobilepad.ui.GuideConnection(
                        targets = playTargets.filterNot { it is io.github.pedropasinn.mobilepad.net.PlayTarget.Bluetooth }, trying = trying, error = playError, connected = statusKind == StatusKind.CONNECTED,
                        onConnect = { stayHome = false; play(listOf(it)) }, onScan = ::scan,
                        onPlay = { closeGuide(); openPad() },
                    ),
                    bluetooth = bluetoothPanel(btState, btSaved),
                    style = padStyle, layout = layoutLand,
                    onDone = { link ->
                        prefs.onboardingDone = true
                        guide = null
                        if (link != null) { homeSection = io.github.pedropasinn.mobilepad.ui.Section.CONNECT; connectCard = link.card }
                    },
                )
            } else {
                HomeScreen(
                    status = if (trying != null) str(R.string.connecting_to, peer) else statusText,
                    statusKind = if (trying != null) StatusKind.BUSY else statusKind,
                    link = link,
                    play = io.github.pedropasinn.mobilepad.ui.PlayPanel(
                        kind = if (trying != null) StatusKind.BUSY else statusKind,
                        link = link,
                        peer = peer,
                        rttMs = rtt,
                        error = playError,
                        targets = playTargets,
                        games = pcLaunchers,
                        onPlay = { play(io.github.pedropasinn.mobilepad.net.PlayTarget.attempts(playTargets)) },
                        onTarget = { play(listOf(it)) },
                        onOpen = ::openPad,
                        onDisconnect = ::disconnectAll,
                        onGame = { launchOnPc(it); openPad() },
                    ),
                    onScan = ::scan,
                    searching = searching,
                    onSearch = ::searchLan,
                    onGuide = { guide = io.github.pedropasinn.mobilepad.ui.GuideStart.HOSTS },
                    initialTarget = prefs.lastTarget,
                    found = io.github.pedropasinn.mobilepad.net.KnownHosts.merge(knownHosts, foundHosts),
                    onFound = ::connectHost,
                    onUsb = { connect(ConnectTarget.usb()) },
                    onConnect = ::connectTo,
                    bluetooth = bluetoothPanel(btState, btSaved),
                    controller = io.github.pedropasinn.mobilepad.ui.ControllerPanel(
                        builtIn = skin,
                        onBuiltIn = { skin = it; prefs.skin = it },
                        skins = deltaSkins,
                        selected = activeDelta?.dir?.name,
                        onSelect = { id -> deltaSkinId = id ?: ""; prefs.deltaSkin = deltaSkinId },
                        onImport = { skinFiles.launch(arrayOf("application/zip", "application/octet-stream", "*/*")) },
                        onDelete = { s ->
                            if (s.dir.name == deltaSkinId) { deltaSkinId = ""; prefs.deltaSkin = "" }
                            lifecycleScope.launch { skinLibrary.delete(s) }
                        },
                        preview = previewSkinId?.let { id -> deltaSkins.firstOrNull { it.dir.name == id } },
                        onPreviewDone = { use ->
                            if (use) previewSkinId?.let { deltaSkinId = it; prefs.deltaSkin = it }
                            previewSkinId = null
                        },
                        currentName = activeDelta?.name ?: builtInName,
                        macroSummary = str(R.string.macros_summary, macroConfig.macros.size, macroConfig.radials.size),
                        onMacros = { showMacros = true },
                        orientation = orientation,
                        onOrientation = { orientation = it; prefs.orientation = it },
                        remap = remap,
                        onRemap = { remap = it; prefs.remap = it; input.remap = it },
                        style = padStyle,
                        layout = layoutLand,
                        layoutChanges = layoutLand.tweaks.size + layoutPort.tweaks.size,
                        buttonNames = buttonNames,
                        onButtonNames = { buttonNames = it; prefs.buttonNames = it },
                        profiles = profiles,
                        activeProfile = activeProfile,
                        onApplyProfile = { id -> profiles.firstOrNull { it.id == id }?.let(::applyProfile) },
                        onNewProfile = { name ->
                            val p = snapshotProfile(GameProfile.newId(), name)
                            saveProfiles(profiles + p)
                            activeProfile = p.id; prefs.activeProfile = p.id
                        },
                        onRenameProfile = { id, name -> saveProfiles(profiles.map { if (it.id == id) it.copy(name = name) else it }) },
                        onDeleteProfile = { id ->
                            saveProfiles(profiles.filter { it.id != id })
                            if (activeProfile == id) { activeProfile = ""; prefs.activeProfile = "" }
                        },
                        onDetachProfile = { activeProfile = ""; prefs.activeProfile = "" },
                        onEditLayout = { editLayout = true; editFromHome = true; showPad = true },
                        onExportSetup = { setupExport.launch("mobilepad-controle.json") },
                        onImportSetup = { setupImport.launch(arrayOf("application/json", "application/octet-stream", "text/plain")) },
                        onResetLayout = {
                            layoutLand = io.github.pedropasinn.mobilepad.ui.PadLayout(); prefs.layoutLandscape = layoutLand
                            layoutPort = io.github.pedropasinn.mobilepad.ui.PadLayout(); prefs.layoutPortrait = layoutPort
                            prefs.forgetEditedPreset(prefs.presetName); prefs.presetName = ""
                        },
                        portraitLayout = layoutPort,
                        onLayoutPreset = ::useLayouts,
                    ),
                    settings = io.github.pedropasinn.mobilepad.ui.SettingsPanel(
                        theme = theme,
                        onTheme = { theme = it; prefs.theme = it },
                        language = language,
                        onLanguage = {
                            prefs.language = it
                            (application as MobilepadApp).applyLanguage(it)
                            language = it
                        },
                        shizuku = shizukuState,
                        onShizukuPermission = { shizuku.requestPermission { refreshShizuku() } },
                        onIntro = { guide = io.github.pedropasinn.mobilepad.ui.GuideStart.WELCOME },
                        autoPlay = autoPlay,
                        onAutoPlay = { autoPlay = it; prefs.autoPlay = it },
                        awayLimit = awayLimit,
                        onAwayLimit = { awayLimit = it; prefs.awayLimit = it },
                        phoneBluetooth = phoneBluetoothOn,
                        onPhoneBluetooth = ::switchPhoneBluetooth,
                        update = updatePanel(),
                    ),
                    section = homeSection,
                    onSection = { homeSection = it },
                    motion = { wide -> io.github.pedropasinn.mobilepad.ui.motionItems(motion, wide) },
                    openCard = connectCard,
                    onCardOpened = { connectCard = null },
                )
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun updatePanel(): io.github.pedropasinn.mobilepad.ui.UpdatePanel {
        val updater = (application as MobilepadApp).updater
        val state by updater.state.collectAsState()
        val hidden by updater.hidden.collectAsState()
        val version = (state as? io.github.pedropasinn.mobilepad.update.UpdateState.Available)?.release?.version ?: (state as? io.github.pedropasinn.mobilepad.update.UpdateState.Failed)?.release?.version
        return io.github.pedropasinn.mobilepad.ui.UpdatePanel(
            state, hidden = version != null && version == hidden, onInstall = updater::install, onHide = { version?.let(updater::hide) },
            onCheck = {
                updater.check(now = true) { reached ->
                    if (!reached) toast(str(R.string.update_offline))
                    else if (updater.state.value == io.github.pedropasinn.mobilepad.update.UpdateState.None) toast(str(R.string.update_current))
                }
            },
        )
    }

    override fun onResume() {
        super.onResume()
        (application as MobilepadApp).updater.check()
        btNameTick++ // pairings may have changed in the system settings
        refreshShizuku()
        hideSystemBars()
        motion.resume()
    }

    override fun onStart() {
        super.onStart()
        (application as MobilepadApp).links = links
    }

    override fun onStop() {
        LabRunner.cancel("app left the foreground")
        super.onStop()
    }

    override fun onPause() {
        // Finger-up and controller key-up events never reach a paused activity: let go of
        // everything now (touch, latched buttons, physical controller), or it stays pressed on the PC.
        input.releaseAll()
        motion.pause()
        super.onPause()
    }

    /**
     * Keeps Wi-Fi out of power saving while connected: otherwise a state can wait for the next
     * beacon (tens to hundreds of ms) and input feels laggy or stuck.
     */
    private val wifiLock by lazy {
        val mode = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) WifiManager.WIFI_MODE_FULL_LOW_LATENCY
        else @Suppress("DEPRECATION") WifiManager.WIFI_MODE_FULL_HIGH_PERF
        applicationContext.getSystemService(WifiManager::class.java)
            .createWifiLock(mode, "Mobilepad:link")
            .apply { setReferenceCounted(false) }
    }

    override fun onDestroy() {
        if (wifiLock.isHeld) wifiLock.release()
        unregisterReceiver(pairingReceiver)
        val app = application as MobilepadApp
        // Opened again at once after closing, the new activity is created before this one goes: what
        // the two share (Bluetooth, the service, the cable) is already the new one's.
        if (app.links === links) {
            if (isFinishing) { disconnectAll(); io.github.pedropasinn.mobilepad.net.AccessoryLink.close() }
            // Rebuilt by the system with Bluetooth mode on: the registration stays alive in the service.
            if (!prefs.bluetoothEnabled) { bluetooth.stop(); LinkService.show(this, null) }
            app.links = null
        }
        connection.release()
        shizuku.release()
        motion.release()
        super.onDestroy()
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (physical.onKey(event)) return true
        return super.dispatchKeyEvent(event)
    }

    override fun dispatchGenericMotionEvent(event: MotionEvent): Boolean =
        physical.onMotion(event) || super.dispatchGenericMotionEvent(event)

    /** The current setup as a profile. */
    private fun snapshotProfile(id: String, name: String) = GameProfile(
        id, name, skin.name, deltaSkinId, layoutLand.encode(), layoutPort.encode(), buttonNames.name,
        remap.entries.joinToString(",") { "${it.key}:${it.value}" }, macroConfig.toJson(), motion.settings.value.toJson(),
        altLand.encode(), altPort.encode(),
    )

    /** Swaps the layouts in use with the other ones (both orientations), e.g. race ⇄ menus. */
    private fun swapLayouts() {
        val l = layoutLand; val p = layoutPort
        layoutLand = altLand; layoutPort = altPort
        altLand = l; altPort = p
        prefs.layoutLandscape = layoutLand; prefs.layoutPortrait = layoutPort
        prefs.altLandscape = altLand; prefs.altPortrait = altPort
        val name = prefs.presetName; prefs.presetName = prefs.altPresetName; prefs.altPresetName = name
        input.resetTouch()
    }

    /** Puts a profile's whole setup to use and makes it the active one. */
    private fun applyProfile(p: GameProfile) {
        // A profile's layouts are its own, not a preset the PC asked for.
        prefs.presetName = ""; prefs.altPresetName = ""
        skin = runCatching { io.github.pedropasinn.mobilepad.ui.SkinId.valueOf(p.skin) }.getOrDefault(skin); prefs.skin = skin
        deltaSkinId = p.deltaSkin; prefs.deltaSkin = deltaSkinId
        layoutLand = io.github.pedropasinn.mobilepad.ui.PadLayout.decode(p.layoutLand); prefs.layoutLandscape = layoutLand
        layoutPort = io.github.pedropasinn.mobilepad.ui.PadLayout.decode(p.layoutPort); prefs.layoutPortrait = layoutPort
        altLand = io.github.pedropasinn.mobilepad.ui.PadLayout.decode(p.altLand); prefs.altLandscape = altLand
        altPort = io.github.pedropasinn.mobilepad.ui.PadLayout.decode(p.altPort); prefs.altPortrait = altPort
        buttonNames = runCatching { io.github.pedropasinn.mobilepad.ui.ButtonNames.valueOf(p.buttonNames) }.getOrDefault(buttonNames); prefs.buttonNames = buttonNames
        remap = p.remap.split(',').mapNotNull { pair ->
            val (a, b) = pair.split(':').takeIf { it.size == 2 } ?: return@mapNotNull null
            (a.toIntOrNull() ?: return@mapNotNull null) to (b.toIntOrNull() ?: return@mapNotNull null)
        }.toMap()
        prefs.remap = remap; input.remap = remap
        runCatching { applyMacros(MacroConfig.parse(p.macros), save = true) }
        val m = MotionSettings.parse(p.motion)
        motion.update { m }
        activeProfile = p.id; prefs.activeProfile = p.id
    }

    private fun saveProfiles(list: List<GameProfile>) {
        profiles = list
        prefs.profiles = list
    }

    private fun applyMacros(config: MacroConfig, save: Boolean) {
        macroConfig = config
        macros.config = config
        if (save) prefs.macroJson = config.toJson()
    }

    private fun bluetoothPanel(state: BluetoothGamepad.State, saved: List<SavedHost>): BluetoothPanel {
        @Suppress("UNUSED_VARIABLE") val tick = btNameTick
        val active = state !is BluetoothGamepad.State.Off &&
            state !is BluetoothGamepad.State.Unsupported && state !is BluetoothGamepad.State.Failed
        val status = when (state) {
            BluetoothGamepad.State.Off -> ""
            BluetoothGamepad.State.Unsupported -> str(R.string.bt_unsupported)
            BluetoothGamepad.State.Registering -> str(R.string.bt_registering)
            BluetoothGamepad.State.Ready -> when (bluetoothMode) {
                BtProfile.SWITCH_PRO -> str(R.string.bt_switch_hint)
                BtProfile.XBOX, BtProfile.DUALSENSE -> str(R.string.bt_ready_as, bluetooth.profile.deviceName.orEmpty())
                BtProfile.GENERIC -> str(R.string.bt_ready)
            }
            is BluetoothGamepad.State.Connecting -> str(R.string.connecting_to, state.name)
            is BluetoothGamepad.State.Connected -> str(R.string.connected_to, state.name)
            is BluetoothGamepad.State.Failed -> str(R.string.error, state.reason)
        }
        val hosts = if (active && hasBluetoothPermission() && bluetooth.profile.ble == null) {
            runCatching { bluetooth.pairedHosts().filterNot { h -> saved.any { it.address == h.address && it.profile == bluetoothMode.id } }.map { it.address to (it.name ?: it.address) } }.getOrDefault(emptyList())
        } else {
            emptyList()
        }
        return BluetoothPanel(
            active = active,
            status = status,
            pairedHosts = hosts,
            onStart = ::startBluetooth,
            onVisible = {
                discoverable.launch(
                    Intent(BluetoothAdapter.ACTION_REQUEST_DISCOVERABLE)
                        .putExtra(BluetoothAdapter.EXTRA_DISCOVERABLE_DURATION, 120),
                )
            },
            onDisable = ::disableBluetooth,
            profileId = bluetoothMode.id,
            btName = bluetooth.customName,
            phoneName = bluetooth.phoneName() ?: "",
            onBtName = { bluetooth.customName = it; btNameTick++ },
            onProfile = ::selectBluetoothProfile,
            phoneOn = phoneBluetoothOn,
            onPhone = ::switchPhoneBluetooth,
            saved = saved,
            onSaved = ::connectSaved,
            onForget = bluetooth::forget,
            switchAccepts = CAN_CHANGE_CLASS,
            onConnect = { address ->
                bluetooth.pairedHosts().firstOrNull { it.address == address }?.let(bluetooth::connect)
            },
        )
    }

    private fun hasBluetoothPermission() = Build.VERSION.SDK_INT < 31 ||
        checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED

    private fun startBluetooth() {
        bluetoothAsked = true
        bluetoothForPad = true
        if (hasBluetoothPermission()) {
            if (bluetooth.isPhoneOn) enableBluetooth()
            else turnOnBluetooth.launch(Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE))
        } else {
            askBluetoothPermissions()
        }
    }

    /** On the first connection: without it Android hides the notification that has the way to disconnect. */
    private fun askNotifications() {
        if (Build.VERSION.SDK_INT < 33 || prefs.notificationsAsked) return
        prefs.notificationsAsked = true
        if (checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
            notificationPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
    }

    private fun askBluetoothPermissions() {
        val permissions = mutableListOf(Manifest.permission.BLUETOOTH_CONNECT, Manifest.permission.BLUETOOTH_ADVERTISE)
        if (Build.VERSION.SDK_INT >= 33) permissions += Manifest.permission.POST_NOTIFICATIONS
        bluetoothPermissions.launch(permissions.toTypedArray())
    }

    /**
     * Selects what the phone emulates over Bluetooth. The Switch profile also forwards
     * rumble to the phone's vibrator and shows the player number.
     */
    private fun useBluetoothProfile(id: String) {
        switchJobs.forEach { it.cancel() }
        switchJobs = emptyList()
        switchPlayer = 0
        val mode = BtProfile.fromId(id)
        bluetoothMode = mode
        if (mode == BtProfile.SWITCH_PRO) applyGamepadDeviceClass()
        if (bluetooth.profile.id != mode.id) bluetooth.profile = mode.create(controllerAddress())
        val current = bluetooth.profile
        if (current !is SwitchProProfile) {
            current.onFeedback = { f -> runOnUiThread { onFeedback(f) } }
            restoreDeviceClass()
            return
        }
        switchJobs = listOf(
            lifecycleScope.launch { current.player.collect { switchPlayer = it } },
            lifecycleScope.launch {
                current.rumble.collect { on -> onFeedback(Feedback(if (on) 160 else 0, 0, 0)) }
            },
        )
    }

    /**
     * The Switch drops anything that is not a gamepad right after pairing: in Switch mode
     * the phone advertises class 0x002508 through Shizuku, and gets its own back afterwards.
     */
    private fun applyGamepadDeviceClass() {
        if (!CAN_CHANGE_CLASS) return
        if (shizuku.availability() != ShizukuScreen.Availability.READY) {
            toast(str(R.string.switch_needs_shizuku))
            return
        }
        lifecycleScope.launch {
            val previous = shizuku.setDeviceClass(GAMEPAD_DEVICE_CLASS)
            if (previous >= 0 && previous != GAMEPAD_DEVICE_CLASS && prefs.originalDeviceClass < 0) {
                prefs.originalDeviceClass = previous
            }
        }
    }

    private fun restoreDeviceClass() {
        val original = prefs.originalDeviceClass
        if (original < 0 || shizuku.availability() != ShizukuScreen.Availability.READY) return
        lifecycleScope.launch {
            if (shizuku.setDeviceClass(original) >= 0) prefs.originalDeviceClass = -1
        }
    }

    /** Stable controller address to tell the host: Nintendo prefix + bytes of the device id. */
    private fun controllerAddress(): ByteArray {
        val id = prefs.deviceId
        return byteArrayOf(
            0x98.toByte(), 0xB6.toByte(), 0xE9.toByte(),
            (id shr 16).toByte(), (id shr 8).toByte(), id.toByte(),
        )
    }

    private fun enableBluetooth() {
        prefs.bluetoothEnabled = true
        bluetooth.start()
    }

    /** Plays again on a device used before: turns Bluetooth on and becomes the same controller first. */
    private fun connectSaved(host: SavedHost) {
        stayHome = false
        selectBluetoothProfile(host.profile)
        // Use the same fallback as the picker when restoring an unrecognised saved ID.
        bluetooth.connectTo(host.copy(profile = bluetoothMode.id))
        startBluetooth()
    }

    private fun selectBluetoothProfile(id: String) {
        useBluetoothProfile(id)
        prefs.bluetoothProfile = bluetoothMode.id
    }

    /** The phone's own Bluetooth, always with Android's question; on, it does not make the phone a controller. */
    private fun switchPhoneBluetooth(on: Boolean) {
        bluetoothForPad = false
        if (!hasBluetoothPermission()) { askBluetoothPermissions(); return }
        if (on) { turnOnBluetooth.launch(Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE)); return }
        // Not every phone lets an app ask this: then the system's page does it.
        runCatching { turnOffBluetooth.launch(Intent(ACTION_REQUEST_DISABLE)) }
            .onFailure { runCatching { startActivity(Intent(android.provider.Settings.ACTION_BLUETOOTH_SETTINGS)) } }
    }

    private fun disableBluetooth() {
        restoreDeviceClass()
        prefs.bluetoothEnabled = false
        bluetooth.stop()
    }

    /** Looks for Mobilepad companions and Switch sysmodules on the local network. */
    private fun searchLan() {
        searching = true
        lifecycleScope.launch {
            foundHosts = runCatching { io.github.pedropasinn.mobilepad.net.Discovery.search() }
                .onFailure { android.util.Log.e("Discovery", "search failed", it) }
                .getOrDefault(emptyList())
            searching = false
            if (foundHosts.isEmpty()) toast(str(R.string.none_found))
        }
    }

    private fun scan() {
        scanner.launch(
            ScanOptions()
                .setDesiredBarcodeFormats(ScanOptions.QR_CODE)
                .setPrompt(str(R.string.qr_prompt))
                .setBeepEnabled(false)
                .setOrientationLocked(false),
        )
    }

    /** A connection the player asked for: it opens the controller when it is up. */
    private fun connect(target: ConnectTarget) {
        stayHome = false
        playError = ""
        connection.connect(target)
    }

    private fun closeGuide() {
        if (guide == null) return
        prefs.onboardingDone = true
        guide = null
    }

    private fun openPad() { stayHome = false; showPad = true }

    /** Android opened the app because the cable was plugged into a companion: play at once. */
    private fun playByCable(intent: Intent?) {
        if (intent?.action != android.hardware.usb.UsbManager.ACTION_USB_ACCESSORY_ATTACHED) return
        lifecycleScope.launch {
            val link = io.github.pedropasinn.mobilepad.net.AccessoryLink
            kotlinx.coroutines.withTimeoutOrNull(CABLE_WAIT_MS) {
                while (link.port == null) { withContext(Dispatchers.IO) { link.open(applicationContext) }; delay(150) }
            } ?: return@launch
            if (connection.status.value !is ConnectionStatus.Connected && trying == null) play(listOf(io.github.pedropasinn.mobilepad.net.PlayTarget.Cable(prefs.cableName)))
        }
    }

    private val links = object : MobilepadApp.Links {
        override val active
            get() = trying != null || connection.status.value is ConnectionStatus.Connecting ||
                LinkService.isUp(connection.status.value, bluetooth.state.value)
        override fun disconnect() = disconnectAll()
    }

    private fun disconnectAll() {
        playJob?.cancel()
        trying = null
        playError = ""
        connection.disconnect()
        disableBluetooth()
        input.releaseAll()
        showPad = false
    }

    /** Tries [targets] in order until one connects; what went wrong with the last one is shown on the page. */
    private fun play(targets: List<io.github.pedropasinn.mobilepad.net.PlayTarget>) {
        playJob?.cancel()
        playJob = lifecycleScope.launch {
            try {
                for (t in targets) {
                    trying = t.name.ifEmpty { str(R.string.play_this_pc) }
                    // Silent where it was: it may be at another address, or not answer the short question.
                    if (t is io.github.pedropasinn.mobilepad.net.PlayTarget.Network && !t.ready) {
                        foundHosts = runCatching { io.github.pedropasinn.mobilepad.net.Discovery.search() }.getOrDefault(emptyList())
                        val now = io.github.pedropasinn.mobilepad.net.KnownHosts.locate(t.host, foundHosts)
                        if (now == null) { playError = str(R.string.known_host_missing, t.name); continue }
                        connect(now.target())
                    } else if (t is io.github.pedropasinn.mobilepad.net.PlayTarget.Bluetooth) {
                        connectSaved(t.host)
                        if (kotlinx.coroutines.withTimeoutOrNull(BLUETOOTH_WAIT_MS) { bluetooth.state.first { it is BluetoothGamepad.State.Connected } } != null) return@launch
                        playError = str(R.string.known_host_missing, t.name)
                        continue
                    } else connect(t.target() ?: continue)
                    if (connection.status.first { it is ConnectionStatus.Connected || it is ConnectionStatus.Failed } is ConnectionStatus.Connected) return@launch
                    // By name, not by address: that is how the page lists it.
                    if (t is io.github.pedropasinn.mobilepad.net.PlayTarget.Network && t.name != io.github.pedropasinn.mobilepad.net.KnownHosts.UNNAMED)
                        playError = playError.replace(t.host.host, t.name)
                }
            } finally {
                trying = null
            }
        }
    }

    /**
     * While the home screen is in front and nothing is connected, keeps the list of computers that
     * can be played on up to date. Neither look opens a session on the PC.
     */
    private fun watchForComputers(autoPlay: Boolean) = lifecycleScope.launch {
        var auto = autoPlay
        repeatOnLifecycle(androidx.lifecycle.Lifecycle.State.RESUMED) {
            while (true) {
                if (!showPad && !showMacros && connection.status.value !is ConnectionStatus.Connected && trying == null) {
                    val cable = withContext(Dispatchers.IO) {
                        io.github.pedropasinn.mobilepad.net.AccessoryLink.open(applicationContext)
                        io.github.pedropasinn.mobilepad.net.CableLink.ready()
                    }
                    if (cable != playTargets.any { it is io.github.pedropasinn.mobilepad.net.PlayTarget.Cable }) android.util.Log.i("MainActivity", "cable ready: $cable")
                    val seen = io.github.pedropasinn.mobilepad.net.Discovery.presence(knownHosts)
                    playTargets = io.github.pedropasinn.mobilepad.net.PlayTarget.rank(cable, prefs.cableName, knownHosts, seen, bluetooth.saved.value.firstOrNull())
                    if (auto && guide == null && trying == null) {
                        val ready = playTargets.filter { it.ready && it !is io.github.pedropasinn.mobilepad.net.PlayTarget.Bluetooth }
                        if (ready.isNotEmpty()) play(ready)
                    }
                    auto = false
                }
                delay(PRESENCE_MS)
            }
        }
    }

    /** The PC said its name: over the cable it is the only way to know it. */
    /** The computer at the other end, by name when it is known. */
    private fun nameOf(s: ConnectionStatus.Connected): String =
        if (s.target == "USB") prefs.cableName.ifEmpty { s.pcOs.substringBefore(',').trim() }
        else knownHosts.firstOrNull { it.host == s.host && it.name != io.github.pedropasinn.mobilepad.net.KnownHosts.UNNAMED }?.name ?: s.host.ifEmpty { s.target }

    private fun rememberName(name: String) {
        if (name.isEmpty()) return
        if ((connection.status.value as? ConnectionStatus.Connected)?.target == "USB" || connection.lastTarget?.usb == true) prefs.cableName = name
    }

    private fun launchOnPc(launcher: io.github.pedropasinn.mobilepad.net.PcLauncher) {
        connection.sendControl(Wire.TYPE_LAUNCH, launcher.id.toByteArray(Charsets.UTF_8))
        if (launcher.layout.isNotEmpty()) presetRequests.trySend(launcher.layout)
        toast(str(R.string.pc_launch_started, launcher.name))
    }

    /** A ready-made layout picked by hand: a fresh copy, and no longer the one the PC asked for. */
    private fun useLayouts(land: io.github.pedropasinn.mobilepad.ui.PadLayout, port: io.github.pedropasinn.mobilepad.ui.PadLayout) {
        input.resetTouch()
        layoutLand = land; prefs.layoutLandscape = land
        layoutPort = port; prefs.layoutPortrait = port
        prefs.forgetEditedPreset(prefs.presetName); prefs.presetName = ""
    }

    private fun connectTo(raw: String) {
        android.util.Log.i("MainActivity", "connect target: $raw")
        val target = ConnectTarget.parse(raw)
        if (target == null) {
            toast(str(R.string.bad_format, raw))
            return
        }
        connect(target)
    }

    /**
     * A tap on a computer of the Wi-Fi list. One remembered from before may have changed address:
     * when it does not answer where it was, a search looks for it by name.
     */
    private fun connectHost(host: io.github.pedropasinn.mobilepad.net.FoundHost) {
        if (host !in knownHosts) {
            connect(host.target())
            return
        }
        searching = true
        lifecycleScope.launch {
            val there = withContext(Dispatchers.IO) {
                runCatching {
                    java.net.Socket().use { it.connect(java.net.InetSocketAddress(host.host, host.port), 700) }
                }.isSuccess
            }
            val now = if (there) host else {
                foundHosts = runCatching { io.github.pedropasinn.mobilepad.net.Discovery.search() }.getOrDefault(emptyList())
                io.github.pedropasinn.mobilepad.net.KnownHosts.locate(host, foundHosts)
            }
            searching = false
            if (now == null) toast(str(R.string.known_host_missing, host.name)) else connect(now.target())
        }
    }

    /** The Wi-Fi connection to [address] worked: it goes to the top of the remembered computers. */
    private fun rememberHost(address: String) {
        val port = connection.lastTarget?.port ?: return
        if (address.isEmpty()) return
        prefs.lastTarget = "$address:$port"
        val hosts = io.github.pedropasinn.mobilepad.net.KnownHosts
        fun save(name: String) {
            knownHosts = hosts.remember(knownHosts, io.github.pedropasinn.mobilepad.net.FoundHost(name, address, port))
            prefs.knownHosts = hosts.encode(knownHosts)
        }
        val name = foundHosts.firstOrNull { it.host == address && it.port == port }?.name ?: hosts.UNNAMED
        save(name)
        // Reached by QR or a typed address: ask the network for the computer's name.
        if (knownHosts.first().name == hosts.UNNAMED) lifecycleScope.launch {
            runCatching { io.github.pedropasinn.mobilepad.net.Discovery.search() }.getOrNull()
                ?.firstOrNull { it.host == address && it.port == port && it.name != hosts.UNNAMED }
                ?.let { save(it.name) }
        }
    }

    private fun onFeedback(feedback: Feedback) {
        // 255 = the host has no player numbers (Linux companion).
        if (feedback.ledNumber < 16) playerLed = feedback.ledNumber
        if (!rumbleOn) return
        val strength = maxOf(feedback.largeMotor, feedback.smallMotor)
        val vibrator = vibrator() ?: return
        if (strength == 0) {
            vibrator.cancel()
        } else if (vibrator.hasAmplitudeControl()) {
            vibrator.vibrate(VibrationEffect.createOneShot(RUMBLE_MAX_MS, strength.coerceIn(1, 255)))
        } else {
            vibrator.vibrate(VibrationEffect.createOneShot(RUMBLE_MAX_MS, VibrationEffect.DEFAULT_AMPLITUDE))
        }
    }

    private fun vibrator(): Vibrator? =
        if (Build.VERSION.SDK_INT >= 31) {
            getSystemService(VibratorManager::class.java)?.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            getSystemService(Vibrator::class.java)
        }

    /**
     * Debug builds only, for testing over ADB:
     *   --es target IP:PORT | --ez usb true | --es macrosFile /data/local/tmp/macros.json |
     *   --es preset NINTENDO_SWITCH | --ez pad true | --ez guide true (setup guide) |
     *   --ez onboarding true (the introduction of the first launch)
     */
    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        startLatencyTest(intent)
        startLab(intent)
        playByCable(intent)
        if (BuildConfig.DEBUG) { setIntent(intent); applyTestExtras() }
    }

    /** Small "Lab" tag at the top while a lab run drives the input. */
    @androidx.compose.runtime.Composable
    private fun androidx.compose.foundation.layout.BoxScope.LabIndicator() {
        val active by LabRunner.active.collectAsState()
        if (!active) return
        androidx.compose.material3.Text(
            "Lab",
            modifier = androidx.compose.ui.Modifier
                .align(androidx.compose.ui.Alignment.TopCenter)
                .padding(top = 4.dp)
                .background(androidx.compose.ui.graphics.Color(0x99000000), androidx.compose.foundation.shape.RoundedCornerShape(50))
                .padding(horizontal = 8.dp, vertical = 2.dp),
            color = androidx.compose.ui.graphics.Color.White,
            fontSize = 11.sp,
        )
    }

    /** Lab inputs drive the app like a finger: touch path in, link out. */
    private val labHost = object : LabHost {
        @Volatile private var btHost: BluetoothDevice? = null
        @Volatile private var wifiTarget: ConnectTarget? = null

        override fun touch(state: ControllerState) = input.touch { state }

        override fun release() = input.resetTouch()

        override fun link(): String = when {
            bluetooth.state.value is BluetoothGamepad.State.Connected -> "bt"
            else -> (connection.status.value as? ConnectionStatus.Connected)?.let { if (it.target == "USB") "usb" else "wifi" } ?: "none"
        }

        override fun silence(silent: Boolean) { connection.labSilent = silent }

        override fun dropLink(link: String) {
            if (link == "bt") {
                btHost = bluetooth.connectedHost
                runOnUiThread { bluetooth.disconnectHost() }
            } else {
                wifiTarget = connection.lastTarget
                runOnUiThread { connection.disconnect() }
            }
        }

        @android.annotation.SuppressLint("MissingPermission")
        override fun restoreLink(link: String) {
            if (link == "bt") btHost?.let { device -> runOnUiThread { bluetooth.connect(device) } }
            else wifiTarget?.let { target -> runOnUiThread { connection.connect(target) } }
        }
    }

    /**
     * Mobilepad Lab run asked by the companion (labs/SPEC.md §4):
     * `--ez lab true --es labTest <test> [--ei labCount N] [--el labSeed S] [--ei labRateHz R] [--ei labSeconds T] [--es labRun <id>]`.
     * Output in `<external files>/lab/<labRun>/` (phone.csv, done.json).
     */
    private fun startLab(intent: Intent?) {
        // Lab knob (experiments only): Bluetooth report pacing, kept until the app restarts.
        if (intent?.hasExtra("btIntervalMs") == true) {
            io.github.pedropasinn.mobilepad.bt.GenericGamepadProfile.minIntervalMs = intent.getIntExtra("btIntervalMs", 12)
            intent.removeExtra("btIntervalMs")
        }
        if (intent?.getBooleanExtra("lab", false) != true) return
        intent.removeExtra("lab") // a recreated activity must not start it again
        @Suppress("DEPRECATION")
        fun number(key: String): Number? = intent.extras?.get(key) as? Number
        fun stringOrNumber(key: String): String? = intent.getStringExtra(key) ?: number(key)?.toString()
        val test = intent.getStringExtra("labTest") ?: "latency"
        val run = (intent.getStringExtra("labRun")
            ?: (java.text.SimpleDateFormat("yyyyMMdd-HHmmss", java.util.Locale.US).format(java.util.Date()) + "-" + test))
            .replace(Regex("[^A-Za-z0-9._-]"), "_")
        val macroButtons = macroConfig.macros.fold(0) { m, x -> m or x.trigger.buttons }
        val params = LabParams(
            test = test,
            run = run,
            seed = (stringOrNumber("labSeed")?.toLongOrNull()) ?: System.nanoTime(),
            count = stringOrNumber("labCount")?.toIntOrNull() ?: LabParams.defaultCount(test),
            rateHz = stringOrNumber("labRateHz")?.toIntOrNull() ?: LabParams.defaultRate(test),
            seconds = stringOrNumber("labSeconds")?.toIntOrNull() ?: 10,
            // Macro triggers (combo hold-back, consumed buttons) and remapped buttons would alter the states.
            avoidButtons = macroButtons or remap.keys.fold(0) { m, x -> m or x },
            avoidLt = macroConfig.macros.any { it.trigger.leftTrigger },
            avoidRt = macroConfig.macros.any { it.trigger.rightTrigger },
        )
        val info = LabAppInfo(
            version = BuildConfig.VERSION_NAME,
            versionCode = BuildConfig.VERSION_CODE.toLong(),
            commit = BuildConfig.GIT_COMMIT,
            device = "${Build.MANUFACTURER} ${Build.MODEL}",
            android = Build.VERSION.RELEASE,
            sdk = Build.VERSION.SDK_INT,
        )
        input.resetTouch()
        val dir = java.io.File(getExternalFilesDir(null), "lab/$run")
        LabRunner.start(labHost, params, info, dir) { _, message ->
            runOnUiThread { toast("Lab: $message") }
        }
    }

    /** Latency test asked by the PC tool (tools/latency): `--ez latency true [--ei latencyCount N]`. */
    private fun startLatencyTest(intent: Intent?) {
        if (intent?.getBooleanExtra("latency", false) != true) return
        if (LabRunner.running) return
        input.resetTouch()
        LatencyTest.start(
            this, input, lifecycleScope, intent.getIntExtra("latencyCount", 200),
            avoid = macroConfig.macros.filter { Integer.bitCount(it.trigger.buttons) > 1 }.fold(0) { m, x -> m or x.trigger.buttons },
        ) {
            runOnUiThread { toast("Latency test done") }
        }
    }

    private fun applyTestExtras() {
        intent.getStringExtra("updateFeed")?.let { (application as MobilepadApp).updater.run { feed = it; check(now = true) } }
        intent.getStringExtra("target")?.let(::connectTo)
        if (intent.getBooleanExtra("usb", false) && connection.status.value !is ConnectionStatus.Connected) connect(ConnectTarget.usb())
        // Bluetooth to a paired computer, by name, with no companion in the way (Lab over Bluetooth).
        intent.getStringExtra("bt")?.let { name ->
            intent.removeExtra("bt")
            connection.disconnect()
            enableBluetooth()
            lifecycleScope.launch {
                repeat(15) {
                    when (val now = bluetooth.state.value) {
                        is BluetoothGamepad.State.Connected -> if (now.name == name) return@launch else bluetooth.disconnectHost()
                        BluetoothGamepad.State.Ready -> bluetooth.pairedHosts().firstOrNull { it.name == name }?.let(bluetooth::connect)
                        else -> Unit
                    }
                    delay(2_000)
                }
            }
        }
        // The controller to be over Bluetooth (tests): "generic", "xbox", "playstation" or "switch".
        intent.getStringExtra("btMode")?.let { selectBluetoothProfile(it); startBluetooth() }
        intent.getStringExtra("preset")?.let { presetRequests.trySend(it) }
        intent.getStringExtra("macrosFile")?.let { path ->
            runCatching { applyMacros(MacroConfig.parse(java.io.File(path).readText()), save = false) }
                .onFailure { toast("Macro di test non caricate: ${it.message}") }
        }
        // Screenshots: open the controller, optionally with a wheel already shown.
        if (intent.getBooleanExtra("pad", false)) showPad = true
        intent.getStringExtra("radial")?.let { macros.openRadial(it) }
        if (intent.getBooleanExtra("guide", false)) guide = io.github.pedropasinn.mobilepad.ui.GuideStart.HOSTS
        if (intent.getBooleanExtra("onboarding", false)) guide = io.github.pedropasinn.mobilepad.ui.GuideStart.WELCOME
    }

    /** Extras used by scripts that drive the app: nothing may cover what they open. */
    private fun startedByAutomation(intent: Intent?): Boolean =
        intent != null && listOf("pad", "lab", "latency").any { intent.getBooleanExtra(it, false) }

    private fun describe(status: ConnectionStatus): String = when (status) {
        ConnectionStatus.Idle -> str(R.string.not_connected)
        is ConnectionStatus.Connecting -> str(R.string.connecting_to, status.target.toString())
        is ConnectionStatus.Connected ->
            // Only the system's name: what follows the comma (the companion's details) made the line too
            // long for the status pill and was cut mid-word.
            str(R.string.connected_os, status.target.toString(), status.pcOs.substringBefore(',').trim()) +
                if (playerLed > 0) " · " + str(R.string.player, playerLed) else ""
        is ConnectionStatus.Failed -> str(R.string.error, status.reason)
    }

    private fun refreshShizuku() {
        shizukuState = shizuku.availability()
    }

    private fun hideSystemBars() {
        WindowCompat.setDecorFitsSystemWindows(window, false)
        WindowInsetsControllerCompat(window, window.decorView).apply {
            hide(WindowInsetsCompat.Type.systemBars())
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }
    }

    /** Connected to the companion: input goes there only, not over Bluetooth as well. */
    private fun companionTakesInput() = connection.status.value is ConnectionStatus.Connected

    private fun toast(message: String) = Toast.makeText(this, message, Toast.LENGTH_LONG).show()

    companion object {
        /** Android 14 took away the call that makes the phone say it is a gamepad, which the Switch asks for. */
        private val CAN_CHANGE_CLASS = Build.VERSION.SDK_INT < 34
        private const val BLUETOOTH_WAIT_MS = 25_000L
        private const val CABLE_WAIT_MS = 5_000L
        // Constants of newer Android versions, or left out of the public list.
        private const val ACTION_REQUEST_DISABLE = "android.bluetooth.adapter.action.REQUEST_DISABLE"
        private const val ACTION_ENCRYPTION_CHANGE = "android.bluetooth.device.action.ENCRYPTION_CHANGE"
        private const val EXTRA_ENCRYPTION_ENABLED = "android.bluetooth.device.extra.ENCRYPTION_ENABLED"
        private const val PRESENCE_MS = 3_000L
        /** Longer than the wait before the first try to reconnect (WifiConnection.reconnectDelayMs). */
        private const val SERVICE_LINGER_MS = 1_000L
        private const val RUMBLE_MAX_MS = 10_000L
        private const val GAMEPAD_DEVICE_CLASS = 0x002508 // peripheral, gamepad
    }
}
