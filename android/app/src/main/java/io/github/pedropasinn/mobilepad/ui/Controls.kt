package io.github.pedropasinn.mobilepad.ui

import android.os.Build
import android.view.HapticFeedbackConstants
import android.view.InputDevice
import android.view.View
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.drag
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.addOutline
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathOperation
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.AwaitPointerEventScope
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.protocol.Buttons
import kotlin.math.atan2
import kotlin.math.hypot
import kotlin.math.min

// Controls are moulded on the current [Skin]: each sits in a socket of the shell, with a lit top, a
// drop shadow and its printing. A press sinks it and lights the socket around it in the skin's glow
// colour, wide enough to be seen past the thumb that covers the button.

/** The socket a control sits in: a dark gap in the shell, with the shell's lower lip catching light. */
private fun DrawScope.socket(path: Path, s: Skin) {
    val gap = 2.5.dp.toPx()
    translate(top = 1.5.dp.toPx()) { drawPath(path, Color.White.copy(alpha = 0.16f), style = Stroke(gap * 2)) }
    drawPath(path, lerp(s.shellBottom, s.shadow, 0.85f), style = Stroke(gap * 2))
}

/** Light spilling out of the socket of a pressed control. */
private fun DrawScope.halo(path: Path, s: Skin) {
    for ((width, alpha) in HaloSteps) drawPath(path, s.glow.copy(alpha = alpha), style = Stroke(width.dp.toPx()))
}

private val HaloSteps = listOf(26f to 0.10f, 18f to 0.16f, 11f to 0.28f, 5f to 0.85f)

/** Body of a moulded button, shared by buttons and triggers. */
@Composable
private fun Modifier.moulded(shape: Shape, pressed: Boolean, selected: Boolean = false, tint: Color? = null): Modifier {
    val s = LocalSkin.current
    // A coloured face button is moulded from its own colour: lit top, deeper bottom, darker press.
    val top = tint?.let { lerp(it, Color.White, 0.18f) } ?: lerp(s.buttonTop, Color.White, 0.07f)
    val bottom = tint?.let { lerp(it, Color.Black, 0.24f) } ?: s.buttonBottom
    val down = tint?.let { lerp(it, Color.Black, 0.3f) } ?: s.buttonPressed
    return this
        .drawWithCache {
            val path = Path().apply { addOutline(shape.createOutline(size, layoutDirection, this@drawWithCache)) }
            onDrawBehind {
                if (pressed) halo(path, s)
                socket(path, s)
            }
        }
        .graphicsLayer { val k = if (pressed) 0.95f else 1f; scaleX = k; scaleY = k }
        .shadow(if (pressed) 0.dp else 6.dp, shape, ambientColor = s.shadow, spotColor = s.shadow)
        .clip(shape)
        .drawWithCache {
            val body = Brush.verticalGradient(if (pressed) listOf(lerp(down, Color.Black, 0.22f), down) else listOf(top, bottom))
            // Light from above: a soft dome while up, the shade of the socket's edge while down.
            val light = if (pressed) Brush.verticalGradient(listOf(Color.Black.copy(alpha = 0.35f), Color.Transparent), endY = size.height * 0.35f)
            else Brush.radialGradient(
                listOf(Color.White.copy(alpha = 0.20f), Color.Transparent),
                center = Offset(size.width / 2f, size.height * 0.02f), radius = maxOf(size.width * 0.55f, size.height * 0.62f),
            )
            onDrawBehind { drawRect(body); drawRect(light) }
        }
        .border(
            if (selected) 2.5.dp else 1.dp,
            if (selected) Brush.verticalGradient(listOf(s.glow, s.glow.copy(alpha = 0.6f)))
            else Brush.verticalGradient(0f to Color.White.copy(alpha = if (pressed) 0.06f else 0.34f), 0.45f to Color.Transparent, 1f to Color.White.copy(alpha = 0.07f)),
            shape,
        )
}

