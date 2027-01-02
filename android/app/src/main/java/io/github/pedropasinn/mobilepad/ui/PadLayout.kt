package io.github.pedropasinn.mobilepad.ui

import androidx.compose.runtime.Composable
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.layout
import androidx.compose.ui.layout.Placeable
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.layout.offset
import io.github.pedropasinn.mobilepad.R

/** What the user changed on one element of the controller: offset (dp), size, opacity, hidden. */
data class ElementTweak(
    val dx: Float = 0f,
    val dy: Float = 0f,
    val scale: Float = 1f,
    val alpha: Float = 1f,
    val hidden: Boolean = false,
    /** Sticks only: centred wherever the thumb lands in its half of the screen. */
    val floating: Boolean = false,
    /**
     * [PadPart.SCREEN] only: the layout was made with a place for the PC's second screen (a preset
     * for it). Without it the screen never shows, so it cannot cover the controls of other layouts.
     */
    val slot: Boolean = false,
) {
    val isDefault get() = this == ElementTweak()
}

/**
 * The user's layout for one orientation: tweaks over the built-in positions, keyed by element. An
 * empty layout is the default one.
 */
data class PadLayout(
    val tweaks: Map<String, ElementTweak> = emptyMap(),
    /** Buttons the user added (see [CustomButton]); their key in [tweaks] is "c:<id>". */
    val buttons: List<CustomButton> = emptyList(),
) {
    /** The PC's second screen is the one part that is off unless the layout says otherwise. */
    operator fun get(key: String) = tweaks[key] ?: if (key == PadPart.SCREEN) ElementTweak(hidden = true) else ElementTweak()

    /** The screen's entry is kept even when plain: having one is what puts the screen in the layout. */
    /** Marks the screen entry as a place for the second screen (layouts saved before [ElementTweak.slot]). */
    fun withScreenSlot() = if (PadPart.SCREEN in tweaks) with(PadPart.SCREEN, this[PadPart.SCREEN].copy(slot = true)) else this

    fun with(key: String, t: ElementTweak) = copy(tweaks = if (t.isDefault && key != PadPart.SCREEN) tweaks - key else tweaks + (key to t))

    fun button(key: String) = buttons.firstOrNull { it.key == key }

    fun withButton(b: CustomButton) = copy(buttons = buttons.map { if (it.id == b.id) b else it })

    fun plusButton(b: CustomButton) = copy(buttons = buttons + b)

    fun minusButton(key: String) = copy(buttons = buttons.filter { it.key != key }, tweaks = tweaks - key)

    /** Number of changes from the built-in layout. */
    val changes get() = tweaks.size + buttons.size

    /**
     * "key=dx,dy,scale,alpha,hidden;…" for the preferences, then, on a second line, the custom
     * buttons as JSON (older layouts have no second line).
     */
    fun encode(): String = tweaks.entries.joinToString(";") { (k, t) ->
        "$k=${t.dx},${t.dy},${t.scale},${t.alpha},${if (t.hidden) 1 else 0}" +
            if (t.slot) ",${if (t.floating) 1 else 0},1" else if (t.floating) ",1" else ""
    } + if (buttons.isEmpty()) "" else "\n" + CustomButton.listToJson(buttons)

    companion object {
        fun decode(s: String?): PadLayout {
            val lines = (s ?: "").split('\n', limit = 2)
            return decodeTweaks(lines[0]).copy(buttons = lines.getOrNull(1)?.let { CustomButton.listFromJson(it) } ?: emptyList())
        }

        private fun decodeTweaks(s: String?): PadLayout = PadLayout(
            (s ?: "").split(';').mapNotNull { entry ->
                val (k, v) = entry.split('=').takeIf { it.size == 2 } ?: return@mapNotNull null
                val f = v.split(',')
                if (f.size !in 5..7) return@mapNotNull null
                // "NaN" and "Infinity" are floats too, and no layout can place them.
                if (f.take(4).any { it.toFloatOrNull()?.isFinite() != true }) return@mapNotNull null
                runCatching {
                    k to ElementTweak(f[0].toFloat(), f[1].toFloat(), f[2].toFloat(), f[3].toFloat(), f[4] == "1", f.getOrNull(5) == "1", f.getOrNull(6) == "1")
                }.getOrNull()
            }.toMap(),
        )
    }
}

