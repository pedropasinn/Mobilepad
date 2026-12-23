package io.github.pedropasinn.mobilepad.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.macro.MacroConfig
import io.github.pedropasinn.mobilepad.motion.AxisPreset
import io.github.pedropasinn.mobilepad.net.PcLauncher
import io.github.pedropasinn.mobilepad.str
import io.github.pedropasinn.mobilepad.ui.editor.MacroRow
import io.github.pedropasinn.mobilepad.ui.editor.WheelRow

/** Pages of the pause menu: the first one, and one for each choice that needs room. */
enum class PausePage { MAIN, LAYOUTS, GAMES, MACROS }

/** One big block of the first page. [picture]: drawn instead of the icon. */
private class Block(
    val icon: ImageVector,
    val hue: Hue,
    val label: String,
    val picture: (@Composable (Modifier) -> Unit)? = null,
    val onClick: () -> Unit,
)

/**
 * Pause screen of a game: resume is the biggest thing on it, the rest are blocks a thumb cannot miss,
 * and what is switched on and off mid-game sits in one row below. Choices with many options (layouts,
 * games, macros) open a page of their own; back returns to the first one.
 */
@Composable
internal fun PauseMenu(
    status: String,
    statusKind: StatusKind,
    a: MenuActions,
    macros: MacroConfig?,
    onEditMacros: (() -> Unit)?,
    onOpenWheel: ((String) -> Unit)?,
    onEditLayout: (() -> Unit)?,
    onSwapLayout: (() -> Unit)?,
    games: List<PcLauncher>,
    onGame: (PcLauncher) -> Unit,
    preview: @Composable (Modifier) -> Unit,
    layouts: @Composable () -> Unit,
    onClose: () -> Unit,
    startPage: PausePage = PausePage.MAIN,
) {
    var page by rememberSaveable { mutableStateOf(startPage) }
    BackHandler(enabled = page != PausePage.MAIN) { page = PausePage.MAIN }
    val edit = onEditLayout?.let { { onClose(); it() } }
    BoxWithConstraints(
        Modifier.fillMaxSize()
            .background(Color(0xF00B0818))
            .drawBehind {
                drawRect(Brush.radialGradient(listOf(Color(0x667B3FF2), Color.Transparent), Offset(size.width * 0.12f, size.height * 0.1f), size.maxDimension * 0.55f))
                drawRect(Brush.radialGradient(listOf(Color(0x3300A3B8), Color.Transparent), Offset(size.width, size.height), size.maxDimension * 0.5f))
            }
            // A tap beside the blocks must neither reach the controls below nor close the menu.
            .clickable(remember { MutableInteractionSource() }, indication = null) {},
    ) {
        val wide = maxWidth > maxHeight
        val margin = if (wide) PaddingValues(horizontal = 28.dp, vertical = 18.dp) else PaddingValues(horizontal = 18.dp, vertical = 28.dp)
        AnimatedContent(
            page, Modifier.fillMaxSize().safeDrawingPadding().padding(margin), label = "pause",
            transitionSpec = { (fadeIn() + scaleIn(initialScale = 0.96f)) togetherWith fadeOut() },
        ) { shown ->
            when (shown) {
                PausePage.MAIN -> {
                    val blocks = buildList {
                        onSwapLayout?.let { add(Block(Icons.Rounded.SwapHoriz, Hue.ORANGE, str(R.string.layout_swap)) { onClose(); it() }) }
                        if (games.isNotEmpty()) add(Block(Icons.Rounded.SportsEsports, Hue.TEAL, str(R.string.pause_games)) { page = PausePage.GAMES })
                        add(Block(Icons.Rounded.Dashboard, Hue.BLUE, str(R.string.menu_layouts), preview) { page = PausePage.LAYOUTS })
                        // Always four blocks where possible: editing is also a button of the layouts page.
                        if (size < 3) edit?.let { add(Block(Icons.Rounded.OpenWith, Hue.VIOLET, str(R.string.layout_edit), onClick = it)) }
                        add(Block(Icons.Rounded.AutoAwesome, Hue.ROSE, str(R.string.nav_macros_short)) { page = PausePage.MACROS })
                    }
                    if (wide) Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Title(str(R.string.pause_title))
                            Status(status, statusKind, Modifier.weight(1f))
                            Exits(a, statusKind, onClose)
                        }
                        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                            Resume(Modifier.weight(0.8f).fillMaxHeight(), onClose)
                            Blocks(blocks, Modifier.weight(1.6f).fillMaxHeight())
                        }
                        Toggles(a)
                    } else Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
                        Column {
                            Title(str(R.string.pause_title))
                            Status(status, statusKind)
                        }
                        Resume(Modifier.fillMaxWidth().height(150.dp), onClose)
                        Blocks(blocks, Modifier.weight(1f).fillMaxWidth())
                        Toggles(a)
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Exits(a, statusKind, onClose) }
                    }
                }
                PausePage.LAYOUTS -> Page(str(R.string.menu_layouts), { page = PausePage.MAIN }, action = {
                    edit?.let { Chip(Icons.Rounded.OpenWith, str(R.string.layout_edit), onClick = it) }
                }) { FadingColumn(Modifier.fillMaxSize(), spacing = 10.dp) { layouts() } }
                PausePage.GAMES -> Page(str(R.string.pause_games), { page = PausePage.MAIN }) {
                    Games(games, if (wide) 3 else 1) { onClose(); onGame(it) }
                }
                PausePage.MACROS -> Page(str(R.string.nav_macros_short), { page = PausePage.MAIN }, action = {
                    onEditMacros?.let { Chip(Icons.Rounded.Edit, str(R.string.menu_macros_edit)) { onClose(); it() } }
                }) { FadingColumn(Modifier.fillMaxSize(), spacing = 8.dp) { MacroReference(macros, onOpenWheel?.let { open -> { id: String -> onClose(); open(id) } }) } }
            }
        }
    }
}

