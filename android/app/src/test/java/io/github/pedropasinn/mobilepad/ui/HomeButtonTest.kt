package io.github.pedropasinn.mobilepad.ui

import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.Color
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class HomeButtonTest {
    @Test fun tapOpensTheMenu() {
        val g = HomeGesture()
        g.press()
        assertEquals(HomeGesture.Release.OPEN_MENU, g.release())
        assertFalse(g.guideDown)
    }

    @Test fun holdPressesGuideAndReleaseLetsItGo() {
        val g = HomeGesture()
        g.press()
        assertTrue(g.holdElapsed())
        assertTrue(g.guideDown)
        assertFalse("Guide is pressed once per hold", g.holdElapsed())
        assertEquals(HomeGesture.Release.RELEASE_GUIDE, g.release())
        assertFalse(g.guideDown)
    }

    @Test fun lateTimerAfterReleaseDoesNothing() {
        val g = HomeGesture()
        g.press()
        g.release()
        assertFalse(g.holdElapsed())
        assertFalse(g.guideDown)
        assertEquals(HomeGesture.Release.NOTHING, g.release())
    }

    @Test fun everyPressStartsOver() {
        val g = HomeGesture()
        g.press(); g.holdElapsed(); g.release()
        g.press()
        assertEquals(HomeGesture.Release.OPEN_MENU, g.release())
    }

    @Test fun ringColourFollowsTheKindOfConnection() {
        assertEquals(RingUsb, linkColor(StatusKind.CONNECTED, Link.USB))
        assertEquals(RingWifi, linkColor(StatusKind.CONNECTED, Link.WIFI))
        assertEquals(RingBluetooth, linkColor(StatusKind.CONNECTED, Link.BLUETOOTH))
        assertEquals(RingUsb, linkColor(StatusKind.BUSY, Link.USB))
        for (link in Link.values()) {
            assertEquals(Danger, linkColor(StatusKind.ERROR, link))
            assertEquals(RingIdle, linkColor(StatusKind.IDLE, link))
        }
        assertEquals(RingIdle, linkColor(StatusKind.CONNECTED, Link.NONE))
        assertEquals(setOf(RingUsb, RingWifi, RingBluetooth, RingIdle, Danger).size, 5)
    }

    @Test fun ringGlowsSteadyPulsesOrDims() {
        assertEquals(1f, ringGlow(StatusKind.CONNECTED, 0.3f))
        assertEquals(1f, ringGlow(StatusKind.ERROR, 0.3f))
        assertEquals(0.3f, ringGlow(StatusKind.BUSY, 0.3f))
        assertEquals(0.45f, ringGlow(StatusKind.IDLE, 0.3f))
    }

    @Test fun homeMarkLightsOnlyWhenConnected() {
        assertEquals(RingWifi, homeInk(StatusKind.CONNECTED, Link.WIFI))
        assertEquals(Color.Unspecified, homeInk(StatusKind.BUSY, Link.WIFI))
        assertEquals(Color.Unspecified, homeInk(StatusKind.ERROR, Link.USB))
        assertEquals(Color.Unspecified, homeInk(StatusKind.IDLE, Link.NONE))
    }

    @Test fun menuPartShowsHomeOnlyWithoutSystemButtons() {
        assertTrue(menuContent(systemShown = false, steering = false, motionSensor = false, motionReachesTarget = false).home)
        assertFalse(menuContent(systemShown = true, steering = false, motionSensor = false, motionReachesTarget = false).home)
        assertTrue(menuContent(systemShown = true, steering = false, motionSensor = false, motionReachesTarget = false).empty)
    }

    @Test fun recenterOnlyWhenItDoesSomething() {
        fun recenter(steering: Boolean, sensor: Boolean, reaches: Boolean) = menuContent(true, steering, sensor, reaches).recenter
        assertTrue(recenter(steering = true, sensor = false, reaches = false))
        assertTrue(recenter(steering = false, sensor = true, reaches = true))
        assertFalse("the PC drops motion", recenter(steering = false, sensor = true, reaches = false))
        assertFalse(recenter(steering = false, sensor = false, reaches = true))
    }

    @Test fun toolbarOpensOverTheEmptierBand() {
        val h = 1000f
        val band = 200f
        val top = Rect(0f, 0f, 100f, 100f)
        val bottomBig = Rect(0f, 800f, 400f, 1000f)
        assertTrue(toolbarOnTop(listOf(top, bottomBig), null, h, band))
        val topBig = Rect(0f, 0f, 400f, 200f)
        val bottom = Rect(0f, 900f, 100f, 1000f)
        assertFalse(toolbarOnTop(listOf(topBig, bottom), null, h, band))
        assertTrue("tie: top", toolbarOnTop(emptyList(), null, h, band))
    }

    @Test fun toolbarAvoidsThePickedPart() {
        val everythingBelow = listOf(Rect(0f, 800f, 1000f, 1000f))
        assertFalse(toolbarOnTop(everythingBelow, Rect(0f, 10f, 50f, 60f), 1000f, 200f))
        assertTrue(toolbarOnTop(emptyList(), Rect(0f, 500f, 50f, 560f), 1000f, 200f))
    }
}