/** Movable parts of the controller, with the name shown in the editor. */
object PadPart {
    const val LT = "lt"
    const val LB = "lb"
    const val RB = "rb"
    const val RT = "rt"
    const val MENU = "menu"
    const val SYSTEM = "system"
    const val WORDMARK = "wordmark"
    const val LSTICK = "lstick"
    const val RSTICK = "rstick"
    const val DPAD = "dpad"
    const val FACE = "face"
    const val L3 = "l3"
    const val R3 = "r3"
    /** The PC's second screen (video in, touches out). */
    const val SCREEN = "screen"

    /** MENU can't be hidden: it is the way back to everything else. */
    fun canHide(key: String) = key != MENU

    fun isCustom(key: String) = key.startsWith("c:")

    /** Every built-in part, in the order the editor lists them. */
    val all = listOf(LT, LB, RB, RT, LSTICK, RSTICK, DPAD, FACE, L3, R3, SYSTEM, MENU, WORDMARK, SCREEN)

    fun name(key: String): Int = when (key) {
        LT -> R.string.part_lt
        LB -> R.string.part_lb
        RB -> R.string.part_rb
        RT -> R.string.part_rt
        MENU -> R.string.part_menu
        SYSTEM -> R.string.part_system
        WORDMARK -> R.string.part_wordmark
        LSTICK -> R.string.part_lstick
        RSTICK -> R.string.part_rstick
        DPAD -> R.string.part_dpad
        FACE -> R.string.part_face
        L3 -> R.string.part_l3
        SCREEN -> R.string.part_screen
        else -> R.string.part_r3
    }
}

/** The layout in use and, while editing, where each part is on screen. */
class PadLayoutScope(
    val layout: PadLayout,
    val editing: Boolean,
    val selected: String?,
    /** Kept across layout changes, so a drag does not lose the outlines. */
    val bounds: MutableMap<String, Rect> = mutableStateMapOf(),
)

val LocalPadLayout = compositionLocalOf<PadLayoutScope?> { null }

/**
 * Applies the user's tweak of [key] to a part of the controller: moved, scaled from its centre,
 * faded. A hidden part is not drawn and takes no touches, in the editor too: it comes back from the
 * editor's list of parts to add. Transforms apply to touches too, so a bigger button is also easier to hit.
 */
@Composable
fun Modifier.tweak(key: String): Modifier {
    val scope = LocalPadLayout.current ?: return this
    val t = scope.layout[key]
    val hiddenNow = t.hidden
    // No outline and no picking for a part that is not there.
    if (hiddenNow && key in scope.bounds) androidx.compose.runtime.SideEffect { scope.bounds.remove(key) }
    return this
        .offset(t.dx.dp, t.dy.dp)
        .then(
            if (hiddenNow) Modifier.layout { m, c ->
                // Measured but not placed: no drawing, no touches.
                val p: Placeable = m.measure(c)
                layout(p.width, p.height) {}
            } else Modifier,
        )
        .graphicsLayer {
            scaleX = t.scale
            scaleY = t.scale
            // A floating stick away under the thumb leaves its home empty: one stick on screen.
            alpha = if (t.floating && !scope.editing && FloatingHeld[key] == true) 0f else t.alpha
        }
        .then(if (scope.editing && !hiddenNow) Modifier.onGloballyPositioned { scope.bounds[key] = it.boundsInRoot() } else Modifier)
}

/** Floating sticks currently held somewhere else than their home, by part key. */
val FloatingHeld = androidx.compose.runtime.mutableStateMapOf<String, Boolean>()