@Composable
private fun Title(text: String) = Text(text, color = Color.White, fontSize = 30.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 1)

@Composable
private fun Status(text: String, kind: StatusKind, modifier: Modifier = Modifier) {
    Row(modifier.padding(start = 6.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Dot(statusColor(kind), 8.dp)
        Text(text, color = LocalPalette.current.muted, fontSize = 14.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** The two ways out: they stay apart from the blocks, away from a hurried thumb. */
@Composable
private fun Exits(a: MenuActions, kind: StatusKind, onClose: () -> Unit) {
    Chip(Icons.Rounded.Home, str(R.string.menu_home)) { onClose(); a.onHome() }
    if (kind != StatusKind.IDLE) Chip(Icons.Rounded.LinkOff, str(R.string.play_disconnect), tint = Color(0xFFFF8FA3)) { onClose(); a.onDisconnect() }
}

/** Shrinks a little under the finger, like the controller's own buttons. */
@Composable
internal fun Modifier.press(onClick: () -> Unit): Modifier {
    val source = remember { MutableInteractionSource() }
    val down by source.collectIsPressedAsState()
    val scale by animateFloatAsState(if (down) 0.96f else 1f, label = "press")
    return graphicsLayer { scaleX = scale; scaleY = scale }.clickable(source, indication = null, onClick = onClick)
}

internal val BlockShape = RoundedCornerShape(26.dp)
internal val LitEdge = Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.45f), Color.White.copy(alpha = 0.06f)))

@Composable
private fun Resume(modifier: Modifier, onClick: () -> Unit) {
    Box(
        modifier.press(onClick).clip(BlockShape)
            .background(Brush.linearGradient(listOf(Color(0xFFA77BFF), Color(0xFF6A2BE8))))
            .drawBehind {
                // Rings around the play button, cut by the edge of the block.
                for (r in 1..3) drawCircle(Color.White.copy(alpha = 0.07f), size.minDimension * (0.28f + 0.17f * r), Offset(size.width / 2, size.height * 0.42f))
            }
            .border(1.5.dp, LitEdge, BlockShape),
    ) {
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val disc = (maxHeight * 0.36f).coerceIn(56.dp, 96.dp)
            Box(Modifier.align(Alignment.TopCenter).padding(top = maxHeight * 0.42f - disc / 2).size(disc).clip(CircleShape).background(Color.White), contentAlignment = Alignment.Center) {
                Icon(Icons.Rounded.PlayArrow, null, tint = Color(0xFF6A2BE8), modifier = Modifier.size(disc * 0.68f))
            }
            Text(
                str(R.string.menu_resume), color = Color.White, fontSize = 22.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 1,
                modifier = Modifier.align(Alignment.BottomCenter).padding(bottom = 14.dp),
            )
        }
    }
}

