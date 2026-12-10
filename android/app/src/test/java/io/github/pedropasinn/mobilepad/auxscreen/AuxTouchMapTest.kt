package io.github.pedropasinn.mobilepad.auxscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AuxTouchMapTest {
    private fun at(x: Float, y: Float, vw: Float, vh: Float, pw: Int, ph: Int, landed: Boolean = true) =
        AuxTouchMap.toPicture(x, y, vw, vh, pw, ph, landed)

    @Test fun sameShapeIsPlainFractions() {
        // 500 × 384 dp slot at 2.8125 px/dp, a 4:3 picture: the view already has its shape
        assertEquals(0 to 0, at(0f, 0f, 1440f, 1080f, 960, 720))
        assertEquals(65535 to 65535, at(1440f, 1080f, 1440f, 1080f, 960, 720))
        assertEquals(32767 to 16383, at(720f, 270f, 1440f, 1080f, 960, 720))
    }

    @Test fun barsLeftAndRight() {
        // a 4:3 picture in a 16:9 view: 1440 × 1080 in 1920 × 1080, bars of 240 px each side
        val p = AuxTouchMap.placement(1920f, 1080f, 960, 720)
        assertEquals(AuxTouchMap.Placement(240f, 0f, 1440f, 1080f), p)
        assertEquals(0 to 32767, at(240f, 540f, 1920f, 1080f, 960, 720))
        assertEquals(32767 to 32767, at(960f, 540f, 1920f, 1080f, 960, 720))
        assertNull(at(100f, 540f, 1920f, 1080f, 960, 720))
        assertNull(at(1800f, 540f, 1920f, 1080f, 960, 720))
    }

    @Test fun barsAboveAndBelow() {
        // a rotated (portrait) picture of 720 × 1280 is wider-than-tall view: bars left/right;
        // a 1280 × 720 picture in a square view: bars above and below
        val p = AuxTouchMap.placement(1000f, 1000f, 1280, 720)
        assertEquals(1000f, p.width, 1e-3f); assertEquals(562.5f, p.height, 1e-3f); assertEquals(218.75f, p.top, 1e-3f)
        assertNull(at(500f, 100f, 1000f, 1000f, 1280, 720))
        assertEquals(32767 to 0, at(500f, 218.75f, 1000f, 1000f, 1280, 720))
    }

    @Test fun aFingerThatSlidesOntoABarIsHeldAtTheEdge() {
        assertEquals(0 to 32767, at(100f, 540f, 1920f, 1080f, 960, 720, landed = false))
        assertEquals(65535 to 65535, at(5000f, 5000f, 1920f, 1080f, 960, 720, landed = false))
    }

    @Test fun roundingPixelCountsAsPicture() {
        // the view rounded a pixel wider than the picture's shape: its last column still counts
        assertEquals(65535 to 32767, at(1441f, 540f, 1441f, 1080f, 960, 720))
    }

    @Test fun noSizeYetSendsNothing() {
        assertNull(at(10f, 10f, 0f, 0f, 960, 720))
    }

    @Test fun wireValuesStayInRange() {
        assertEquals(0, AuxTouchMap.wire(-0.5f))
        assertEquals(65535, AuxTouchMap.wire(1.5f))
        assertEquals(32767, AuxTouchMap.wire(0.5f))
    }
}
