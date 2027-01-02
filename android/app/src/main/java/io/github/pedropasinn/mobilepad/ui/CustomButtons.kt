package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.runtime.rememberCoroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.delay
import kotlinx.coroutines.Job
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.protocol.Buttons
import org.json.JSONArray
import org.json.JSONObject

/** What a custom button presses: a button of the virtual pad, or a whole trigger. */
enum class CustomOut(val label: String, val mask: Int = 0, val trigger: Int = 0) {
    A("A", Buttons.A), B("B", Buttons.B), X("X", Buttons.X), Y("Y", Buttons.Y),
    LB("LB", Buttons.LEFT_SHOULDER), RB("RB", Buttons.RIGHT_SHOULDER),
    LT("LT", trigger = 1), RT("RT", trigger = 2),
    UP("↑", Buttons.DPAD_UP), DOWN("↓", Buttons.DPAD_DOWN), LEFT("←", Buttons.DPAD_LEFT), RIGHT("→", Buttons.DPAD_RIGHT),
    L3("L3", Buttons.LEFT_THUMB), R3("R3", Buttons.RIGHT_THUMB),
    BACK("Back", Buttons.BACK), START("Start", Buttons.START),
    /** Not a pad button: switches to the other layout (e.g. race ⇄ menus). */
    SWAP("⇄");

    val isSwap get() = this == SWAP

    /**
     * [owner] (the button's id) holds the output on its own: letting go of another control with the
     * same output (the face button A under a latched "gas" A) does not release it.
     */
    fun press(input: GamepadInput, down: Boolean, owner: String = "custom:$name") {
        if (!isSwap) input.hold(owner, mask, leftTrigger = trigger == 1, rightTrigger = trigger == 2, down = down)
    }
}

/**
 * The output as printed on the controller in use: what is sent never changes (positions, like the
 * pad), only the name, so with Nintendo names the south button reads "B" here too.
 */
fun CustomOut.shown(names: ButtonNames): String = when (names) {
    ButtonNames.NINTENDO -> when (this) {
        CustomOut.A -> "B"; CustomOut.B -> "A"; CustomOut.X -> "Y"; CustomOut.Y -> "X"
        CustomOut.LB -> "L"; CustomOut.RB -> "R"; CustomOut.LT -> "ZL"; CustomOut.RT -> "ZR"
        CustomOut.BACK -> "−"; CustomOut.START -> "+"
        else -> label
    }
    ButtonNames.PLAYSTATION -> when (this) {
        CustomOut.A -> "✕"; CustomOut.B -> "○"; CustomOut.X -> "□"; CustomOut.Y -> "△"
        CustomOut.LB -> "L1"; CustomOut.RB -> "R1"; CustomOut.LT -> "L2"; CustomOut.RT -> "R2"
        CustomOut.BACK -> "Share"; CustomOut.START -> "Options"
        else -> label
    }
    else -> when (this) {
        CustomOut.BACK -> "View"; CustomOut.START -> "Menu"
        else -> label
    }
}

/**
 * A button the user adds to a layout: a name printed on it, what it presses, where its centre is
 * (fractions of the controller's area, so it fits any screen), its diameter, and whether a press
 * latches it (pressed once it stays held until pressed again, e.g. the accelerator).
 */
data class CustomButton(
    val id: String,
    val label: String,
    val out: CustomOut,
    val fx: Float,
    val fy: Float,
    val size: Float = 72f,
    val latch: Boolean = false,
    /** Icon key (see [SliceIcons]) printed instead of the name; "" prints the name. */
    val icon: String = "",
) {
    /** Key of this button in the layout tweaks (moved, resized, faded, hidden like any part). */
    val key get() = "c:$id"

    fun toJson(): JSONObject = JSONObject().put("id", id).put("label", label).put("out", out.name)
        .put("fx", fx.toDouble()).put("fy", fy.toDouble()).put("size", size.toDouble()).put("latch", latch).put("icon", icon)

    companion object {
        fun fromJson(o: JSONObject) = CustomButton(
            o.optString("id"), o.optString("label"),
            runCatching { CustomOut.valueOf(o.optString("out")) }.getOrDefault(CustomOut.A),
            o.optDouble("fx", 0.5).toFloat(), o.optDouble("fy", 0.5).toFloat(),
            o.optDouble("size", 72.0).toFloat(), o.optBoolean("latch", false), o.optString("icon"),
        )

        fun listToJson(list: List<CustomButton>) = JSONArray().apply { list.forEach { put(it.toJson()) } }.toString()

        fun listFromJson(s: String): List<CustomButton> = runCatching {
            val a = JSONArray(s)
            (0 until a.length()).map { fromJson(a.getJSONObject(it)) }
                .filter { it.id.isNotEmpty() && it.fx.isFinite() && it.fy.isFinite() && it.size.isFinite() }
        }.getOrDefault(emptyList())

        fun newId() = System.currentTimeMillis().toString(36)
    }
}