/** Momentary button: [onChange] receives true on press and false on release. */
@Composable
fun PadButton(
    label: String,
    onChange: (Boolean) -> Unit,
    modifier: Modifier = Modifier,
    shape: Shape = CircleShape,
    color: Color = Color.Unspecified,
    fontSize: Int = 18,
    /** On/off buttons: lit ring while on. */
    selected: Boolean = false,
    icon: ImageVector? = null,
    /** [Part] key: the imported skin's artwork for this button, when it has one, replaces the body. */
    part: Int? = null,
    /** Pressed as decided by a parent that reads the touches of several buttons; null: by this button's own. */
    held: Boolean? = null,
) {
    val view = LocalView.current
    val s = LocalSkin.current
    val art = part?.let { LocalSkinParts.current[it] }
    val tint = part?.let { s.faceColors?.get(it) }
    val callback by rememberUpdatedState(onChange)
    var touched by remember { mutableStateOf(false) }
    val pressed = held ?: touched
    Box(
        (if (art != null) modifier.graphicsLayer { val k = if (pressed) 0.94f else 1f; scaleX = k; scaleY = k }
        else modifier.moulded(shape, pressed, selected, tint))
            .then(if (held != null) Modifier else Modifier.pointerInput(Unit) {
                awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false)
                    touched = true
                    callback(true)
                    view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                    // finally: a button removed while held (rotation, layout swap) is cancelled
                    // mid-gesture and must still be released, or it stays pressed on the PC.
                    try {
                        // Held until the finger lifts, even when it slides off the edge: a thumb
                        // that rolls while pressing hard must not let go of the accelerator.
                        awaitLift(down.id)
                    } finally {
                        touched = false
                        callback(false)
                    }
                }
            }),
        contentAlignment = Alignment.Center,
    ) {
        if (art != null) {
            // The artwork carries its own printing; a press darkens it.
            Image(art, label, Modifier.matchParentSize().clip(shape), contentScale = ContentScale.Fit,
                colorFilter = if (pressed) ColorFilter.tint(Color.Black.copy(alpha = 0.3f), BlendMode.SrcAtop) else null)
            return@Box
        }
        val ink = when {
            color != Color.Unspecified -> color
            selected || (pressed && tint == null) -> s.glow
            // Whichever of white or a near-black reads better on the coloured body.
            tint != null -> if (tint.luminance() < 0.179f) Color.White else Color(0xFF2A2620)
            else -> s.buttonInk
        }
        if (icon != null) {
            Icon(icon, label, tint = ink, modifier = Modifier.size((fontSize + 4).dp))
        } else {
            Text(label, color = ink, fontSize = fontSize.sp, fontWeight = FontWeight.Black, fontFamily = Rounded)
        }
    }
}

/** Suspends until the finger [id] lifts (or the system takes the gesture away), wherever it moves. */
private suspend fun AwaitPointerEventScope.awaitLift(id: PointerId) {
    do {
        val finger = awaitPointerEvent().changes.firstOrNull { it.id == id }
    } while (finger != null && finger.pressed)
}

/**
 * Touch surface of the four action buttons ([FacePress]): reports the mask held by all the fingers
 * on it, as one change, so rolling from one button to another is a single state for the game.
 */
@Composable
internal fun Modifier.faceTouch(onMask: (Int) -> Unit): Modifier {
    val view = LocalView.current
    val callback by rememberUpdatedState(onMask)
    return pointerInput(Unit) {
        val fingers = HashMap<PointerId, Int>()
        var current = 0
        fun report() {
            val mask = fingers.values.fold(0) { m, v -> m or v }
            if (mask == current) return
            if (mask and current.inv() != 0) view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
            current = mask
            callback(mask)
        }
        try {
            awaitPointerEventScope {
                while (true) {
                    for (c in awaitPointerEvent().changes) {
                        val button = size.width / 3f
                        val mask = if (!c.pressed) 0 else FacePress.mask(
                            (c.position.x - size.width / 2f) / button, (c.position.y - size.height / 2f) / button, held = c.id in fingers,
                        )
                        if (mask == 0) fingers.remove(c.id) else fingers[c.id] = mask
                    }
                    report()
                }
            }
        } finally { // the layout changed under the thumb: nothing may stay pressed on the PC
            fingers.clear()
            report()
        }
    }
}

/** Label printed on the shell under or beside a button (MENU, SELECT, START). */
@Composable
fun ShellLabel(text: String, modifier: Modifier = Modifier) {
    Text(
        text.uppercase(),
        color = LocalSkin.current.shellInk,
        fontSize = 10.sp,
        fontWeight = FontWeight.ExtraBold,
        fontFamily = Rounded,
        letterSpacing = 1.sp,
        modifier = modifier,
    )
}

