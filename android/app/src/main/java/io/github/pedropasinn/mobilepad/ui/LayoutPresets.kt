package io.github.pedropasinn.mobilepad.ui

import android.os.Build
import android.view.WindowManager
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.str
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

// ---------------------------------------------------------------- Geometry

/** Rectangle in dp, top-left origin. */
data class PartBox(val x: Float, val y: Float, val w: Float, val h: Float) {
    val cx get() = x + w / 2f
    val cy get() = y + h / 2f
    val right get() = x + w
    val bottom get() = y + h

    /** Where the part shows with [t] applied: moved by dx/dy, scaled from its centre. */
    fun tweaked(t: ElementTweak) = PartBox(cx + t.dx - w * t.scale / 2f, cy + t.dy - h * t.scale / 2f, w * t.scale, h * t.scale)

    fun overlaps(o: PartBox, gap: Float = 0f) =
        x < o.right + gap && o.x < right + gap && y < o.bottom + gap && o.y < bottom + gap

    fun inside(width: Float, height: Float, margin: Float = 0f) =
        x >= margin && y >= margin && right <= width - margin && bottom <= height - margin
}

/**
 * The built-in position of every part, in dp, mirroring the maths of `LandscapeLayout` and
 * `PortraitLayout` in ControllerScreen.kt (keep both in step). [w] × [h] is the area the controller
 * lays out in, i.e. the screen minus the display cutout. Text-made parts (MENU block, system
 * buttons, wordmark) use nominal sizes at font scale 1.
 */
object PadGeometry {
    private const val MENU_W = 140f      // MENU pill + status line ("Mobilepad", a host name…)
    private const val MENU_H = 56f       // pill 26 (name inside) + 6 + link icon 24
    private const val SYSTEM_W = 152f    // widest set (PlayStation): 40 + 36 + 40 + 2 gaps of 18
    private const val SYSTEM_H = 40f     // tallest key (Xbox Guide)
    private const val WORDMARK_W = 108f
    private const val WORDMARK_H = 17f

    fun defaults(w: Float, h: Float, portrait: Boolean): Map<String, PartBox> =
        if (portrait) portrait(w, h) else landscape(w, h)

    private fun landscape(w: Float, h: Float): Map<String, PartBox> {
        val stick = min(h * 0.42f, 190f)
        val face = (h * 0.14f).coerceIn(48f, 72f)
        val d = stick * 0.8f
        val rs = stick * 0.85f
        val menu = PartBox(w / 2 - MENU_W / 2, 12f, MENU_W, MENU_H)
        val system = PartBox(w / 2 - SYSTEM_W / 2, menu.bottom + 16f, SYSTEM_W, SYSTEM_H)
        return mapOf(
            PadPart.LT to PartBox(12f, 12f, 96f, 50f),
            PadPart.LB to PartBox(118f, 12f, 96f, 50f),
            PadPart.RB to PartBox(w - 214f, 12f, 96f, 50f),
            PadPart.RT to PartBox(w - 108f, 12f, 96f, 50f),
            PadPart.MENU to menu,
            PadPart.SYSTEM to system,
            PadPart.WORDMARK to PartBox(w / 2 - WORDMARK_W / 2, system.bottom + 16f, WORDMARK_W, WORDMARK_H),
            PadPart.LSTICK to PartBox(36f, (h - stick) / 2 - 6f, stick, stick),
            PadPart.DPAD to PartBox(stick + 40f, h - d - 16f, d, d),
            PadPart.L3 to PartBox(20f, h - 64f, 46f, 46f),
            PadPart.FACE to PartBox(w - 36f - face * 3, (h - face * 3) / 2 - 20f, face * 3, face * 3),
            PadPart.RSTICK to PartBox(w - face * 3 - 56f - rs, h - 12f - rs, rs, rs),
            PadPart.R3 to PartBox(w - 66f, h - 64f, 46f, 46f),
            // 4:3 at full height, in the middle.
            PadPart.SCREEN to PartBox(w / 2 - (h - 8f) * 2f / 3f, 4f, (h - 8f) * 4f / 3f, h - 8f),
        )
    }

