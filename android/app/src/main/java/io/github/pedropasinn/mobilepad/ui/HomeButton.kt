package io.github.pedropasinn.mobilepad.ui

import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.Color

/** How long HOME is held before it presses Guide on the PC instead of opening the menu. */
const val GUIDE_HOLD_MS = 450L

/** What the MENU part of the controller shows. */
data class MenuContent(val home: Boolean, val recenter: Boolean) {
    /** Nothing to show: the part still keeps its room, so the system buttons under it stay put. */
    val empty get() = !home && !recenter
}

/**
 * HOME sits in the MENU part only where the layout has no system buttons (the HOME among them is
 * the menu button otherwise). Recenter is offered only when it does something: tilt steering is
 * on, or the motion sensor is on and its samples reach something that reads them (a Switch; the
 * PC companion drops motion, its virtual pads have no gyro).
 */
fun menuContent(systemShown: Boolean, steering: Boolean, motionSensor: Boolean, motionReachesTarget: Boolean) =
    MenuContent(home = !systemShown, recenter = steering || (motionSensor && motionReachesTarget))

/**
 * HOME as the menu button: a tap opens the menu, a hold of [GUIDE_HOLD_MS] presses Guide on the PC
 * and lets it go with the finger. The timer lives with the caller; this only keeps the order right
 * (a late timer after the finger is up does nothing).
 */
class HomeGesture {
    enum class Release { OPEN_MENU, RELEASE_GUIDE, NOTHING }

    private var down = false
    private var guide = false

    /** Guide is pressed on the PC right now. */
    val guideDown get() = guide

    fun press() { down = true; guide = false }

    /** The hold time elapsed: true when Guide must be pressed now. */
    fun holdElapsed(): Boolean {
        if (!down || guide) return false
        guide = true
        return true
    }

    fun release(): Release {
        if (!down) return Release.NOTHING
        down = false
        return if (guide) { guide = false; Release.RELEASE_GUIDE } else Release.OPEN_MENU
    }
}

/** The ring around HOME: one colour per kind of connection, red when it dropped, grey with none. */
fun linkColor(kind: StatusKind, link: Link): Color = when {
    kind == StatusKind.ERROR -> Danger
    kind == StatusKind.IDLE || link == Link.NONE -> RingIdle
    link == Link.USB -> RingUsb
    link == Link.BLUETOOTH -> RingBluetooth
    else -> RingWifi
}

val RingUsb = Color(0xFFFF9A4D)
val RingWifi = Color(0xFF2FE0B5)
val RingBluetooth = Color(0xFF5AA2FF)
val RingIdle = Color(0xFF8E89A3)

/** Ring brightness: pulsing ([pulse]) while connecting, dim with no connection, full otherwise. */
fun ringGlow(kind: StatusKind, pulse: Float) = when (kind) {
    StatusKind.BUSY -> pulse
    StatusKind.IDLE -> 0.45f
    else -> 1f
}

/** HOME's mark lights up in the ring's colour only while connected. */
fun homeInk(kind: StatusKind, link: Link): Color =
    if (kind == StatusKind.CONNECTED) linkColor(kind, link) else Color.Unspecified

/**
 * Where the layout editor's toolbar opens. With a part picked: at the top, unless that part is up
 * there. With none: over whichever of the top and bottom bands ([band] tall, in px) covers less
 * of the visible parts, the top on a tie.
 */
fun toolbarOnTop(parts: Collection<Rect>, selected: Rect?, height: Float, band: Float): Boolean {
    if (selected != null) return selected.top > band
    fun covered(top: Float, bottom: Float) = parts.sumOf { r ->
        val h = (minOf(r.bottom, bottom) - maxOf(r.top, top)).coerceAtLeast(0f)
        (h * r.width).toDouble()
    }
    return covered(0f, band) <= covered(height - band, height)
}
