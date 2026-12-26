package io.github.pedropasinn.mobilepad.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Build
import android.widget.Toast
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.bt.GenericGamepadProfile
import io.github.pedropasinn.mobilepad.bt.SwitchProProfile
import io.github.pedropasinn.mobilepad.net.PlayTarget
import io.github.pedropasinn.mobilepad.str
import kotlin.math.PI
import kotlin.math.sin

/** Where the guide was opened from: the first launch can be skipped, the home screen's is closed. */
enum class GuideStart { WELCOME, HOSTS }

/** What the guide sees of the connection while it is open. */
class GuideConnection(
    /** Computers found, best first; only those that answer are offered. */
    val targets: List<PlayTarget> = emptyList(),
    /** Name of the computer being tried; null: none. */
    val trying: String? = null,
    val error: String = "",
    val connected: Boolean = false,
    val onConnect: (PlayTarget) -> Unit = {},
    val onScan: () -> Unit = {},
    val onPlay: () -> Unit = {},
)

private val GuideHost.icon: ImageVector
    get() = when (this) {
        GuideHost.WINDOWS -> Icons.Rounded.DesktopWindows
        GuideHost.LINUX -> Icons.Rounded.Terminal
        GuideHost.MAC -> Icons.Rounded.LaptopMac
        GuideHost.ANDROID_TV -> Icons.Rounded.Tv
        GuideHost.SWITCH -> SwitchConsoleIcon
    }

private val GuideHost.hue: Hue
    get() = when (this) {
        GuideHost.WINDOWS -> Hue.BLUE
        GuideHost.LINUX -> Hue.ORANGE
        GuideHost.MAC -> Hue.SLATE
        GuideHost.ANDROID_TV -> Hue.GREEN
        GuideHost.SWITCH -> Hue.ROSE
    }

private val GuideLink.icon: ImageVector
    get() = when (this) {
        GuideLink.USB -> Icons.Rounded.Usb
        GuideLink.WIFI -> Icons.Rounded.Wifi
        GuideLink.BLUETOOTH -> Icons.Rounded.Bluetooth
    }

private val GuideLink.label: String
    get() = when (this) {
        GuideLink.USB -> "USB"
        GuideLink.WIFI -> "Wi‑Fi"
        GuideLink.BLUETOOTH -> "Bluetooth"
    }

/** The way with the companion, before the plan's own routes; [CHOOSE]: the ways are on screen. */
private const val COMPANION = -1
private const val CHOOSE = -2

private fun firstWay(plan: GuidePlan) = if (plan.companion) COMPANION else if (plan.routes.size > 1) CHOOSE else 0

/** The picture between the phone and the other device. */
private enum class LinkState { OFF, SEARCHING, ON }

/**
 * First steps, one scene at a time: where to play, then what that needs. For a computer the last
 * scene looks for the companion by itself and connects, so the guide ends with the controller in the
 * player's hands. [onDone]: closed; with a link when it ends at that link's entry on the Connect page.
 */