    /** A column pushed to the bottom by a spacer: rows are placed from the bottom up. */
    private fun portrait(w: Float, h: Float): Map<String, PartBox> {
        val stick = min(w * 0.40f, 170f)
        val face = (w * 0.15f).coerceIn(48f, 68f)
        val d = stick * 0.9f
        val rs = stick * 0.85f
        val row4h = max(44f, SYSTEM_H)
        val row4 = h - 14f - row4h
        val row3h = max(d, face * 3)
        val row3 = row4 - 16f - row3h
        val row2 = row3 - 16f - stick
        val row1 = row2 - 16f - 46f
        val mark = row1 - 16f - WORDMARK_H
        return mapOf(
            PadPart.MENU to PartBox(w / 2 - MENU_W / 2, 14f, MENU_W, MENU_H),
            PadPart.WORDMARK to PartBox(w / 2 - WORDMARK_W / 2, mark, WORDMARK_W, WORDMARK_H),
            PadPart.LT to PartBox(16f, row1, 72f, 46f),
            PadPart.LB to PartBox(96f, row1, 72f, 46f),
            PadPart.RB to PartBox(w - 168f, row1, 72f, 46f),
            PadPart.RT to PartBox(w - 88f, row1, 72f, 46f),
            PadPart.LSTICK to PartBox(16f, row2, stick, stick),
            PadPart.RSTICK to PartBox(w - 16f - rs, row2 + (stick - rs) / 2, rs, rs),
            PadPart.DPAD to PartBox(16f, row3 + (row3h - d) / 2, d, d),
            PadPart.FACE to PartBox(w - 16f - face * 3, row3 + (row3h - face * 3) / 2, face * 3, face * 3),
            PadPart.L3 to PartBox(16f, row4, 44f, 44f),
            PadPart.SYSTEM to PartBox(w / 2 - SYSTEM_W / 2, row4, SYSTEM_W, SYSTEM_H),
            PadPart.R3 to PartBox(w - 60f, row4, 44f, 44f),
            // The free band between MENU and the wordmark.
            PadPart.SCREEN to PartBox(12f, 14f + MENU_H + 6f, w - 24f, mark - 6f - (14f + MENU_H + 6f)),
        )
    }

    /**
     * Whether [layout] has a place for the PC's second screen: a [PadPart.SCREEN] entry marked as a
     * place ([ElementTweak.slot], put by the presets made for it; the user may move it in the editor)
     * whose box is on screen and clear
     * of every visible control; the wordmark is decoration and may sit under it. A layout without one
     * never shows the screen and has no switch for it in the menu, so the video never covers controls.
     */
    fun hasScreenSlot(layout: PadLayout, w: Float, h: Float, portrait: Boolean): Boolean {
        if (!layout[PadPart.SCREEN].slot) return false
        val shown = layout.with(PadPart.SCREEN, layout[PadPart.SCREEN].copy(hidden = false))
        val parts = placed(shown, w, h, portrait)
        val screen = parts.getValue(PadPart.SCREEN)
        // A dp of slack: the controller's real area is rounded.
        if (!screen.inside(w + 1f, h + 1f)) return false
        return parts.none { (k, b) -> k != PadPart.SCREEN && k != PadPart.WORDMARK && b.overlaps(screen) }
    }

    /** Where each visible part ends up with [layout] applied. */
    fun placed(layout: PadLayout, w: Float, h: Float, portrait: Boolean): Map<String, PartBox> =
        defaults(w, h, portrait).filterKeys { !layout[it].hidden }.mapValues { (k, b) -> b.tweaked(layout[k]) }
}

// ---------------------------------------------------------------- Presets

/**
 * Ready-made layouts. Tweaks are offsets from size-dependent built-in positions, so each preset
 * is built for the size of the screen it will run on: it states where parts should land and the
 * offsets are worked out from [PadGeometry].
 */
enum class LayoutPreset(val title: Int, val caption: Int, private val menusName: String? = null) {
    DEFAULT(R.string.preset_default, R.string.preset_default_caption),
    RETRO(R.string.preset_retro, R.string.preset_retro_caption),
    RACING(R.string.preset_racing, R.string.preset_racing_caption),
    LEFTY(R.string.preset_lefty, R.string.preset_lefty_caption),
    COMPACT(R.string.preset_compact, R.string.preset_compact_caption),
    MINIMAL(R.string.preset_minimal, R.string.preset_minimal_caption),
    MARIO_KART(R.string.preset_mkw, R.string.preset_mkw_caption),
    MARIO_KART_SCREEN(R.string.preset_mkw_screen, R.string.preset_mkw_screen_caption),
    MARIO_KART_8(R.string.preset_mk8, R.string.preset_mk8_caption, menusName = "NINTENDO_SWITCH"),
    NINTENDO_3DS(R.string.preset_3ds, R.string.preset_3ds_caption),
    NINTENDO_SWITCH(R.string.preset_switch, R.string.preset_switch_caption),
    MONITOR(R.string.preset_monitor, R.string.preset_monitor_caption);

    /** Made around the PC's second screen: the layouts that have a place for it. */
    val hasScreen get() = this == MARIO_KART_SCREEN || this == NINTENDO_3DS || this == NINTENDO_SWITCH

    /**
     * The layout this one's MENUS button should switch to: a race layout has no buttons for the
     * game's menus, so it comes with the whole console as its other layout.
     */
    val menus: LayoutPreset? get() = menusName?.let { valueOf(it) }