/** Analog stick in a recess of the shell: [onMove] receives x/y in -1..1 with up positive. */
@Composable
fun Stick(
    onMove: (Float, Float) -> Unit,
    modifier: Modifier = Modifier,
    size: Dp = 150.dp,
) {
    val callback by rememberUpdatedState(onMove)
    val s = LocalSkin.current
    val knobArt = LocalSkinParts.current[Part.STICK]
    UnbufferedTouch()
    var knob by remember { mutableStateOf(Offset.Zero) }
    var held by remember { mutableStateOf(false) }
    Canvas(
        modifier
            .size(size)
            .pointerInput(Unit) {
                val radius = min(this.size.width, this.size.height) / 2f
                val center = Offset(this.size.width / 2f, this.size.height / 2f)
                fun update(position: Offset) {
                    var d = position - center
                    val length = d.getDistance()
                    if (length > radius) d = d * (radius / length)
                    knob = d
                    callback(d.x / radius, -d.y / radius)
                }
                awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false)
                    held = true
                    update(down.position)
                    try {
                        drag(down.id) { change -> update(change.position) }
                    } finally { // also when the stick leaves the screen while held
                        held = false
                        knob = Offset.Zero
                        callback(0f, 0f)
                    }
                }
            },
    ) {
        drawStick(s, knobArt, knob, held)
    }
}

/**
 * A stick's well and knob, [knob] being the knob's offset from the centre. Used by [Stick] and
 * by the floating stick drawn where the thumb lands.
 */
internal fun androidx.compose.ui.graphics.drawscope.DrawScope.drawStick(
    s: Skin,
    knobArt: androidx.compose.ui.graphics.ImageBitmap?,
    knob: Offset,
    held: Boolean,
) {
    val radius = min(size.width, size.height) / 2f
    val edge = 2.dp.toPx()
    // Recess: the shell's lower lip catches light, the bowl darkens towards its wall and under the top edge.
    drawCircle(Color.White.copy(alpha = 0.16f), radius - edge / 2, center + Offset(0f, edge * 0.7f), style = Stroke(edge))
    drawCircle(s.well, radius)
    drawCircle(Brush.radialGradient(0f to Color.Transparent, 0.62f to s.shadow.copy(alpha = 0.14f), 1f to s.shadow.copy(alpha = 0.55f), radius = radius), radius)
    drawCircle(Brush.verticalGradient(listOf(s.shadow.copy(alpha = 0.55f), Color.Transparent), startY = center.y - radius, endY = center.y), radius)
    // Where the knob's centre can reach, and the four straight directions.
    drawCircle(Color.White.copy(alpha = 0.07f), radius * 0.70f, style = Stroke(1.dp.toPx()))
    for (i in 0 until 4) rotate(i * 90f) {
        drawCircle(s.glow.copy(alpha = if (held) 0.75f else 0.30f), radius * 0.028f, center - Offset(0f, radius * 0.86f))
    }
    if (held) {
        drawCircle(s.glow.copy(alpha = 0.28f), radius - edge, style = Stroke(edge))
        // The wall lights up where the stick points, stronger the further it is pushed: seen past the thumb.
        val push = (knob.getDistance() / radius).coerceIn(0f, 1f)
        if (push > 0.12f) {
            val angle = Math.toDegrees(atan2(knob.y, knob.x).toDouble()).toFloat()
            val r = radius - edge * 1.5f
            drawArc(
                s.glow.copy(alpha = 0.25f + 0.75f * push), angle - 32f, 64f, useCenter = false,
                topLeft = center - Offset(r, r), size = Size(2 * r, 2 * r), style = Stroke(edge * 2.4f, cap = StrokeCap.Round),
            )
        }
    }
    // Knob: the skin's artwork, or shadow, grip ring and concave cap.
    val k = radius * 0.46f
    val c = center + knob
    if (knobArt != null) {
        drawImage(knobArt, dstOffset = IntOffset((c.x - k).toInt(), (c.y - k).toInt()), dstSize = IntSize((2 * k).toInt(), (2 * k).toInt()))
        return
    }
    val under = c + Offset(0f, k * 0.20f)
    drawCircle(Brush.radialGradient(0.62f to s.shadow.copy(alpha = 0.75f), 1f to Color.Transparent, center = under, radius = k * 1.32f), k * 1.32f, under)
    drawCircle(Brush.verticalGradient(listOf(lerp(s.buttonTop, Color.White, 0.10f), s.buttonBottom), startY = c.y - k, endY = c.y + k), k, c)
    for (i in 0 until 36) rotate(i * 10f, c) {
        drawLine(Color.Black.copy(alpha = 0.30f), c - Offset(0f, k * 0.96f), c - Offset(0f, k * 0.85f), strokeWidth = k * 0.045f)
    }
    drawCircle(
        Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.34f), Color.White.copy(alpha = 0.04f)), startY = c.y - k, endY = c.y + k),
        k - 1f, c, style = Stroke(1.dp.toPx()),
    )
    val cap = k * 0.76f
    drawCircle(Brush.verticalGradient(listOf(s.buttonBottom, lerp(s.buttonTop, Color.White, 0.06f)), startY = c.y - cap, endY = c.y + cap), cap, c)
    drawCircle(Brush.verticalGradient(listOf(Color.Transparent, Color.White.copy(alpha = 0.22f)), startY = c.y, endY = c.y + cap), cap - 1f, c, style = Stroke(1.dp.toPx()))
    if (held) drawCircle(s.glow.copy(alpha = 0.9f), k + edge / 2, c, style = Stroke(edge))
}