@Composable
fun SetupGuideScreen(
    start: GuideStart,
    connection: GuideConnection = GuideConnection(),
    bluetooth: BluetoothPanel? = null,
    style: SkinStyle = builtInStyle(SkinId.VIOLET, ""),
    layout: PadLayout = PadLayout(),
    /** Screenshots: opens at a scene. */
    startHost: GuideHost? = null,
    startStep: Int = 0,
    onDone: (GuideLink?) -> Unit,
) {
    fun plan(h: GuideHost) = guidePlan(h, bluetooth?.switchAccepts ?: true)
    var host by rememberSaveable { mutableStateOf(startHost) }
    var route by rememberSaveable { mutableIntStateOf(startHost?.let { firstWay(plan(it)) } ?: 0) }
    var step by rememberSaveable { mutableIntStateOf(startStep) }
    val chosen = host
    val first = chosen?.let { firstWay(plan(it)) }
    val steps = if (route == COMPANION) 2 else chosen?.let { plan(it).routes.getOrNull(route)?.steps?.size } ?: 1
    fun back() {
        when {
            step > 0 -> step--
            first != null && route != first -> route = first
            chosen != null -> host = null
            else -> onDone(null)
        }
    }
    BackHandler { back() }

    AppBackground {
        BoxWithConstraints(Modifier.fillMaxSize().safeDrawingPadding()) {
            val wide = maxWidth > maxHeight
            Column(Modifier.fillMaxSize().padding(horizontal = if (wide) 28.dp else 20.dp, vertical = if (wide) 14.dp else 18.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Box(Modifier.fillMaxWidth().height(44.dp)) {
                    if (chosen != null) RoundIconButton(Icons.AutoMirrored.Rounded.ArrowBack, str(R.string.back), ::back)
                    if (chosen != null && route != CHOOSE) Dots(1 + steps, minOf(1 + step, steps), Modifier.align(Alignment.Center))
                    TextButton(onClick = { onDone(null) }, modifier = Modifier.align(Alignment.CenterEnd)) {
                        Text(str(if (start == GuideStart.WELCOME) R.string.setup_skip else R.string.close), color = LocalPalette.current.muted, fontWeight = FontWeight.Bold)
                    }
                }
                AnimatedContent(
                    Triple(chosen, route, step), Modifier.weight(1f).fillMaxWidth(), label = "scene",
                    transitionSpec = { (fadeIn(tween(220)) + slideInHorizontally(tween(220)) { it / 12 }) togetherWith fadeOut(tween(90)) },
                ) { (h, r, n) ->
                    val phone: @Composable (Modifier) -> Unit = { ControllerPreview(style, it, layout = layout) }
                    val chosenPlan = h?.let { plan(it) }
                    when {
                        h == null || chosenPlan == null -> Places(wide, phone) { host = it; route = firstWay(plan(it)); step = 0 }
                        r == CHOOSE -> Ways(chosenPlan, wide) { route = it; step = 0 }
                        r == COMPANION && n == 0 -> Install(h, wide, phone, onReady = { step = 1 }, onBluetooth = { route = 0; step = 0 })
                        r == COMPANION && n == 1 -> Connect(h, wide, phone, connection, onCable = { step = 2 })
                        r == COMPANION -> CableSteps(h, wide, phone, connection)
                        else -> {
                            val way = chosenPlan.routes[r]
                            val last = n >= way.steps.lastIndex
                            if (last && way.link == GuideLink.BLUETOOTH && bluetooth != null) Pair(h, way, wide, phone, bluetooth)
                            else Instruction(h, way, n, wide, phone) { if (last) onDone(way.link) else step++ }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun Dots(count: Int, at: Int, modifier: Modifier) {
    Row(modifier, horizontalArrangement = Arrangement.spacedBy(7.dp), verticalAlignment = Alignment.CenterVertically) {
        repeat(count) { i ->
            Box(Modifier.size(width = if (i == at) 26.dp else 8.dp, height = 8.dp).clip(CircleShape).background(if (i <= at) Accent else Color(0x33FFFFFF)))
        }
    }
}

// ---------------------------------------------------------------- the frame every scene shares

/** Picture on one side (or on top), what to do on the other. */
@Composable
private fun Scene(wide: Boolean, picture: @Composable () -> Unit, content: @Composable ColumnScope.() -> Unit) {
    if (wide) {
        Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(30.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f), contentAlignment = Alignment.Center) { picture() }
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(14.dp), content = content)
        }
    } else {
        Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(16.dp)) {
            Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) { picture() }
            content()
            Spacer(Modifier.height(8.dp))
        }
    }
}

@Composable
private fun Big(text: String) =
    Text(text, color = LocalPalette.current.text, fontSize = 28.sp, lineHeight = 33.sp, fontWeight = FontWeight.Black, fontFamily = Rounded)

@Composable
private fun Small(text: String) =
    Text(text, color = LocalPalette.current.muted, fontSize = 15.sp, lineHeight = 21.sp, fontWeight = FontWeight.SemiBold, fontFamily = Rounded)

@Composable
private fun Primary(label: String, icon: ImageVector? = null, onClick: () -> Unit) {
    Row(
        Modifier.press(onClick).height(54.dp).clip(PillShape).background(Brush.linearGradient(listOf(Color(0xFFA77BFF), Color(0xFF6A2BE8))))
            .border(1.5.dp, LitEdge, PillShape).padding(horizontal = 26.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        if (icon != null) Icon(icon, null, tint = Color.White, modifier = Modifier.size(24.dp))
        Text(label, color = Color.White, fontSize = 17.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 1)
    }
}

/** The phone with its controller, the other device, and what travels between them. */
@Composable
private fun Picture(host: GuideHost, phone: @Composable (Modifier) -> Unit, state: LinkState, link: ImageVector? = null) {
    val beat by rememberInfiniteTransition(label = "link").animateFloat(0f, 1f, infiniteRepeatable(tween(1400, easing = LinearEasing)), label = "beat")
    val color = if (state == LinkState.ON) Color(0xFF34D399) else AccentBright
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Phone(phone, Modifier.width(152.dp))
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
            if (link != null) Icon(link, null, tint = color, modifier = Modifier.size(22.dp))
            Canvas(Modifier.size(width = 46.dp, height = 12.dp)) {
                for (i in 0 until 4) {
                    val wave = if (state == LinkState.ON) 1f else if (state == LinkState.OFF) 0.25f else (0.5f + 0.5f * sin(2 * PI.toFloat() * (beat - i * 0.18f)))
                    drawCircle(color.copy(alpha = 0.25f + 0.75f * wave), size.height * (0.24f + 0.12f * wave), Offset(size.width * (i + 0.5f) / 4, size.height / 2))
                }
            }
        }
        Monitor(host, state)
    }
}

@Composable
private fun Phone(screen: @Composable (Modifier) -> Unit, modifier: Modifier) {
    Box(modifier.clip(RoundedCornerShape(18.dp)).background(Color(0xFF08060F)).border(1.5.dp, LitEdge, RoundedCornerShape(18.dp)).padding(5.dp)) { screen(Modifier.fillMaxWidth()) }
}

@Composable
private fun Monitor(host: GuideHost, state: LinkState) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Box(contentAlignment = Alignment.BottomEnd) {
            Box(
                Modifier.size(width = 128.dp, height = 82.dp).clip(RoundedCornerShape(14.dp)).background(Color(0xFF08060F)).border(1.5.dp, LitEdge, RoundedCornerShape(14.dp)).padding(5.dp)
                    .clip(RoundedCornerShape(10.dp)).background(host.hue.brush),
                contentAlignment = Alignment.Center,
            ) { Icon(if (state == LinkState.ON) Icons.Rounded.SportsEsports else host.icon, null, tint = Color.White, modifier = Modifier.size(42.dp)) }
            if (state == LinkState.ON) Box(Modifier.offset(8.dp, 8.dp).size(30.dp).clip(CircleShape).background(Color(0xFF34D399)), contentAlignment = Alignment.Center) {
                Icon(Icons.Rounded.Check, null, tint = Color(0xFF06281C), modifier = Modifier.size(22.dp))
            }
        }
        Box(Modifier.size(width = 14.dp, height = 12.dp).background(Color(0xFF2A2540)))
        Box(Modifier.size(width = 54.dp, height = 6.dp).clip(PillShape).background(Color(0xFF3A3454)))
    }
}