    /** [w] × [h]: the controller's area in that orientation, in dp. */
    fun build(w: Float, h: Float, portrait: Boolean): PadLayout {
        val b = PresetBuilder(PadGeometry.defaults(w, h, portrait))
        when (this) {
            DEFAULT -> Unit
            RETRO -> if (portrait) retroPortrait(b, w) else retroLandscape(b, w, h)
            RACING -> if (portrait) racingPortrait(b, w) else racingLandscape(b, w, h)
            LEFTY -> lefty(b, w)
            COMPACT -> compact(b, w, h)
            MINIMAL -> minimal(b)
            MARIO_KART -> marioKart(b, w, h, portrait)
            MARIO_KART_SCREEN -> marioKartScreen(b, w, h, portrait)
            MARIO_KART_8 -> marioKart8(b, w, h, portrait)
            NINTENDO_3DS -> nintendo3ds(b, w, h, portrait)
            NINTENDO_SWITCH -> nintendoSwitch(b, w, h, portrait)
            MONITOR -> if (portrait) compact(b, w, h) else monitor(b, w, h)
        }
        return b.layout
    }

    companion object {
        /** Same tweaks, give or take rounding, and the same extra buttons. */
        fun sameLayout(a: PadLayout, b: PadLayout): Boolean =
            a.buttons.map { it.id to it.out } == b.buttons.map { it.id to it.out } &&
                a.tweaks.keys == b.tweaks.keys && a.tweaks.all { (k, t) ->
                val o = b.tweaks.getValue(k)
                t.hidden == o.hidden && abs(t.dx - o.dx) < 0.5f && abs(t.dy - o.dy) < 0.5f &&
                    abs(t.scale - o.scale) < 0.01f && abs(t.alpha - o.alpha) < 0.01f
            }
    }
}

private class PresetBuilder(val def: Map<String, PartBox>) {
    var layout = PadLayout()
    var buttons: List<CustomButton>
        get() = layout.buttons
        set(value) { layout = layout.copy(buttons = value) }

    fun box(key: String) = def.getValue(key)

    /** Centres [key] at ([cx], [cy]) (null: where it is) with that size and opacity. */
    fun put(key: String, cx: Float? = null, cy: Float? = null, scale: Float = 1f, alpha: Float = 1f) {
        val d = box(key)
        val t = ElementTweak(round1((cx ?: d.cx) - d.cx), round1((cy ?: d.cy) - d.cy), round2(scale), round2(alpha), slot = key == PadPart.SCREEN)
        layout = layout.with(key, t)
    }

    fun hide(vararg keys: String) = keys.forEach { layout = layout.with(it, layout[it].copy(hidden = true)) }

    private fun round1(v: Float) = (v * 10f).roundToInt() / 10f
    private fun round2(v: Float) = (v * 100f).roundToInt() / 100f
}

private val LEFT_SIDE = listOf(PadPart.LT, PadPart.LB, PadPart.LSTICK, PadPart.DPAD, PadPart.L3)
private val RIGHT_SIDE = listOf(PadPart.RB, PadPart.RT, PadPart.RSTICK, PadPart.FACE, PadPart.R3)

/** Old handheld: no sticks, clicks or triggers; big D-pad and buttons, L/R in the corners. */
private fun retroLandscape(b: PresetBuilder, w: Float, h: Float) {
    b.hide(PadPart.LSTICK, PadPart.RSTICK, PadPart.L3, PadPart.R3, PadPart.LT, PadPart.RT)
    val size = min(h * 0.55f, 230f)
    // Centred in the band under the shoulder row.
    val cy = (h + 56f) / 2
    b.put(PadPart.DPAD, 40f + size / 2, cy, size / b.box(PadPart.DPAD).w)
    b.put(PadPart.FACE, w - 40f - size / 2, cy, size / b.box(PadPart.FACE).w)
    b.put(PadPart.LB, b.box(PadPart.LT).cx, b.box(PadPart.LT).cy)
    b.put(PadPart.RB, b.box(PadPart.RT).cx, b.box(PadPart.RT).cy)
}

private fun retroPortrait(b: PresetBuilder, w: Float) {
    b.hide(PadPart.LSTICK, PadPart.RSTICK, PadPart.L3, PadPart.R3, PadPart.LT, PadPart.RT)
    val size = min(w * 0.42f, 180f)
    // Over the rows of the sticks and of the D-pad, now free.
    val cy = (b.box(PadPart.LSTICK).y + max(b.box(PadPart.DPAD).bottom, b.box(PadPart.FACE).bottom)) / 2
    b.put(PadPart.DPAD, 20f + size / 2, cy, size / b.box(PadPart.DPAD).w)
    b.put(PadPart.FACE, w - 20f - size / 2, cy, size / b.box(PadPart.FACE).w)
    b.put(PadPart.LB, b.box(PadPart.LT).cx, b.box(PadPart.LT).cy)
    b.put(PadPart.RB, b.box(PadPart.RT).cx, b.box(PadPart.RT).cy)
}

/**
 * Racing: left stick low for steering, big brake (LT) and gas (RT) side by side under the right
 * thumb, smaller buttons above them; no right stick or clicks.
 */
