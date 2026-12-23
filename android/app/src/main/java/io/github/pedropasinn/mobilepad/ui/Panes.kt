package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.ScrollState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/**
 * Fades the content out at an edge while more of it lies beyond: a cue that the area scrolls, so
 * nothing looks complete when it is not.
 */
fun Modifier.scrollFade(state: ScrollState, edge: Dp = 28.dp): Modifier = this
    .graphicsLayer { compositingStrategy = CompositingStrategy.Offscreen }
    .drawWithContent {
        drawContent()
        val e = edge.toPx()
        if (state.canScrollBackward) {
            drawRect(Brush.verticalGradient(listOf(Color.Transparent, Color.Black), startY = 0f, endY = e), blendMode = BlendMode.DstIn)
        }
        if (state.canScrollForward) {
            drawRect(Brush.verticalGradient(listOf(Color.Black, Color.Transparent), startY = size.height - e, endY = size.height), blendMode = BlendMode.DstIn)
        }
    }

/** A scrolling column that shows the fade cue. */
@Composable
fun FadingColumn(
    modifier: Modifier = Modifier,
    spacing: Dp = 14.dp,
    padding: Dp = 0.dp,
    content: @Composable ColumnScope.() -> Unit,
) {
    val scroll = rememberScrollState()
    Column(
        modifier.scrollFade(scroll).verticalScroll(scroll).padding(padding),
        verticalArrangement = Arrangement.spacedBy(spacing),
        content = content,
    )
}

/** How the content of an entry sits on its page. */
enum class PaneFit {
    /** A panel of controls and text, no wider than is comfortable to read. */
    PANEL,
    /** Cards from edge to edge. */
    GALLERY,
    /** Fills the page and scrolls by itself. */
    FULL,
}

/**
 * One entry of a page: a block with its current value ([summary]) that opens a page of its own
 * ([detail]), goes somewhere else ([onOpen]) or, with neither, is just the switch [on].
 */
class PaneItem(
    val key: String,
    val icon: ImageVector,
    val hue: Hue,
    val title: String,
    val summary: String = "",
    val on: Boolean? = null,
    val onSwitch: (Boolean) -> Unit = {},
    val onOpen: (() -> Unit)? = null,
    val fit: PaneFit = PaneFit.PANEL,
    val detail: (@Composable ColumnScope.() -> Unit)? = null,
) {
    fun tap(open: (String) -> Unit) = when {
        onOpen != null -> onOpen.invoke()
        detail != null -> open(key)
        on != null -> onSwitch(!on)
        else -> Unit
    }
}

/** The entries as blocks that share the page evenly: nothing to scroll, nothing hidden. */
@Composable
fun PaneBlocks(items: List<PaneItem>, columns: Int, onOpen: (String) -> Unit, modifier: Modifier = Modifier) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        items.chunked(columns).forEach { row ->
            Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                row.forEach { i ->
                    BigBlock(
                        i.icon, i.hue, i.title, Modifier.weight(1f).fillMaxHeight(), caption = i.summary,
                        captionLines = if (i.detail == null && i.on != null) 3 else 1, on = i.on, onSwitch = i.onSwitch,
                    ) { i.tap(onOpen) }
                }
            }
        }
    }
}

/** The page an entry opens. Its title and way back are on the top bar. */
@Composable
fun PaneDetail(item: PaneItem, modifier: Modifier = Modifier) {
    val detail = item.detail ?: return
    when (item.fit) {
        PaneFit.FULL -> Column(modifier.fillMaxSize()) { detail() }
        PaneFit.GALLERY -> FadingColumn(modifier.fillMaxSize()) { detail() }
        PaneFit.PANEL -> FadingColumn(modifier.fillMaxSize()) {
            Column(
                Modifier.align(Alignment.CenterHorizontally).widthIn(max = 620.dp).fillMaxWidth().glass(BlockShape).padding(20.dp),
                verticalArrangement = Arrangement.spacedBy(16.dp),
            ) { detail() }
        }
    }
}

/** App-styled switch. */
@Composable
fun AppSwitch(checked: Boolean, onChange: (Boolean) -> Unit, enabled: Boolean = true) {
    Switch(
        checked = checked,
        onCheckedChange = onChange,
        enabled = enabled,
        colors = SwitchDefaults.colors(
            checkedThumbColor = Color.White,
            checkedTrackColor = Accent,
            checkedBorderColor = Accent,
            uncheckedThumbColor = LocalPalette.current.muted,
            uncheckedTrackColor = LocalPalette.current.surfaceHigh,
            uncheckedBorderColor = LocalPalette.current.outline,
        ),
    )
}

/** Explanatory text inside a detail. */
@Composable
fun Note(text: String, modifier: Modifier = Modifier) {
    Text(text, color = LocalPalette.current.faint, fontSize = 12.sp, lineHeight = 17.sp, fontFamily = Rounded, modifier = modifier)
}

/** A labelled row inside a detail: label on the left, control on the right. */
@Composable
fun FieldRow(label: String, modifier: Modifier = Modifier, control: @Composable () -> Unit) {
    Row(modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(label, color = LocalPalette.current.text, fontSize = 14.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, modifier = Modifier.weight(1f))
        control()
    }
}

/** Thin divider between groups inside a detail. */
@Composable
fun Hairline() {
    Box(Modifier.fillMaxWidth().height(1.dp).clip(RoundedCornerShape(1.dp)).background(LocalPalette.current.outline))
}

/**
 * Cards in rows, as many columns as fit at [minWidth] (at least two), all the same width. Not lazy:
 * it sits inside the detail panel's own scrolling column.
 */
@Composable
fun CardGrid(cards: List<@Composable (Modifier) -> Unit>, minWidth: Dp = 108.dp, spacing: Dp = 8.dp) {
    androidx.compose.foundation.layout.BoxWithConstraints(Modifier.fillMaxWidth()) {
        val cols = ((maxWidth + spacing) / (minWidth + spacing)).toInt().coerceAtLeast(2)
        Column(verticalArrangement = Arrangement.spacedBy(spacing)) {
            cards.chunked(cols).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(spacing)) {
                    row.forEach { card -> card(Modifier.weight(1f)) }
                    repeat(cols - row.size) { androidx.compose.foundation.layout.Spacer(Modifier.weight(1f)) }
                }
            }
        }
    }
}
