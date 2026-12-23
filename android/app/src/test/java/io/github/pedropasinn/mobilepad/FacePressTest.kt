package io.github.pedropasinn.mobilepad

import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.ui.FacePress
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Test
import kotlin.math.cos
import kotlin.math.sin

class FacePressTest {
    @Test fun `the centre of each button presses it alone`() {
        assertEquals(Buttons.Y, FacePress.mask(0f, -1f, false))
        assertEquals(Buttons.X, FacePress.mask(-1f, 0f, false))
        assertEquals(Buttons.B, FacePress.mask(1f, 0f, false))
        assertEquals(Buttons.A, FacePress.mask(0f, 1f, false))
    }

    @Test fun `between two buttons both are pressed`() {
        assertEquals(Buttons.A or Buttons.B, FacePress.mask(0.5f, 0.5f, false))
        assertEquals(Buttons.X or Buttons.Y, FacePress.mask(-0.5f, -0.5f, false))
    }

    @Test fun `most of a button is still only that button`() {
        for (i in 0 until 360 step 10) {
            val a = Math.toRadians(i.toDouble())
            assertEquals("at $i°", Buttons.A, FacePress.mask(0.35f * cos(a).toFloat(), 1f + 0.35f * sin(a).toFloat(), false))
        }
    }

    @Test fun `the middle and the corners start nothing`() {
        assertEquals(0, FacePress.mask(0f, 0f, false))
        assertEquals(0, FacePress.mask(1.4f, 1.4f, false))
    }

    @Test fun `a finger that is pressing never lets go by sliding`() {
        var x = -2f
        while (x <= 2f) { assertNotEquals(0, FacePress.mask(x, 0.3f, true)); x += 0.05f }
        assertEquals(Buttons.A, FacePress.mask(0f, 1.9f, true))
    }

    @Test fun `rolling from A to B passes through both`() {
        val seen = (0..20).map { FacePress.mask(it / 20f, 1f - it / 20f, it > 0) }.distinct()
        assertEquals(listOf(Buttons.A, Buttons.A or Buttons.B, Buttons.B), seen)
    }
}