private fun racingLandscape(b: PresetBuilder, w: Float, h: Float) {
    b.hide(PadPart.RSTICK, PadPart.L3, PadPart.R3)
    val stickScale = 1.1f
    val stick = b.box(PadPart.LSTICK).w * stickScale
    b.put(PadPart.LSTICK, 24f + stick / 2, h - 24f - stick / 2, stickScale)
    val dpad = b.box(PadPart.DPAD).w * 0.75f
    b.put(PadPart.DPAD, 24f + stick + 20f + dpad / 2, h - 24f - dpad / 2, 0.75f)
    val trig = 1.6f
    val tw = 96f * trig
    val cy = h - 24f - 50f * trig / 2
    b.put(PadPart.RT, w - 24f - tw / 2, cy, trig)
    b.put(PadPart.LT, w - 24f - tw - 14f - tw / 2, cy, trig)
    // Buttons in the band between the shoulder row and the triggers.
    val face = b.box(PadPart.FACE).w * 0.8f
    b.put(PadPart.FACE, w - 24f - face / 2, (74f + (cy - 50f * trig / 2 - 12f)) / 2, 0.8f)
}

private fun racingPortrait(b: PresetBuilder, w: Float) {
    b.hide(PadPart.RSTICK, PadPart.L3, PadPart.R3)
    // Gas over brake where the right stick was.
    val trig = 1.5f
    val cx = w - 16f - 72f * trig / 2
    val row = b.box(PadPart.LSTICK).cy
    val half = 46f * trig / 2 + 5f
    b.put(PadPart.RT, cx, row - half, trig)
    b.put(PadPart.LT, cx, row + half, trig)
    b.put(PadPart.FACE, scale = 0.85f)
    b.put(PadPart.DPAD, scale = 0.85f)
}

/**
 * Mario Kart Wii (GameCube controller mapping in Dolphin: A gas, B brake, X look back, L item,
 * R drift, D-pad up wheelie): only the left stick for the left thumb; on the right, a big
 * latching gas pedal with drift, item and wheelie around it, small brake and look back.
 */
private fun marioKart(b: PresetBuilder, w: Float, h: Float, portrait: Boolean) {
    b.hide(
        PadPart.LT, PadPart.LB, PadPart.RB, PadPart.RT, PadPart.RSTICK, PadPart.DPAD,
        PadPart.FACE, PadPart.L3, PadPart.R3, PadPart.SYSTEM, PadPart.WORDMARK,
    )
    val stick = b.box(PadPart.LSTICK)
    if (portrait) {
        b.put(PadPart.LSTICK, w * 0.27f, h * 0.70f, 1.15f)
    } else {
        val s = 1.25f
        b.put(PadPart.LSTICK, 30f + stick.w * s / 2, h * 0.58f, s)
    }
    // Steering where the thumb lands.
    b.layout = b.layout.with(PadPart.LSTICK, b.layout[PadPart.LSTICK].copy(floating = true))
    b.buttons = if (portrait) listOf(
        CustomButton("mkw_gas", str(R.string.mk_gas), CustomOut.A, 0.78f, 0.80f, 104f, latch = true, icon = "gas"),
        CustomButton("mkw_drift", str(R.string.mk_drift), CustomOut.RT, 0.56f, 0.88f, 78f, icon = "drift"),
        CustomButton("mkw_item", str(R.string.mk_item), CustomOut.LT, 0.58f, 0.66f, 72f, icon = "item"),
        CustomButton("mkw_wheelie", str(R.string.mk_wheelie), CustomOut.UP, 0.80f, 0.62f, 60f, icon = "wheelie"),
        CustomButton("mkw_brake", str(R.string.mk_brake), CustomOut.X, 0.92f, 0.93f, 52f, icon = "brake"),
        CustomButton("mkw_back", str(R.string.mk_rear), CustomOut.B, 0.92f, 0.52f, 50f, icon = "rear"),
        CustomButton("mkw_swap", str(R.string.mk_menus), CustomOut.SWAP, 0.90f, 0.06f, 42f, icon = "swap"),
    ) else listOf(
        CustomButton("mkw_gas", str(R.string.mk_gas), CustomOut.A, 0.86f, 0.64f, 112f, latch = true, icon = "gas"),
        CustomButton("mkw_drift", str(R.string.mk_drift), CustomOut.RT, 0.70f, 0.78f, 86f, icon = "drift"),
        CustomButton("mkw_item", str(R.string.mk_item), CustomOut.LT, 0.68f, 0.44f, 78f, icon = "item"),
        CustomButton("mkw_wheelie", str(R.string.mk_wheelie), CustomOut.UP, 0.83f, 0.30f, 62f, icon = "wheelie"),
        CustomButton("mkw_brake", str(R.string.mk_brake), CustomOut.X, 0.94f, 0.88f, 54f, icon = "brake"),
        CustomButton("mkw_back", str(R.string.mk_rear), CustomOut.B, 0.60f, 0.26f, 52f, icon = "rear"),
        CustomButton("mkw_swap", str(R.string.mk_menus), CustomOut.SWAP, 0.94f, 0.12f, 44f, icon = "swap"),
    )
}

