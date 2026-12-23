package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.QrCodeScanner
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.Usb
import androidx.compose.material.icons.rounded.Wifi
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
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
    is PlayTarget.Network -> if (ready) str(R.string.play_by_wifi) else str(R.string.play_no_answer)
}

private val PlayTarget.icon: ImageVector get() = if (this is PlayTarget.Cable) Icons.Rounded.Usb else Icons.Rounded.Wifi
private val PlayTarget.hue: Hue get() = if (!ready) Hue.SLATE else if (this is PlayTarget.Cable) Hue.ORANGE else Hue.TEAL

/** The player's own controller beside the one thing to do next. */
@Composable
internal fun PlayDetail(wide: Boolean, play: PlayPanel, c: ControllerPanel, onScan: () -> Unit, searching: Boolean, onSearch: () -> Unit) {
    val screen = rememberPresetScreen()
    val picture: @Composable (Modifier) -> Unit = { m ->
        c.style?.let { ControllerPreview(it, m, layout = c.layout, screen = screen.landscape, onClick = play.onOpen) }
    }
    if (wide) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
            picture(Modifier.weight(0.8f))
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(8.dp)) { Next(play, onScan, searching, onSearch) }
        }
    } else {
        Next(play, onScan, searching, onSearch)
        picture(Modifier.fillMaxWidth())
    }
}

@Composable
private fun Next(play: PlayPanel, onScan: () -> Unit, searching: Boolean, onSearch: () -> Unit) {
    if (play.error.isNotEmpty() && play.kind != StatusKind.CONNECTED && play.kind != StatusKind.BUSY)
        Text(play.error, color = Danger, fontSize = 13.sp, lineHeight = 17.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
    val best = play.targets.firstOrNull()
    when {
        play.kind == StatusKind.CONNECTED -> {
            PlayButton(str(R.string.play_open), listOfNotNull(play.peer.ifEmpty { null }, linkWords(play.link), play.rttMs?.let(::latencyWords)).joinToString(" · "),
                Icons.Rounded.SportsEsports, play.onOpen)
            play.games.forEach { g -> GameRow(Icons.Rounded.PlayArrow, Hue.VIOLET, g.name, "") { play.onGame(g) } }
            TextButton(onClick = play.onDisconnect) { Text(str(R.string.play_disconnect), color = Danger) }
        }
        play.kind == StatusKind.BUSY -> {
            Row(Modifier.height(48.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Dot(statusColor(StatusKind.BUSY), 10.dp)
                Text(str(R.string.connecting_to, play.peer), color = Ink, fontSize = 16.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
            }
            OutlinedButton(onClick = play.onDisconnect, modifier = Modifier.fillMaxWidth()) { Text(str(R.string.cancel)) }
        }
        best != null -> {
            val name = best.knownName()
            PlayButton(if (name != null) str(R.string.play_on, name) else str(R.string.nav_play), best.how(), best.icon, play.onPlay)
            play.targets.drop(1).forEach { t -> GameRow(t.icon, t.hue, t.knownName().orEmpty(), t.how()) { play.onTarget(t) } }
        }
        else -> {
            PlayButton(str(R.string.scan_qr), "", Icons.Rounded.QrCodeScanner, onScan)
            OutlinedButton(onClick = onSearch, enabled = !searching, modifier = Modifier.fillMaxWidth().height(46.dp)) {
                Icon(Icons.Rounded.Search, null, Modifier.size(20.dp))
                Text(str(if (searching) R.string.searching else R.string.search), Modifier.padding(start = 8.dp), maxLines = 1)
            }
            Note(str(R.string.play_nothing_note))
        }
    }
}

/** The violet of the round button, wide enough to say where it leads. */
@Composable
private fun PlayButton(label: String, note: String, icon: ImageVector, onClick: () -> Unit) {
    val shape = RoundedCornerShape(20.dp)
    Row(
        Modifier.fillMaxWidth().shadow(10.dp, shape, ambientColor = Accent, spotColor = Accent).clip(shape)
            .background(Brush.linearGradient(listOf(Color(0xFFA77BFF), Color(0xFF6A2BE8))))
            .border(1.dp, Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.4f), Color.Transparent)), shape)
            .clickable(role = Role.Button, onClick = onClick).heightIn(min = 60.dp).padding(horizontal = 16.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Icon(icon, null, tint = Color.White, modifier = Modifier.size(28.dp))
        Column(Modifier.weight(1f)) {
            Text(label, color = Color.White, fontSize = 17.sp, lineHeight = 21.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (note.isNotEmpty()) Text(note, color = Color.White.copy(alpha = 0.85f), fontSize = 12.sp, lineHeight = 15.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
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