// ---------------------------------------------------------------- scenes

@Composable
private fun Places(wide: Boolean, phone: @Composable (Modifier) -> Unit, onPick: (GuideHost) -> Unit) {
    val rows: @Composable (Modifier) -> Unit = { m ->
        Column(m, verticalArrangement = Arrangement.spacedBy(12.dp)) {
            val order = listOf(listOf(GuideHost.WINDOWS, GuideHost.LINUX), listOf(GuideHost.SWITCH, GuideHost.ANDROID_TV, GuideHost.MAC))
            order.forEach { row ->
                Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    row.forEach { h -> BigBlock(h.icon, h.hue, str(h.shortLabel), Modifier.weight(1f).fillMaxHeight()) { onPick(h) } }
                }
            }
        }
    }
    val heading: @Composable () -> Unit = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Big(str(R.string.setup_welcome_title))
            Small(str(R.string.setup_where))
        }
    }
    if (wide) Row(Modifier.fillMaxSize().padding(bottom = 8.dp), horizontalArrangement = Arrangement.spacedBy(28.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(0.7f), verticalArrangement = Arrangement.spacedBy(20.dp)) {
            Phone(phone, Modifier.fillMaxWidth())
            heading()
        }
        rows(Modifier.weight(1.3f).fillMaxHeight())
    } else Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(20.dp)) {
        Phone(phone, Modifier.fillMaxWidth())
        heading()
        rows(Modifier.weight(1f).fillMaxWidth())
    }
}