/**
 * Mario Kart Wii with the race panel (map, standings, lap, item: a window the PC draws from the
 * game's memory) as second screen. Landscape: steering at the left edge, the panel next to it and
 * the race buttons of [marioKart] gathered in a column at the right. Portrait has no room for the
 * panel and stays as [marioKart].
 */
private fun marioKartScreen(b: PresetBuilder, w: Float, h: Float, portrait: Boolean) {
    marioKart(b, w, h, portrait)
    if (portrait) return
    val edge = 10f
    val s = 0.85f
    val stick = b.box(PadPart.LSTICK).w * s
    b.put(PadPart.LSTICK, edge + stick / 2, h * 0.62f, s)
    b.layout = b.layout.with(PadPart.LSTICK, b.layout[PadPart.LSTICK].copy(floating = true))
    // MENU, smaller, in the corner over the stick.
    val menu = b.box(PadPart.MENU)
    val m = 0.7f
    b.put(PadPart.MENU, edge + menu.w * m / 2, 8f + menu.h * m / 2, m)
    // The panel takes what is left between the stick and the buttons' column.
    val buttons = 212f
    val left = edge + stick + 16f
    val screen = b.box(PadPart.SCREEN)
    val k = min(1f, (w - left - buttons) / screen.w)
    b.put(PadPart.SCREEN, left + screen.w * k / 2, scale = k)
    fun x(fromRight: Float) = (w - fromRight) / w
    b.buttons = listOf(
        CustomButton("mkw_gas", str(R.string.mk_gas), CustomOut.A, x(62f), 0.66f, 104f, latch = true, icon = "gas"),
        CustomButton("mkw_drift", str(R.string.mk_drift), CustomOut.RT, x(160f), 0.80f, 80f, icon = "drift"),
        CustomButton("mkw_item", str(R.string.mk_item), CustomOut.LT, x(162f), 0.47f, 72f, icon = "item"),
        CustomButton("mkw_wheelie", str(R.string.mk_wheelie), CustomOut.UP, x(64f), 0.30f, 60f, icon = "wheelie"),
        CustomButton("mkw_brake", str(R.string.mk_brake), CustomOut.X, x(72f), 0.91f, 48f, icon = "brake"),
        CustomButton("mkw_back", str(R.string.mk_rear), CustomOut.B, x(162f), 0.17f, 46f, icon = "rear"),
        CustomButton("mkw_swap", str(R.string.mk_menus), CustomOut.SWAP, x(34f), 0.09f, 42f, icon = "swap"),
    )
}

/**
 * Mario Kart 8 Deluxe in a Switch emulator: the race layout of [marioKart] without the wheelie,
 * which the game does not have (a trick is the drift button on a ramp). Outputs follow the position
 * of the Switch buttons on an Xbox pad, as emulators map it: A (accelerate) is the east button, B
 * (brake) the south one, X (rear view) the north one; R drifts, L uses the item, + pauses.
 */
private fun marioKart8(b: PresetBuilder, w: Float, h: Float, portrait: Boolean) {
    marioKart(b, w, h, portrait)
    b.buttons = if (portrait) listOf(
        CustomButton("mk8_gas", str(R.string.mk_gas), CustomOut.B, 0.78f, 0.80f, 104f, latch = true, icon = "gas"),
        CustomButton("mk8_drift", str(R.string.mk_drift), CustomOut.RB, 0.56f, 0.88f, 78f, icon = "drift"),
        CustomButton("mk8_item", str(R.string.mk_item), CustomOut.LB, 0.58f, 0.66f, 72f, icon = "item"),
        CustomButton("mk8_back", str(R.string.mk_rear), CustomOut.Y, 0.80f, 0.62f, 56f, icon = "rear"),
        CustomButton("mk8_brake", str(R.string.mk_brake), CustomOut.A, 0.92f, 0.93f, 52f, icon = "brake"),
        CustomButton("mk8_pause", str(R.string.mk_pause), CustomOut.START, 0.72f, 0.06f, 42f, icon = "pause"),
        CustomButton("mk8_swap", str(R.string.mk_menus), CustomOut.SWAP, 0.90f, 0.06f, 42f, icon = "swap"),
    ) else listOf(
        CustomButton("mk8_gas", str(R.string.mk_gas), CustomOut.B, 0.86f, 0.64f, 112f, latch = true, icon = "gas"),
        CustomButton("mk8_drift", str(R.string.mk_drift), CustomOut.RB, 0.70f, 0.78f, 86f, icon = "drift"),
        CustomButton("mk8_item", str(R.string.mk_item), CustomOut.LB, 0.83f, 0.28f, 76f, icon = "item"),
        CustomButton("mk8_back", str(R.string.mk_rear), CustomOut.Y, 0.68f, 0.44f, 58f, icon = "rear"),
        CustomButton("mk8_brake", str(R.string.mk_brake), CustomOut.A, 0.94f, 0.88f, 54f, icon = "brake"),
        CustomButton("mk8_pause", str(R.string.mk_pause), CustomOut.START, 0.72f, 0.11f, 44f, icon = "pause"),
        CustomButton("mk8_swap", str(R.string.mk_menus), CustomOut.SWAP, 0.94f, 0.12f, 44f, icon = "swap"),
    )
}

