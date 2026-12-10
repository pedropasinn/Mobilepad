package io.github.pedropasinn.mobilepad.auxscreen

/**
 * Where the second screen's picture sits in its view, and where a finger on the view lands on the
 * picture, as the `T` message carries it (0..65535 along each axis). Pure, so it is tested on the JVM.
 *
 * The picture is as large as fits in the view at its own shape, centred; whatever is left are black
 * bars. Today [AuxScreenView] gives the view the picture's shape, so the bars are at most a pixel of
 * rounding, but a view of another shape (a slot that fills its part, a picture whose size the PC
 * changes mid-session) must still map correctly.
 *
 * The bars, decided: a finger that **lands** on a bar is not sent to the PC at all (a thumb resting
 * at the edge of the slot must not click the game); a finger that landed on the picture and **slides**
 * onto a bar stays held at the picture's edge, so a drag does not lift or jump.
 *
 * Crop and rotation are the PC's business (labs/tela-auxiliar/pc/mapa.py): the fraction here is of
 * the picture as shown, which is the picture as sent.
 */
object AuxTouchMap {
    const val WIRE_MAX = 65535

    /** The picture's place in the view, in view pixels. */
    data class Placement(val left: Float, val top: Float, val width: Float, val height: Float)

    /** The picture ([pictureW] × [pictureH]) as large as fits in the view ([viewW] × [viewH]), centred. */
    fun placement(viewW: Float, viewH: Float, pictureW: Int, pictureH: Int): Placement {
        if (viewW <= 0f || viewH <= 0f || pictureW <= 0 || pictureH <= 0) return Placement(0f, 0f, viewW.coerceAtLeast(0f), viewH.coerceAtLeast(0f))
        val k = minOf(viewW / pictureW, viewH / pictureH)
        val w = pictureW * k
        val h = pictureH * k
        return Placement((viewW - w) / 2f, (viewH - h) / 2f, w, h)
    }

    /** A fraction of the picture (0..1, held there) as the wire takes it. */
    fun wire(fraction: Float): Int = (fraction.coerceIn(0f, 1f) * WIRE_MAX).toInt().coerceIn(0, WIRE_MAX)

    /**
     * The finger at ([x], [y]) in the view, as wire values of the picture, or null when it is not to
     * be sent: a finger that just [landed] on a bar, or a view with no size yet. A finger that did not
     * just land (it landed on the picture before) is held at the picture's edge instead.
     */
    fun toPicture(x: Float, y: Float, viewW: Float, viewH: Float, pictureW: Int, pictureH: Int, landed: Boolean): Pair<Int, Int>? {
        val p = placement(viewW, viewH, pictureW, pictureH)
        if (p.width <= 0f || p.height <= 0f) return null
        val fx = (x - p.left) / p.width
        val fy = (y - p.top) / p.height
        // A hair of tolerance: a finger on the last pixel row of a view rounded a pixel larger is on the picture.
        val slack = 0.5f
        val inside = x >= p.left - slack && x <= p.left + p.width + slack && y >= p.top - slack && y <= p.top + p.height + slack
        if (landed && !inside) return null
        return wire(fx) to wire(fy)
    }
}
