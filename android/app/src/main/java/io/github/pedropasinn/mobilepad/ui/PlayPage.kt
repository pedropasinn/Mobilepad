package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.Apps
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ErrorOutline
import androidx.compose.material.icons.rounded.LinkOff
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.QrCodeScanner
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.Usb
import androidx.compose.material.icons.rounded.Wifi
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.net.KnownHosts
import io.github.pedropasinn.mobilepad.net.PcLauncher
import io.github.pedropasinn.mobilepad.net.PlayTarget
import io.github.pedropasinn.mobilepad.str
import kotlin.math.roundToInt

/** What the Play entry shows and does. */
class PlayPanel(
    val kind: StatusKind,
    val link: Link,
    /** Connected: the other side's name. Connecting: the one being tried. */
    val peer: String,
    /** Round trip measured by the PC, once connected; null over Bluetooth or with an older companion. */
    val rttMs: Float?,
    /** Why the last attempt did not work; "" none. */
    val error: String,
    /** What can be played on, best first (see [PlayTarget.rank]). */
    val targets: List<PlayTarget>,
    val games: List<PcLauncher>,
    /** Connects to the best target; the controller opens when it is up. */
    val onPlay: () -> Unit,
    val onTarget: (PlayTarget) -> Unit,
    /** Shows the controller as it is, connected or not. */
    val onOpen: () -> Unit,
    /** Ends the connection, or the attempt under way. */
    val onDisconnect: () -> Unit,
    val onGame: (PcLauncher) -> Unit,
) {
    /** The round button: back to the game, or into it when a computer is ready, else just the controller. */
    fun onBigButton() = if (kind != StatusKind.CONNECTED && kind != StatusKind.BUSY && targets.any { it.ready }) onPlay() else onOpen()
}

/** The link in one word, for a status line. */
internal fun linkWords(link: Link): String? = when (link) {
    Link.USB -> str(R.string.link_cable)
    Link.WIFI -> "Wi‑Fi"
    Link.BLUETOOTH -> "Bluetooth"
    Link.NONE -> null
}

/** "4 ms": whole milliseconds, "<1 ms" below one. */
internal fun latencyWords(ms: Float): String = if (ms < 1f) "<1 ms" else "${ms.roundToInt()} ms"

private fun PlayTarget.knownName(): String? = name.takeIf { it.isNotEmpty() && it != KnownHosts.UNNAMED } ?: (this as? PlayTarget.Network)?.host?.host

/** How a target is reached and whether it answers, in words. */
private fun PlayTarget.how(): String = when (this) {
    is PlayTarget.Cable -> str(R.string.play_by_cable)
    is PlayTarget.Bluetooth -> "Bluetooth"
    is PlayTarget.Network -> if (ready) str(R.string.play_by_wifi) else str(R.string.play_no_answer)
}

private val PlayTarget.icon: ImageVector get() = when (this) {
    is PlayTarget.Cable -> Icons.Rounded.Usb
    is PlayTarget.Bluetooth -> Icons.Rounded.Bluetooth
    is PlayTarget.Network -> Icons.Rounded.Wifi
}
private val PlayTarget.hue: Hue get() = if (!ready) Hue.SLATE else if (this is PlayTarget.Cable) Hue.ORANGE else if (this is PlayTarget.Bluetooth) Hue.BLUE else Hue.TEAL

internal const val GAMES_PAGE = "games"

/** What the big block of the first page says and does. */
private class Hero(val label: String, val note: String, val icon: ImageVector, val trouble: Boolean = false, val onClick: () -> Unit)

/**
 * First page: one big block with the player's own controller and the one thing to do next. Beside it,
 * the other computers and the ways to connect or, once connected, the games of the PC.
 */