/**
 * Nintendo 3DS with the touch screen on the phone: the PC's second screen in the middle and, at
 * its sides, only what the console has. Left: L, Circle Pad, D-pad; right: R, A/B/X/Y and the
 * system buttons, HOME being the app's menu. No triggers, right stick or stick clicks.
 */
private fun nintendo3ds(b: PresetBuilder, w: Float, h: Float, portrait: Boolean) {
    b.hide(PadPart.LT, PadPart.RT, PadPart.RSTICK, PadPart.L3, PadPart.R3, PadPart.WORDMARK)
    if (portrait) {
        b.put(PadPart.SCREEN)
        return
    }
    // The screen gives way until each side has room for a thumb.
    val screen = b.box(PadPart.SCREEN)
    val k = min(1f, (w - 2 * 140f) / screen.w)
    b.put(PadPart.SCREEN, scale = k)
    val side = (w - screen.w * k) / 2
    // Clear of the screen even when the real one turns out a little taller, hence wider.
    val col = side - 18f
    val left = (side - 8f) / 2
    val right = w - left
    fun fit(key: String, size: Float) = min(1f, size / b.box(key).w)

    val shoulder = fit(PadPart.LB, col)
    val shoulderBottom = 6f + 50f * shoulder
    b.put(PadPart.LB, left, 6f + 25f * shoulder, shoulder)
    b.put(PadPart.RB, right, 6f + 25f * shoulder, shoulder)

    // HOME opens the app's menu (see ControllerScreen): no MENU button taking room on the left.
    b.hide(PadPart.MENU)
    // Left: D-pad at the bottom, Circle Pad in what is left under L.
    val dpad = min(col, h * 0.30f)
    val dpadTop = h - 14f - dpad
    b.put(PadPart.DPAD, left, dpadTop + dpad / 2, fit(PadPart.DPAD, dpad))
    val stick = min(min(col, h * 0.38f), dpadTop - shoulderBottom - 20f)
    b.put(PadPart.LSTICK, left, (shoulderBottom + dpadTop) / 2, fit(PadPart.LSTICK, stick))

    // Right: system buttons at the bottom, A/B/X/Y between them and R.
    val system = fit(PadPart.SYSTEM, col)
    val systemTop = h - 8f - b.box(PadPart.SYSTEM).h * system
    b.put(PadPart.SYSTEM, right, (systemTop + h - 8f) / 2, system)
    val face = min(min(col, b.box(PadPart.FACE).w), systemTop - shoulderBottom - 24f)
    b.put(PadPart.FACE, right, (shoulderBottom + systemTop) / 2, fit(PadPart.FACE, face))
}

/**
 * Nintendo Switch with a second screen on the phone: the PC's extra screen in the middle and the
 * whole console at its sides. Left: ZL, L, left stick, D-pad; right: ZR, R, A/B/X/Y, right stick
 * and the system buttons, HOME being the app's menu. Stick clicks are left out for room.
 */
private fun nintendoSwitch(b: PresetBuilder, w: Float, h: Float, portrait: Boolean) {
    b.hide(PadPart.L3, PadPart.R3, PadPart.WORDMARK)
    if (portrait) {
        b.put(PadPart.SCREEN)
        return
    }
    val screen = b.box(PadPart.SCREEN)
    val k = min(1f, (w - 2 * 140f) / screen.w)
    b.put(PadPart.SCREEN, scale = k)
    val side = (w - screen.w * k) / 2
    val col = side - 18f
    val left = (side - 8f) / 2
    val right = w - left
    fun fit(key: String, size: Float) = min(1f, size / b.box(key).w)

    // Two shoulders a side, the trigger on the outside as on the console.
    val shoulder = fit(PadPart.LB, (col - 6f) / 2)
    val half = 96f * shoulder / 2 + 3f
    val shoulderY = 6f + 25f * shoulder
    val shoulderBottom = 6f + 50f * shoulder
    b.put(PadPart.LT, left - half, shoulderY, shoulder)
    b.put(PadPart.LB, left + half, shoulderY, shoulder)
    b.put(PadPart.RB, right - half, shoulderY, shoulder)
    b.put(PadPart.RT, right + half, shoulderY, shoulder)

    b.hide(PadPart.MENU)
    // Left: D-pad at the bottom, stick in what is left under the shoulders.
    val dpad = min(col, h * 0.28f)
    val dpadTop = h - 14f - dpad
    b.put(PadPart.DPAD, left, dpadTop + dpad / 2, fit(PadPart.DPAD, dpad))
    val stick = min(min(col, h * 0.36f), dpadTop - shoulderBottom - 20f)
    b.put(PadPart.LSTICK, left, (shoulderBottom + dpadTop) / 2, fit(PadPart.LSTICK, stick))

    // Right: system buttons at the bottom, right stick over them, A/B/X/Y under the shoulders.
    val system = fit(PadPart.SYSTEM, col)
    val systemTop = h - 8f - b.box(PadPart.SYSTEM).h * system
    b.put(PadPart.SYSTEM, right, (systemTop + h - 8f) / 2, system)
    val rstick = min(col, h * 0.26f)
    val rstickTop = systemTop - 8f - rstick
    b.put(PadPart.RSTICK, right, rstickTop + rstick / 2, fit(PadPart.RSTICK, rstick))
    val face = min(min(col, b.box(PadPart.FACE).w), rstickTop - shoulderBottom - 20f)
    b.put(PadPart.FACE, right, (shoulderBottom + rstickTop) / 2, fit(PadPart.FACE, face))
}