@Composable
private fun Blocks(blocks: List<Block>, modifier: Modifier) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        blocks.chunked(2).forEach { pair ->
            Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                pair.forEach { b -> BigBlock(b.icon, b.hue, b.label, Modifier.weight(1f).fillMaxHeight(), picture = b.picture, onClick = b.onClick) }
            }
        }
    }
}

/**
 * A choice as a big coloured block: icon on top, name (and a short [caption]) at the bottom.
 * [on]: it can be switched on and off right there, and is lit while on.
 */
@Composable
internal fun BigBlock(
    icon: ImageVector, hue: Hue, label: String, modifier: Modifier, caption: String = "", captionLines: Int = 1,
    on: Boolean? = null, onSwitch: (Boolean) -> Unit = {},
    picture: (@Composable (Modifier) -> Unit)? = null, onClick: () -> Unit,
) {
    val lit = if (on == true) 1.4f else 1f
    BoxWithConstraints(
        modifier.press(onClick).clip(BlockShape)
            .background(Color(0xFF1D1830))
            .background(Brush.linearGradient(listOf(hue.top.copy(alpha = 0.42f * lit), hue.bottom.copy(alpha = 0.16f * lit))))
            .border(1.5.dp, LitEdge, BlockShape).padding(horizontal = 12.dp, vertical = 14.dp),
    ) {
        // A low block has its icon beside the name instead of above it.
        val low = maxHeight < 68.dp
        val twoLines = maxHeight > 90.dp
        val notes = if (maxHeight > 100.dp) captionLines else 1
        val words: @Composable (Modifier) -> Unit = { m ->
            Column(m) {
                Text(label, color = Color.White, fontSize = if (low) 14.sp else 17.sp, lineHeight = if (low) 17.sp else 21.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded,
                    maxLines = if (twoLines || low) 2 else 1, overflow = TextOverflow.Ellipsis)
                if (caption.isNotEmpty()) Text(caption, color = Color.White.copy(alpha = 0.72f), fontSize = 12.sp, lineHeight = 15.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded,
                    maxLines = notes, overflow = TextOverflow.Ellipsis)
            }
        }
        if (picture != null) picture(Modifier.align(Alignment.TopEnd).fillMaxWidth(0.52f))
        if (low) Row(Modifier.align(Alignment.CenterStart), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            IconTile(icon, hue, 34.dp)
            words(Modifier)
        } else {
            IconTile(icon, hue, if (caption.isNotEmpty() && !twoLines) 36.dp else 46.dp)
            words(Modifier.align(Alignment.BottomStart))
        }
        if (on != null) Box(Modifier.align(Alignment.TopEnd)) { AppSwitch(on, onSwitch) }
    }
}