@Composable
internal fun PlayHome(wide: Boolean, play: PlayPanel, c: ControllerPanel, items: List<PaneItem>, onScan: () -> Unit, onOpen: (String) -> Unit) {
    val busy = play.kind == StatusKind.BUSY
    val connected = play.kind == StatusKind.CONNECTED
    val best = play.targets.firstOrNull()
    val error = play.error.takeIf { it.isNotEmpty() && !busy && !connected }
    val hero = when {
        connected -> Hero(str(R.string.play_open), listOfNotNull(play.peer.ifEmpty { null }, linkWords(play.link), play.rttMs?.let(::latencyWords)).joinToString(" · "), Icons.Rounded.PlayArrow, onClick = play.onOpen)
        busy -> Hero(str(R.string.connecting_to, play.peer), str(R.string.cancel), Icons.Rounded.Close, onClick = play.onDisconnect)
        best != null -> Hero(best.knownName()?.let { str(R.string.play_on, it) } ?: str(R.string.nav_play), error ?: best.how(), Icons.Rounded.PlayArrow, error != null, play.onPlay)
        else -> Hero(str(R.string.scan_qr), error ?: str(R.string.play_nothing_note), Icons.Rounded.QrCodeScanner, error != null, onScan)
    }
    // The picture does what the block does, unless that is only setting up: then it shows the controller.
    val onPad = if (best != null || busy) hero.onClick else play.onOpen
    val others = play.targets.drop(1)
        // The same computer by another way is left to the pages of the ways, unless the best way just failed.
        .filter { error != null || it.knownName() != best?.knownName() }.take(2)
    val listed = others.isNotEmpty() && !busy && !connected
    val links = items.filter { it.key != GAMES_PAGE }
    val side: @Composable (Modifier) -> Unit = { m ->
        Column(m, verticalArrangement = Arrangement.spacedBy(12.dp)) {
            when {
                connected && play.games.isNotEmpty() -> {
                    GameBlocks(play, onOpen, Modifier.weight(1f).fillMaxWidth())
                    Chip(Icons.Rounded.LinkOff, str(R.string.play_disconnect), tint = Color(0xFFFF8FA3), onClick = play.onDisconnect)
                }
                connected -> {
                    PaneBlocks(links, 2, onOpen, Modifier.weight(1f).fillMaxWidth())
                    Chip(Icons.Rounded.LinkOff, str(R.string.play_disconnect), tint = Color(0xFFFF8FA3), onClick = play.onDisconnect)
                }
                !listed -> PaneBlocks(links, 2, onOpen, Modifier.weight(1f).fillMaxWidth())
                else -> {
                    others.forEach { t -> GameRow(t.icon, t.hue, t.knownName().orEmpty(), t.how()) { play.onTarget(t) } }
                    Row((if (wide) Modifier.weight(1f) else Modifier.height(112.dp)).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        links.forEach { LinkTile(it, Modifier.weight(1f).fillMaxHeight()) { it.tap(onOpen) } }
                    }
                }
            }
        }
    }
    if (wide) Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        HeroBlock(hero, c, onPad, Modifier.weight(1f).fillMaxHeight())
        side(Modifier.weight(1f).fillMaxHeight())
    } else Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        HeroBlock(hero, c, onPad, Modifier.weight(1f).fillMaxWidth())
        side(if (listed) Modifier.fillMaxWidth() else Modifier.weight(1f).fillMaxWidth())
    }
}