/** Mirror image: movement on the right, buttons on the left. MENU and the centre stay put. */
private fun lefty(b: PresetBuilder, w: Float) {
    for (key in LEFT_SIDE + RIGHT_SIDE) b.put(key, w - b.box(key).cx)
    // The D-pad's built-in spot follows the stick's size; a little more room between the two
    // keeps them apart if the real screen is a bit taller than estimated.
    b.put(PadPart.LSTICK, w - b.box(PadPart.LSTICK).cx + 10f)
}

/** Everything 20% smaller and drawn towards the bottom corners; MENU stays where it is. */
private fun compact(b: PresetBuilder, w: Float, h: Float) {
    val k = 0.8f
    fun pull(key: String, ax: Float) {
        val d = b.box(key)
        b.put(key, ax + (d.cx - ax) * k, h + (d.cy - h) * k, k)
    }
    LEFT_SIDE.forEach { pull(it, 0f) }
    RIGHT_SIDE.forEach { pull(it, w) }
    pull(PadPart.SYSTEM, w / 2)
    b.hide(PadPart.WORDMARK)
}

/**
 * Eyes on the monitor (docs/design/CONTROLE.md, proposal B): each thumb has its two main controls on
 * the arc it sweeps from the lower corner (stick or A/B/X/Y higher, D-pad or right stick lower and
 * inwards), the stick clicks grow to a full fingertip in the corners, the shoulders grow, and the
 * wordmark goes. HOME stays at the top in the middle, where the connection veil is read.
 */
private fun monitor(b: PresetBuilder, w: Float, h: Float) {
    b.hide(PadPart.WORDMARK)
    val shoulder = 1.15f
    val sw = 96f * shoulder
    val sy = 8f + 50f * shoulder / 2
    b.put(PadPart.LT, 10f + sw / 2, sy, shoulder)
    b.put(PadPart.LB, 10f + sw + 10f + sw / 2, sy, shoulder)
    b.put(PadPart.RB, w - 10f - sw - 10f - sw / 2, sy, shoulder)
    b.put(PadPart.RT, w - 10f - sw / 2, sy, shoulder)
    val shoulderBottom = 8f + 50f * shoulder

    val click = 1.25f
    val c = 46f * click
    b.put(PadPart.L3, 10f + c / 2, h - 10f - c / 2, click)
    b.put(PadPart.R3, w - 10f - c / 2, h - 10f - c / 2, click)

    // Upper arc: the stick and the face buttons, as large as the band under the shoulders allows.
    val main = min(b.box(PadPart.LSTICK).w * 0.95f, h - shoulderBottom - 12f - c - 20f)
    val face = min(b.box(PadPart.FACE).w, h - shoulderBottom - 12f - c - 20f)
    val mainCy = shoulderBottom + 12f + max(main, face) / 2
    b.put(PadPart.LSTICK, 30f + main / 2, mainCy, main / b.box(PadPart.LSTICK).w)
    b.put(PadPart.FACE, w - 30f - face / 2, mainCy, face / b.box(PadPart.FACE).w)

    // Lower arc: D-pad and right stick, inwards of the clicks and clear of the controls above.
    val low = min(b.box(PadPart.DPAD).w, h * 0.34f)
    val lowCy = h - 12f - low / 2
    b.put(PadPart.DPAD, 30f + main + 14f + low / 2, lowCy, low / b.box(PadPart.DPAD).w)
    b.put(PadPart.RSTICK, w - 30f - face - 14f - low / 2, lowCy, low / b.box(PadPart.RSTICK).w)
}

/** See-through controls, no wordmark or system buttons (MENU stays, a little stronger). */
private fun minimal(b: PresetBuilder) {
    b.hide(PadPart.WORDMARK, PadPart.SYSTEM)
    for (key in LEFT_SIDE + RIGHT_SIDE) b.put(key, alpha = 0.45f)
    b.put(PadPart.MENU, alpha = 0.7f)
}

// ---------------------------------------------------------------- Screen size

/** The controller's area in each orientation, in dp. */
data class PresetScreen(val landW: Float, val landH: Float, val portW: Float, val portH: Float) {
    val landscape get() = DpSize(landW.dp, landH.dp)

