package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.net.WifiConnection
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.random.Random

class BtLinkPolicyTest {
    @Test fun aLinuxComputerThatDoesNotSayWhatItIsCanBeChosen() {
        assertTrue(BluetoothGamepad.canBeHost(0x0000, 0x0000)) // BlueZ without a chassis type
        assertTrue(BluetoothGamepad.canBeHost(0x0100, 0x010C)) // laptop
        assertTrue(!BluetoothGamepad.canBeHost(0x0400, 0x0404)) // headset
        assertTrue(!BluetoothGamepad.canBeHost(0x0500, 0x0508)) // another controller
    }

    @Test fun paceStaysAtBaseWhileTheRadioKeepsUp() {
        val pace = AdaptivePace(12)
        for (t in 0L..10_000L step 12) assertEquals(12, pace.onSent(true, 0.5, t))
    }

    @Test fun refusedReportsWidenTheGapOneStepASecondUpTo24() {
        val pace = AdaptivePace(12)
        assertEquals(16, pace.onSent(false, 0.5, 0))
        assertEquals(16, pace.onSent(false, 0.5, 500)) // not twice in a second
        assertEquals(20, pace.onSent(false, 0.5, 1_000))
        assertEquals(24, pace.onSent(true, 20.0, 2_000)) // a slow call counts as trouble too
        assertEquals(24, pace.onSent(false, 0.5, 3_000)) // ceiling
    }

    @Test fun calmComesBackAStepEveryFiveSeconds() {
        val pace = AdaptivePace(12)
        pace.onSent(false, 0.5, 0); pace.onSent(false, 0.5, 1_000)
        assertEquals(20, pace.onSent(true, 0.5, 4_000))
        assertEquals(16, pace.onSent(true, 0.5, 6_000))
        assertEquals(16, pace.onSent(true, 0.5, 9_000))
        assertEquals(12, pace.onSent(true, 0.5, 11_000))
    }

    @Test fun pacingOffStaysOff() = assertEquals(0, AdaptivePace(0).onSent(false, 50.0, 0))

    @Test fun connectWaitsARandomMomentLongerAfterEachTry() {
        val backoff = ConnectBackoff(Random(1))
        val first = backoff.delayMs(0)!!
        assertTrue(first in 300L..1_500L)
        backoff.tried(0)
        assertTrue(backoff.delayMs(1)!! in 600L..3_000L)
    }

    @Test fun connectGivesUpAfterFourTriesInAMinute() {
        val backoff = ConnectBackoff(Random(2))
        repeat(4) { backoff.tried(it * 1_000L) }
        assertNull(backoff.delayMs(5_000))
        assertTrue(backoff.delayMs(61_500) != null) // the oldest tries left the window
        backoff.reset()
        assertTrue(backoff.delayMs(61_600)!! <= 1_500L)
    }

    @Test fun reconnectStartsQuick() {
        assertEquals(listOf(250L, 500L, 1_000L, 1_000L, 3_000L), listOf(1, 2, 3, 10, 11).map(WifiConnection::reconnectDelayMs))
    }
}