/** What is switched mid-game: lit in violet while on. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Toggles(a: MenuActions) {
    FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        a.onRumble?.let { Chip(Icons.Rounded.Vibration, str(R.string.menu_rumble), a.rumble, onClick = it) }
        a.onAuxScreen?.let { Chip(Icons.Rounded.Tv, str(R.string.menu_aux), a.auxScreen, onClick = it) }
        a.onSteering?.let { Chip(Icons.Rounded.ScreenRotation, str(R.string.pause_tilt), a.steering, onClick = it) }
        a.onMotionSensor?.let { Chip(Icons.Rounded.Sensors, str(R.string.pause_motion), a.motionSensor, onClick = it) }
        a.axisPreset?.let { preset ->
            Segmented(
                listOf(AxisPreset.KART to str(R.string.menu_axes_kart), AxisPreset.CAPPY to str(R.string.menu_axes_cappy)),
                preset, a.onAxisPreset, Modifier.width(180.dp),
            )
        }
        if (a.steering || a.motionSensor) Chip(Icons.Rounded.CenterFocusStrong, str(R.string.menu_recenter), onClick = a.onRecenter)
    }
}

/** Pill with an icon. [on]: null for a plain action, else a switch. */
@Composable
internal fun Chip(icon: ImageVector, label: String, on: Boolean? = null, tint: Color = Color.White, onClick: () -> Unit) {
    val fill by animateColorAsState(if (on == true) Accent else Color(0x1FFFFFFF), label = "chip")
    Row(
        Modifier.press(onClick).height(44.dp).clip(PillShape).background(fill).border(1.dp, LitEdge, PillShape).padding(start = 14.dp, end = 18.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        val ink = if (on == false) LocalPalette.current.muted else tint
        Icon(icon, null, tint = ink, modifier = Modifier.size(20.dp))
        Text(label, color = ink, fontSize = 14.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1)
    }
}

/** A choice with room for its options: back and title on top, [action] at the end of the line. */
@Composable
private fun Page(title: String, onBack: () -> Unit, action: @Composable () -> Unit = {}, content: @Composable () -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            RoundIconButton(Icons.AutoMirrored.Rounded.ArrowBack, str(R.string.back), onBack)
            Box(Modifier.weight(1f)) { Title(title) }
            action()
        }
        Box(Modifier.weight(1f).fillMaxWidth()) { content() }
    }
}

internal val SystemHues = listOf(Hue.VIOLET, Hue.ORANGE, Hue.TEAL, Hue.BLUE, Hue.ROSE)

/** "Name (3DS)" as the name and the console, as the companion lists it. */
internal fun splitGame(name: String): Pair<String, String> {
    val open = if (name.endsWith(')')) name.lastIndexOf(" (") else -1
    return if (open > 0) name.substring(0, open) to name.substring(open + 2, name.length - 1) else name to ""
}

@Composable
internal fun Games(games: List<PcLauncher>, columns: Int, onGame: (PcLauncher) -> Unit) {
    val systems = games.map { splitGame(it.name).second }.filter { it.isNotEmpty() }.distinct()
    FadingColumn(Modifier.fillMaxSize(), spacing = 12.dp) {
        games.chunked(columns).forEach { row ->
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                row.forEach { game ->
                    val (name, system) = splitGame(game.name)
                    val hue = if (system.isEmpty()) Hue.VIOLET else SystemHues[systems.indexOf(system) % SystemHues.size]
                    Row(
                        Modifier.weight(1f).height(78.dp).press { onGame(game) }.clip(BlockShape).background(Color(0xFF1D1830))
                            .background(Brush.horizontalGradient(listOf(hue.top.copy(alpha = 0.34f), hue.bottom.copy(alpha = 0.10f))))
                            .border(1.dp, LitEdge, BlockShape).padding(horizontal = 14.dp),
                        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp),
                    ) {
                        IconTile(Icons.Rounded.SportsEsports, hue, 44.dp)
                        Column {
                            Text(name, color = Color.White, fontSize = 15.sp, lineHeight = 18.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            if (system.isNotEmpty()) Text(system, color = LocalPalette.current.muted, fontSize = 12.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1)
                        }
                    }
                }
                repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
            }
        }
    }
}

/** What each macro and wheel does, to look up mid-game; a wheel can be opened from here. */
@Composable
private fun MacroReference(config: MacroConfig?, onOpenWheel: ((String) -> Unit)?) {
    if (config == null || (config.macros.isEmpty() && config.radials.isEmpty())) {
        Note(str(R.string.no_macros))
        return
    }
    if (config.radials.isNotEmpty()) SectionLabel(str(R.string.wheels))
    config.radials.values.forEach { menu -> WheelRow(menu, config, onOpenWheel?.let { open -> { open(menu.id) } }) }
    if (config.macros.isNotEmpty()) SectionLabel(str(R.string.nav_macros_short))
    config.macros.forEach { MacroRow(it) }
}