private val GuideHost.shortLabel get() = if (this == GuideHost.SWITCH) R.string.guide_switch else label

/** Hosts with two equal ways of connecting (the Switch). */
@Composable
private fun Ways(plan: GuidePlan, wide: Boolean, onPick: (Int) -> Unit) {
    Column(Modifier.fillMaxSize().padding(bottom = 8.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
        Big(str(R.string.setup_play_on, str(plan.host.label)))
        val blocks: @Composable (Int, Modifier) -> Unit = { i, m ->
            val link = plan.routes[i].link
            BigBlock(link.icon, if (link == GuideLink.BLUETOOTH) Hue.BLUE else Hue.TEAL, link.label, m, caption = str(plan.routes[i].title).substringAfter(", ").replaceFirstChar { it.uppercase() }) { onPick(i) }
        }
        if (wide) Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) { plan.routes.indices.forEach { blocks(it, Modifier.weight(1f).fillMaxHeight()) } }
        else plan.routes.indices.forEach { blocks(it, Modifier.weight(1f).fillMaxWidth()) }
    }
}

/** Getting the companion onto the computer; what that system needs is said in one line. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Install(host: GuideHost, wide: Boolean, phone: @Composable (Modifier) -> Unit, onReady: () -> Unit, onBluetooth: () -> Unit) {
    val context = LocalContext.current
    Scene(wide, { Picture(host, phone, LinkState.OFF, Icons.Rounded.Download) }) {
        Big(str(R.string.guide_install))
        Column(Modifier.fillMaxWidth().glass(RoundedCornerShape(20.dp)).padding(start = 18.dp, end = 10.dp, top = 6.dp, bottom = 6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                SelectionContainer(Modifier.weight(1f)) {
                    Text(RELEASES_SHOWN, color = LocalPalette.current.text, fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
                }
                TextButton(onClick = { copyLink(context) }, contentPadding = PaddingValues(8.dp), modifier = Modifier.width(44.dp)) { Icon(Icons.Rounded.ContentCopy, str(R.string.setup_copy), tint = AccentBright, modifier = Modifier.size(20.dp)) }
                TextButton(onClick = { shareLink(context) }, contentPadding = PaddingValues(8.dp), modifier = Modifier.width(44.dp)) { Icon(Icons.Rounded.Share, str(R.string.setup_share), tint = AccentBright, modifier = Modifier.size(20.dp)) }
            }
        }
        Small(str(if (host == GuideHost.LINUX) R.string.guide_linux_open else R.string.setup_win_prepare))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Primary(str(R.string.guide_installed), onClick = onReady)
            Box(Modifier.height(54.dp), contentAlignment = Alignment.Center) { Chip(Icons.Rounded.Bluetooth, str(R.string.guide_bluetooth_only), onClick = onBluetooth) }
        }
    }
}

/** Looks for the companion by itself; the computers that answer turn into buttons. */
@Composable
private fun Connect(host: GuideHost, wide: Boolean, phone: @Composable (Modifier) -> Unit, c: GuideConnection, onCable: () -> Unit) {
    val ready = c.targets.filter { it.ready }
    // The computer on the cable also answers over Wi-Fi: once is enough, and the cable is faster.
    val wired = ready.firstOrNull { it is PlayTarget.Cable }?.name.orEmpty()
    val found = ready.filterNot { it is PlayTarget.Network && wired.isNotEmpty() && it.name == wired }
    val state = if (c.connected || found.isNotEmpty()) LinkState.ON else LinkState.SEARCHING
    val first = found.firstOrNull()
    Scene(wide, { Picture(host, phone, if (c.trying != null) LinkState.SEARCHING else state, if (first is PlayTarget.Cable) Icons.Rounded.Usb else Icons.Rounded.Wifi) }) {
        when {
            c.connected -> {
                Big(str(R.string.guide_connected))
                Primary(str(R.string.nav_play), Icons.Rounded.PlayArrow, c.onPlay)
            }
            c.trying != null -> Big(str(R.string.connecting_to, c.trying))
            found.isNotEmpty() -> {
                Big(str(R.string.guide_found))
                if (c.error.isNotEmpty()) Text(c.error, color = Color(0xFFFF8FA3), fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
                found.take(3).forEachIndexed { i, t ->
                    val name = t.name.ifEmpty { str(R.string.play_this_pc) }
                    val icon = if (t is PlayTarget.Cable) Icons.Rounded.Usb else Icons.Rounded.Wifi
                    if (i == 0) Primary(name, icon) { c.onConnect(t) } else Chip(icon, name) { c.onConnect(t) }
                }
            }
            else -> {
                Big(str(R.string.guide_searching))
                Hint(Icons.Rounded.Computer, str(R.string.guide_open_companion))
                Hint(Icons.Rounded.Wifi, str(R.string.guide_same_wifi))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Chip(Icons.Rounded.Usb, str(R.string.guide_cable), onClick = onCable)
                    Chip(Icons.Rounded.QrCodeScanner, str(R.string.scan_qr), onClick = c.onScan)
                }
            }
        }
    }
}