/** 8-way D-pad moulded as one cross: [onChange] receives the mask of pressed directions. */
@Composable
fun DPad(
    onChange: (Int) -> Unit,
    modifier: Modifier = Modifier,
    size: Dp = 140.dp,
) {
    val view = LocalView.current
    val s = LocalSkin.current
    val art = LocalSkinParts.current[Part.DPAD]
    val callback by rememberUpdatedState(onChange)
    var current by remember { mutableIntStateOf(0) }
    UnbufferedTouch()
    Canvas(
        modifier
            .size(size)
            .graphicsLayer { if (art != null) compositingStrategy = CompositingStrategy.Offscreen }
            .pointerInput(Unit) {
                val center = Offset(this.size.width / 2f, this.size.height / 2f)
                val deadZone = min(this.size.width, this.size.height) * 0.12f
                fun update(position: Offset) {
                    val d = position - center
                    val mask = if (hypot(d.x, d.y) < deadZone) 0 else directionMask(atan2(-d.y, d.x))
                    if (mask != current) {
                        current = mask
                        callback(mask)
                        if (mask != 0) view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
                    }
                }
                awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false)
                    update(down.position)
                    try {
                        drag(down.id) { change -> update(change.position) }
                    } finally { // also when the D-pad leaves the screen while held
                        current = 0
                        callback(0)
                    }
                }
            },
    ) {
        val w = this.size.width
        val arm = w / 3f
        if (art != null) {
            // Fit the artwork, then fade its corners: the cut-out may carry a bit of the skin's shell.
            val fit = min(w / art.width, this.size.height / art.height)
            val dw = art.width * fit
            val dh = art.height * fit
            drawImage(art, dstOffset = IntOffset(((w - dw) / 2).toInt(), ((this.size.height - dh) / 2).toInt()), dstSize = IntSize(dw.toInt(), dh.toInt()))
            fun shade(x: Float, y: Float, on: Boolean) { if (on) drawCircle(Color.Black.copy(alpha = 0.28f), arm * 0.48f, Offset(x, y)) }
            shade(w / 2, arm / 2, current and Buttons.DPAD_UP != 0)
            shade(w / 2, w - arm / 2, current and Buttons.DPAD_DOWN != 0)
            shade(arm / 2, w / 2, current and Buttons.DPAD_LEFT != 0)
            shade(w - arm / 2, w / 2, current and Buttons.DPAD_RIGHT != 0)
            drawRect(
                Brush.radialGradient(0f to Color.Black, 0.74f to Color.Black, 1f to Color.Transparent, radius = w * 0.707f),
                blendMode = BlendMode.DstIn,
            )
            return@Canvas
        }
        val cross = crossPath(w, arm, arm * 0.22f)
        if (current != 0) halo(cross, s)
        socket(cross, s)
        translate(top = w * 0.03f) { drawPath(cross, s.shadow.copy(alpha = 0.55f)) }
        drawPath(cross, Brush.verticalGradient(listOf(lerp(s.buttonTop, Color.White, 0.07f), s.buttonBottom)))
        // Each arm slopes up to its tip; a pressed one sinks.
        clipPath(cross) {
            drawRect(Brush.radialGradient(listOf(s.shadow.copy(alpha = 0.5f), Color.Transparent), radius = arm * 0.95f))
            fun lit(x: Float, y: Float, on: Boolean) { if (on) { drawRect(s.buttonPressed, Offset(x, y), Size(arm, arm)); drawRect(s.glow.copy(alpha = 0.22f), Offset(x, y), Size(arm, arm)) } }
            lit(arm, 0f, current and Buttons.DPAD_UP != 0)
            lit(arm, arm * 2, current and Buttons.DPAD_DOWN != 0)
            lit(0f, arm, current and Buttons.DPAD_LEFT != 0)
            lit(arm * 2, arm, current and Buttons.DPAD_RIGHT != 0)
        }
        drawPath(cross, Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.32f), Color.White.copy(alpha = 0.05f))), style = Stroke(1.dp.toPx()))
        drawCircle(Brush.verticalGradient(listOf(s.buttonBottom, lerp(s.buttonTop, Color.White, 0.06f)), startY = w / 2 - arm * 0.3f, endY = w / 2 + arm * 0.3f), arm * 0.28f)
        for ((angle, mask) in listOf(0f to Buttons.DPAD_UP, 90f to Buttons.DPAD_RIGHT, 180f to Buttons.DPAD_DOWN, 270f to Buttons.DPAD_LEFT))
            rotate(angle) { arrow(w, arm, if (current and mask != 0) s.glow else s.buttonInk) }
    }
}