/** How long a latching button must be held to lock on. */
const val LATCH_HOLD_MS = 250L

/**
 * The layout's custom buttons, placed over the controller area ([w] × [h]). A latching button
 * shows a lit ring while it holds its output.
 */
@Composable
fun BoxScope.CustomButtonsLayer(buttons: List<CustomButton>, input: GamepadInput, w: Dp, h: Dp, enabled: Boolean = true, onSwap: () -> Unit = {}) {
    // A button still latched in the input (this layer was rebuilt by a rotation) keeps its lit ring.
    val latched = remember { mutableStateMapOf<String, Boolean>().apply { buttons.filter { it.latch && input.isHeld(it.id) }.forEach { put(it.id, true) } } }
    // The app left the foreground: everything was released, so no ring stays lit.
    val resets by input.resets.collectAsState()
    androidx.compose.runtime.LaunchedEffect(resets) { if (resets > 0) latched.clear() }
    // Per button: the timer that latches it while held, and whether this press only released it.
    val timers = remember { mutableMapOf<String, Job>() }
    val releasing = remember { mutableSetOf<String>() }
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    for (b in buttons) {
        val on = latched[b.id] == true
        PadButton(
            b.label,
            { down ->
                // While the layout is being edited a touch only selects and moves: no press, and
                // above all no layout swap in the middle of an edit (it moved the edits to the
                // other layout).
                if (!enabled) {
                    Unit
                } else if (b.out.isSwap) {
                    if (down) {
                        // Leaving this layout: let go of anything it latched.
                        buttons.filter { latched[it.id] == true }.forEach { it.out.press(input, false, it.id) }
                        latched.clear()
                        onSwap()
                    }
                } else if (b.latch) {
                    // A tap is an ordinary press; held for LATCH_HOLD_MS it locks on and stays held
                    // after release. A tap on a locked button lets it go.
                    if (down) {
                        if (latched[b.id] == true) {
                            latched[b.id] = false
                            releasing += b.id
                            b.out.press(input, false, b.id)
                            buzz(context, locked = false)
                        } else {
                            b.out.press(input, true, b.id)
                            timers[b.id] = scope.launch { delay(LATCH_HOLD_MS); latched[b.id] = true; buzz(context, locked = true) }
                        }
                    } else {
                        timers.remove(b.id)?.cancel()
                        if (!releasing.remove(b.id) && latched[b.id] != true) b.out.press(input, false, b.id)
                    }
                } else {
                    b.out.press(input, down, b.id)
                }
            },
            Modifier
                .align(Alignment.TopStart)
                .offset(w * b.fx - b.size.dp / 2, h * b.fy - b.size.dp / 2)
                .tweak(b.key)
                .size(b.size.dp),
            // A symbol (an arrow, a letter) is printed big; a word is fitted to the button.
            icon = SliceIcons.resolve(b.icon),
            fontSize = if (SliceIcons.resolve(b.icon) != null) (b.size / 1.9f - 4).toInt().coerceIn(16, 60) else if (b.label.length <= 2) (b.size / 2.4f).toInt().coerceIn(14, 34) else (b.size / 5.2f).toInt().coerceIn(10, 18),
            selected = on,
        )
    }
}

/**
 * Felt without looking: a strong double knock when a button locks on, a light tick when it lets go.
 * Independent of the system touch-feedback setting.
 */
private fun buzz(context: android.content.Context, locked: Boolean) {
    val vibrator = if (android.os.Build.VERSION.SDK_INT >= 31) {
        context.getSystemService(android.os.VibratorManager::class.java)?.defaultVibrator
    } else {
        @Suppress("DEPRECATION") context.getSystemService(android.os.Vibrator::class.java)
    } ?: return
    val effect = when {
        android.os.Build.VERSION.SDK_INT >= 29 -> android.os.VibrationEffect.createPredefined(
            if (locked) android.os.VibrationEffect.EFFECT_DOUBLE_CLICK else android.os.VibrationEffect.EFFECT_TICK,
        )
        locked -> android.os.VibrationEffect.createWaveform(longArrayOf(0, 35, 60, 35), -1)
        else -> android.os.VibrationEffect.createOneShot(15, android.os.VibrationEffect.DEFAULT_AMPLITUDE)
    }
    runCatching { vibrator.vibrate(effect) }
}