    companion object {
        /**
         * From the long and short sides of the screen and the depth of the display cutout. The
         * controller runs full screen (system bars hidden) and pads only the cutout, which sits
         * on a short edge: it comes off the long side in both orientations.
         */
        fun of(long: Float, short: Float, cutout: Float) = PresetScreen(long - cutout, short, short, long - cutout)
    }
}

/**
 * Estimate of the controller's area from the home screen. The controller runs full screen, so the
 * whole display counts: from Android 11 on it is read from the window manager's maximum window
 * metrics; before that from [LocalConfiguration], which may leave out the system bars (a smaller
 * estimate, i.e. a safe one). The cutout seen now, whatever the orientation, is taken as the one
 * the controller will pad; with none reported, 24 dp come off anyway, so offsets to the far side
 * fall a little short rather than off screen.
 */
@Composable
fun rememberPresetScreen(): PresetScreen {
    val config = LocalConfiguration.current
    val context = LocalContext.current
    val density = LocalDensity.current
    val dir = LocalLayoutDirection.current
    val insets = WindowInsets.displayCutout
    val cutoutPx = max(max(insets.getLeft(density, dir), insets.getRight(density, dir)), max(insets.getTop(density), insets.getBottom(density)))
    val cutout = with(density) { cutoutPx.toDp().value }
    val (wDp, hDp) = remember(config, context, density) {
        val full = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) runCatching {
            val b = context.getSystemService(WindowManager::class.java).maximumWindowMetrics.bounds
            b.width() / density.density to b.height() / density.density
        }.getOrNull() else null
        full ?: (config.screenWidthDp.toFloat() to config.screenHeightDp.toFloat())
    }
    val long = max(wDp, hDp).roundToInt().toFloat()
    val short = min(wDp, hDp).roundToInt().toFloat()
    // A small camera hole takes no room (the controller does not pad it): keep just a thin margin.
    val small = rememberSmallCutout()
    return remember(long, short, cutout, small) { PresetScreen.of(long, short, if (small) 8f else if (cutout > 0f) cutout else 24f) }
}

// ---------------------------------------------------------------- Picker

/**
 * One card per preset, each a live miniature of the landscape version on this phone; tapping one
 * applies it to both orientations. The preset the current layouts were made from is highlighted;
 * hand-made changes that match no preset are confirmed before being replaced.
 */
@Composable
fun LayoutPresetPicker(
    style: SkinStyle,
    screen: PresetScreen,
    landscape: PadLayout,
    portrait: PadLayout,
    minCard: androidx.compose.ui.unit.Dp,
    onApply: (landscape: PadLayout, portrait: PadLayout) -> Unit,
) {
    val built = remember(screen) {
        LayoutPreset.entries.associateWith { it.build(screen.landW, screen.landH, false) to it.build(screen.portW, screen.portH, true) }
    }
    val current = remember(built, landscape, portrait) {
        built.entries.firstOrNull { (_, l) -> LayoutPreset.sameLayout(l.first, landscape) && LayoutPreset.sameLayout(l.second, portrait) }?.key
    }
    val custom = current == null && (landscape.tweaks.isNotEmpty() || portrait.tweaks.isNotEmpty())
    var confirm by remember { mutableStateOf<LayoutPreset?>(null) }
    fun apply(p: LayoutPreset) = built.getValue(p).let { onApply(it.first, it.second) }

    SectionLabel(str(R.string.preset_section))
    CardGrid(LayoutPreset.entries.map { p ->
        val card: @Composable (Modifier) -> Unit = { m ->
            val pick = { if (custom) confirm = p else apply(p) }
            PresetCard(style, screen, built.getValue(p).first, str(p.title), str(p.caption), p == current, pick, m)
        }
        card
    }, minWidth = minCard)

    confirm?.let { p ->
        AlertDialog(
            onDismissRequest = { confirm = null },
            title = { Text(str(R.string.preset_replace_title)) },
            text = { Text(str(R.string.preset_replace_text, str(p.title))) },
            confirmButton = { TextButton(onClick = { apply(p); confirm = null }) { Text(str(R.string.preset_replace)) } },
            dismissButton = { TextButton(onClick = { confirm = null }) { Text(str(R.string.preset_cancel)) } },
        )
    }
}

@Composable
private fun PresetCard(style: SkinStyle, screen: PresetScreen, layout: PadLayout, name: String, caption: String, selected: Boolean, onClick: () -> Unit, modifier: Modifier = Modifier.width(156.dp)) {
    val p = LocalPalette.current
    Column(
        modifier.glass(RoundedCornerShape(18.dp), selected).clickable(onClick = onClick).padding(8.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        ControllerPreview(style, Modifier.fillMaxWidth(), layout = layout, screen = screen.landscape, onClick = onClick)
        Column(Modifier.padding(horizontal = 4.dp)) {
            Text(name, color = p.text, fontSize = 13.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}