/** Plus sign with rounded outer corners: the union of two rounded bars. */
private fun crossPath(w: Float, arm: Float, r: Float): Path {
    val h = Path().apply { addRoundRect(RoundRect(0f, arm, w, arm * 2, CornerRadius(r))) }
    val v = Path().apply { addRoundRect(RoundRect(arm, 0f, arm * 2, w, CornerRadius(r))) }
    return Path().apply { op(h, v, PathOperation.Union) }
}

/** Small triangle near the top end of the cross; rotated for the other arms. */
private fun DrawScope.arrow(w: Float, arm: Float, color: Color) {
    val cx = w / 2f
    val tip = arm * 0.32f
    val half = arm * 0.16f
    val path = Path().apply {
        moveTo(cx, tip)
        lineTo(cx + half, tip + half * 1.3f)
        lineTo(cx - half, tip + half * 1.3f)
        close()
    }
    drawPath(path, color)
}

/** Splits the circle in 8 sectors of 45°; diagonals press two directions. */
private fun directionMask(angle: Float): Int {
    val sector = Math.floorMod(Math.round(angle / (Math.PI / 4)).toInt(), 8)
    return when (sector) {
        0 -> Buttons.DPAD_RIGHT
        1 -> Buttons.DPAD_RIGHT or Buttons.DPAD_UP
        2 -> Buttons.DPAD_UP
        3 -> Buttons.DPAD_UP or Buttons.DPAD_LEFT
        4 -> Buttons.DPAD_LEFT
        5 -> Buttons.DPAD_LEFT or Buttons.DPAD_DOWN
        6 -> Buttons.DPAD_DOWN
        else -> Buttons.DPAD_DOWN or Buttons.DPAD_RIGHT
    }
}

val TriggerShape = RoundedCornerShape(topStart = 22.dp, topEnd = 22.dp, bottomStart = 10.dp, bottomEnd = 10.dp)

/**
 * Touch moves are normally batched once per frame and resampled about 5 ms in the past; while
 * [unbuffered] is on, each move reaches the stick/D-pad as soon as the screen reports it (on
 * Android 11+). Turned on only while a Wi-Fi/USB host is connected: it raises the state rate to
 * the touch sampling rate, which a TCP/UDP link takes easily but a Bluetooth HID link may not.
 */
object TouchDispatch {
    var unbuffered by mutableStateOf(false)
}

/** Holders per view: the request is per view, and two sticks share it. Main thread only. */
private val unbufferedHolders = java.util.WeakHashMap<View, Int>()

@Composable
internal fun UnbufferedTouch() {
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R || !TouchDispatch.unbuffered) return
    val view = LocalView.current
    DisposableEffect(view) {
        val n = (unbufferedHolders[view] ?: 0) + 1
        unbufferedHolders[view] = n
        if (n == 1) view.requestUnbufferedDispatch(InputDevice.SOURCE_CLASS_POINTER)
        onDispose {
            val left = (unbufferedHolders[view] ?: 1) - 1
            if (left > 0) {
                unbufferedHolders[view] = left
            } else {
                unbufferedHolders.remove(view)
                view.requestUnbufferedDispatch(InputDevice.SOURCE_CLASS_NONE)
            }
        }
    }
}
