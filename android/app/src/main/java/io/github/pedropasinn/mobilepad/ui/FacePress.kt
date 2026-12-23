package io.github.pedropasinn.mobilepad.ui

import io.github.pedropasinn.mobilepad.protocol.Buttons
import kotlin.math.hypot

/**
 * Which of the four action buttons a thumb at a point presses. The buttons are one surface, as under
 * a real thumb: it can roll from one to the next without lifting, resting between two presses both
 * (run and jump), and a touch that slips off the edge keeps the nearest one.
 * [x], [y]: from the centre of the cross, in button diameters, y down. The buttons are one diameter
 * from the centre.
 */
internal object FacePress {
    /** A second button is pressed too when the thumb is this close to its centre (its edge is at 0.5). */
    const val BOTH = 0.80f
    /** A press starts on a button or this close to one; the middle of the cross and the corners start none. */
    const val START = 0.80f

    private val centres = listOf(
        Triple(Buttons.Y, 0f, -1f), Triple(Buttons.X, -1f, 0f), Triple(Buttons.B, 1f, 0f), Triple(Buttons.A, 0f, 1f),
    )

    /** [held]: the finger is already pressing: it never lets go by moving, only by lifting. */
    fun mask(x: Float, y: Float, held: Boolean): Int {
        val near = centres.map { (mask, cx, cy) -> mask to hypot(x - cx, y - cy) }.sortedBy { it.second }
        if (!held && near[0].second > START) return 0
        val both = near[1].second <= BOTH
        return near[0].first or if (both) near[1].first else 0
    }
}
