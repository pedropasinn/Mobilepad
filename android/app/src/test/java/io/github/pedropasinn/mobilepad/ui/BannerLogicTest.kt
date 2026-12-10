package io.github.pedropasinn.mobilepad.ui

import org.junit.Assert.assertEquals
import org.junit.Test

class BannerLogicTest {
    @Test
    fun firstConnectionShowsNothing() {
        val l = BannerLogic()
        assertEquals(BannerState.NONE to false, l.next(StatusKind.BUSY))
        assertEquals(BannerState.NONE to false, l.next(StatusKind.ERROR))
        assertEquals(BannerState.NONE to false, l.next(StatusKind.CONNECTED))
    }

    @Test
    fun dropVibratesOnceAndReturnIsSaid() {
        val l = BannerLogic()
        l.next(StatusKind.CONNECTED)
        assertEquals(BannerState.RECONNECTING to true, l.next(StatusKind.BUSY))
        // Retries flip between BUSY and ERROR without buzzing again.
        assertEquals(BannerState.LOST to false, l.next(StatusKind.ERROR))
        assertEquals(BannerState.RECONNECTING to false, l.next(StatusKind.BUSY))
        assertEquals(BannerState.BACK to true, l.next(StatusKind.CONNECTED))
        assertEquals(BannerState.NONE to false, l.next(StatusKind.CONNECTED))
    }

    @Test
    fun userDisconnectClearsEverything() {
        val l = BannerLogic()
        l.next(StatusKind.CONNECTED)
        l.next(StatusKind.BUSY)
        assertEquals(BannerState.NONE to false, l.next(StatusKind.IDLE))
        assertEquals(BannerState.NONE to false, l.next(StatusKind.BUSY))
    }
}