/** What the phone itself can tell about the cable. */
private data class CableState(val plugged: Boolean, val developer: Boolean, val debugging: Boolean)

private fun cableState(context: Context): CableState {
    val usb = context.registerReceiver(null, android.content.IntentFilter("android.hardware.usb.action.USB_STATE"))
    fun on(name: String) = android.provider.Settings.Global.getInt(context.contentResolver, name, 0) == 1
    return CableState(
        usb?.getBooleanExtra("connected", false) == true,
        on(android.provider.Settings.Global.DEVELOPMENT_SETTINGS_ENABLED), on(android.provider.Settings.Global.ADB_ENABLED),
    )
}

/**
 * The cable, step by step, each one ticked as the phone sees it done. With a Linux companion it is only
 * plugging in and accepting; elsewhere, or if that does not work, the phone needs USB debugging.
 */
@Composable
private fun CableSteps(host: GuideHost, wide: Boolean, phone: @Composable (Modifier) -> Unit, c: GuideConnection) {
    val context = LocalContext.current
    var now by remember { mutableStateOf(cableState(context)) }
    LaunchedEffect(Unit) { while (true) { now = cableState(context); kotlinx.coroutines.delay(700) } }
    var debugging by rememberSaveable { mutableStateOf(host != GuideHost.LINUX) }
    val cable = c.targets.firstOrNull { it is PlayTarget.Cable }
    val state = if (c.connected || cable != null) LinkState.ON else if (now.plugged) LinkState.SEARCHING else LinkState.OFF
    Scene(wide, { Picture(host, phone, state, Icons.Rounded.Usb) }) {
        when {
            c.connected -> {
                Big(str(R.string.guide_connected))
                Primary(str(R.string.nav_play), Icons.Rounded.PlayArrow, c.onPlay)
            }
            cable != null -> {
                Big(str(R.string.guide_found))
                if (c.error.isNotEmpty()) Text(c.error, color = Color(0xFFFF8FA3), fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
                Primary(cable.name.ifEmpty { str(R.string.play_this_pc) }, Icons.Rounded.Usb) { c.onConnect(cable) }
            }
            else -> {
                fun open(action: String) { runCatching { context.startActivity(Intent(action)) } }
                Big(str(R.string.guide_cable))
                if (debugging) Small(str(R.string.cable_wifi_easier))
                val steps = buildList {
                    add(CableStep(str(R.string.cable_plug), now.plugged))
                    if (debugging) {
                        add(CableStep(str(R.string.cable_developer), now.developer) { open(android.provider.Settings.ACTION_DEVICE_INFO_SETTINGS) })
                        add(CableStep(str(R.string.cable_debugging), now.debugging) { open(android.provider.Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS) })
                        add(CableStep(str(R.string.cable_allow), false))
                    } else add(CableStep(str(R.string.cable_ok), false))
                }
                val current = steps.indexOfFirst { !it.done }
                Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    steps.forEachIndexed { i, step -> CableRow(i + 1, step, i == current) }
                }
                if (!debugging) Chip(Icons.Rounded.Usb, str(R.string.cable_nothing)) { debugging = true }
            }
        }
    }
}