/** The violet of the round button, as large as the page allows. */
@Composable
private fun HeroBlock(h: Hero, c: ControllerPanel, onOpenPad: () -> Unit, modifier: Modifier) {
    val screen = rememberPresetScreen()
    Column(
        modifier.press(h.onClick).clip(BlockShape)
            .background(Brush.linearGradient(listOf(Color(0xFFA77BFF), Color(0xFF6A2BE8))))
            .drawBehind { for (r in 1..3) drawCircle(Color.White.copy(alpha = 0.06f), size.minDimension * (0.25f + 0.2f * r), Offset(size.width / 2, size.height * 0.38f)) }
            .border(1.5.dp, LitEdge, BlockShape).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
            c.style?.let { PhoneFrame { m -> ControllerPreview(it, m, layout = c.layout, screen = screen.landscape, onClick = onOpenPad) } }
        }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Column(Modifier.weight(1f)) {
                Text(h.label, color = Color.White, fontSize = 21.sp, lineHeight = 25.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    if (h.trouble) Icon(Icons.Rounded.ErrorOutline, null, tint = Color(0xFFFFD7A8), modifier = Modifier.size(17.dp))
                    Text(h.note, color = if (h.trouble) Color(0xFFFFE3C2) else Color.White.copy(alpha = 0.88f), fontSize = 13.sp, lineHeight = 17.sp, fontWeight = FontWeight.Bold,
                        fontFamily = Rounded, maxLines = 3, overflow = TextOverflow.Ellipsis)
                }
            }
            Box(Modifier.size(56.dp).clip(CircleShape).background(Color.White), contentAlignment = Alignment.Center) {
                Icon(h.icon, null, tint = Color(0xFF6A2BE8), modifier = Modifier.size(34.dp))
            }
        }
    }
}

/** The controller on a phone, as large as fits in the space it is given. */
@Composable
internal fun PhoneFrame(modifier: Modifier = Modifier, screen: @Composable (Modifier) -> Unit) {
    val ratio = rememberPresetScreen().landscape.let { it.width / it.height }
    val shape = RoundedCornerShape(20.dp)
    BoxWithConstraints(modifier) {
        val bezel = 12.dp
        val width = minOf(maxWidth, (maxHeight - bezel) * ratio + bezel)
        Box(Modifier.width(width).clip(shape).background(Color(0xFF08060F)).border(1.5.dp, LitEdge, shape).padding(bezel / 2)) { screen(Modifier.fillMaxWidth()) }
    }
}

/** A way to connect, small: icon over its name. */
@Composable
private fun LinkTile(item: PaneItem, modifier: Modifier, onClick: () -> Unit) {
    Column(
        modifier.press(onClick).glass(RoundedCornerShape(22.dp)).padding(4.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp, Alignment.CenterVertically),
    ) {
        IconTile(item.icon, item.hue, 42.dp)
        Text(item.title, color = Ink, fontSize = 12.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** Up to four blocks: the first games and, when there are more, the way to all of them. */
@Composable
private fun GameBlocks(play: PlayPanel, onOpen: (String) -> Unit, modifier: Modifier) {
    val shown = if (play.games.size <= 4) play.games else play.games.take(3)
    val systems = play.games.map { splitGame(it.name).second }.filter { it.isNotEmpty() }.distinct()
    PaneBlocks(
        shown.map { g ->
            val (name, system) = splitGame(g.name)
            PaneItem(g.id, Icons.Rounded.SportsEsports, if (system.isEmpty()) Hue.VIOLET else SystemHues[systems.indexOf(system) % SystemHues.size], name, system, onOpen = { play.onGame(g) })
        } + if (play.games.size > 4) listOf(PaneItem(GAMES_PAGE, Icons.Rounded.Apps, Hue.SLATE, str(R.string.home_all_games), play.games.size.toString(), onOpen = { onOpen(GAMES_PAGE) })) else emptyList(),
        2, onOpen, modifier,
    )
}

/** One line of a list: a computer, a game of the PC. */
@Composable
internal fun GameRow(icon: ImageVector, hue: Hue, title: String, note: String, onClick: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().glass(RoundedCornerShape(16.dp)).clickable(role = Role.Button, onClick = onClick)
            .heightIn(min = 48.dp).padding(horizontal = 10.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        IconTile(icon, hue, 30.dp)
        Text(title, color = Ink, fontSize = 14.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 2, lineHeight = 17.sp,
            overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        if (note.isNotEmpty()) Text(note, color = Muted, fontSize = 12.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1)
    }
}