private class CableStep(val text: String, val done: Boolean, val open: (() -> Unit)? = null)

@Composable
private fun CableRow(number: Int, step: CableStep, current: Boolean) {
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Box(Modifier.size(28.dp).clip(CircleShape).background(if (step.done) Color(0xFF34D399) else if (current) Accent else Color(0x33FFFFFF)), contentAlignment = Alignment.Center) {
            if (step.done) Icon(Icons.Rounded.Check, null, tint = Color(0xFF06281C), modifier = Modifier.size(20.dp))
            else Text("$number", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Black, fontFamily = Rounded)
        }
        Text(step.text, Modifier.weight(1f), color = if (current) LocalPalette.current.text else LocalPalette.current.muted, fontSize = 15.sp, lineHeight = 20.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
        if (current && step.open != null) Chip(Icons.Rounded.Settings, str(R.string.cable_open), onClick = step.open)
    }
}

@Composable
private fun Hint(icon: ImageVector, text: String) {
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Icon(icon, null, tint = AccentBright, modifier = Modifier.size(22.dp))
        Small(text)
    }
}

/** The phone as a Bluetooth controller: turned on, made visible and paired without leaving the guide. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Pair(host: GuideHost, way: GuideRoute, wide: Boolean, phone: @Composable (Modifier) -> Unit, bt: BluetoothPanel) {
    val profile = if (host == GuideHost.SWITCH) SwitchProProfile.ID else GenericGamepadProfile.ID
    val on = bt.active && bt.profileId == profile
    Scene(wide, { Picture(host, phone, if (on) LinkState.SEARCHING else LinkState.OFF, Icons.Rounded.Bluetooth) }) {
        if (!on) {
            Big(str(R.string.guide_bluetooth))
            way.note?.let { Small(str(it)) }
            if (!bt.active && bt.status.isNotEmpty()) Text(bt.status, color = Color(0xFFFF8FA3), fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
            Primary(str(R.string.bt_enable), Icons.Rounded.Bluetooth) {
                if (bt.profileId != profile) bt.onProfile(profile)
                if (!bt.active) bt.onStart()
            }
        } else {
            Text(str(way.steps.last().text), color = LocalPalette.current.text, fontSize = 20.sp, lineHeight = 27.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp), itemVerticalAlignment = Alignment.CenterVertically) {
                Primary(str(R.string.bt_visible), Icons.Rounded.Visibility, bt.onVisible)
                bt.pairedHosts.take(3).forEach { (address, name) -> Chip(Icons.Rounded.Bluetooth, name) { bt.onConnect(address) } }
            }
        }
    }
}

/** One instruction of a way that is not solved inside the guide. */
@Composable
private fun Instruction(host: GuideHost, way: GuideRoute, n: Int, wide: Boolean, phone: @Composable (Modifier) -> Unit, onNext: () -> Unit) {
    val step = way.steps[n]
    val link = way.link
    Scene(wide, { Picture(host, phone, if (n == way.steps.lastIndex) LinkState.ON else LinkState.SEARCHING, link.icon) }) {
        Text(
            str(step.text, *step.args.map { str(it) }.toTypedArray()), color = LocalPalette.current.text,
            fontSize = 20.sp, lineHeight = 27.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded,
        )
        if (step.download) SelectionContainer { Text(RELEASES_SHOWN, color = AccentBright, fontSize = 15.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded) }
        if (n == way.steps.lastIndex) Primary(str(R.string.setup_go, link.label), link.icon, onNext) else Primary(str(R.string.guide_next), onClick = onNext)
    }
}

private fun shareLink(context: Context) {
    val send = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, RELEASES_URL)
    runCatching { context.startActivity(Intent.createChooser(send, null)) }
}

private fun copyLink(context: Context) {
    val clipboard = context.getSystemService(ClipboardManager::class.java) ?: return
    clipboard.setPrimaryClip(ClipData.newPlainText("Mobilepad", RELEASES_URL))
    // Android 13 and later confirm a copy by themselves.
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) Toast.makeText(context, str(R.string.setup_copied), Toast.LENGTH_SHORT).show()
}
