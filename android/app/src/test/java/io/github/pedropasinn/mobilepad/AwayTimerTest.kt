package io.github.pedropasinn.mobilepad

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AwayTimerTest {
    private var now = 1_000L
    private var limit = AwayLimit.MIN_5.ms
    private var linked = true
    private var closed = 0
    /** When the timer asked to look again. */
    private var next: Long? = null
    private val timer = AwayTimer({ now }, { limit }, { next = it?.plus(now) }, { linked }, { closed++; linked = false })

    /** Time goes by with the timer looking whenever it asked to, or later ([late]). */
    private fun pass(ms: Long, late: Long = 0) {
        val end = now + ms
        while (true) {
            val at = (next ?: break) + late
            if (at > end) break
            now = at
            timer.check()
        }
        now = end
    }

    @Test fun `the link ends after the chosen time and not before`() {
        for (chosen in AwayLimit.entries) {
            limit = chosen.ms; linked = true; closed = 0
            timer.left()
            pass(chosen.ms - 1)
            assertEquals("$chosen", 0, closed)
            pass(1)
            assertEquals("$chosen", 1, closed)
            assertNull(next)
            timer.back()
        }
    }

    @Test fun `coming back in time keeps the link, and leaving again counts from zero`() {
        timer.left(); pass(4 * 60_000L); timer.back()
        assertNull(next)
        pass(60 * 60_000L)
        assertEquals(0, closed)
        timer.left(); pass(4 * 60_000L)
        assertEquals(0, closed)
        pass(60_000L)
        assertEquals(1, closed)
    }

    @Test fun `a link that drops and comes back does not get more time`() {
        timer.left(); pass(3 * 60_000L)
        linked = false; timer.check()
        pass(60_000L)
        linked = true; timer.check()
        pass(60_000L - 1)
        assertEquals(0, closed)
        pass(1)
        assertEquals(1, closed)
    }

    @Test fun `a link that comes up when the time is over ends at once`() {
        linked = false
        timer.left(); pass(10 * 60_000L)
        assertEquals("nothing to end", 0, closed)
        linked = true; timer.check()
        assertEquals(1, closed)
    }

    @Test fun `a phone that slept past the time ends the link when it wakes up`() {
        timer.left()
        pass(3 * 60 * 60_000L, late = 2 * 60 * 60_000L)
        assertEquals(1, closed)
    }

    @Test fun `in the app nothing is counted`() {
        timer.check()
        assertNull(next)
        assertEquals(0, closed)
    }

    @Test fun `a shorter time chosen later is the one that counts`() {
        timer.left(); pass(60_000L)
        limit = AwayLimit.SEC_30.ms
        timer.check()
        assertEquals(1, closed)
    }

    @Test fun `an unknown saved value is the default`() {
        assertEquals(AwayLimit.MIN_5, AwayLimit.of(null))
        assertEquals(AwayLimit.MIN_5, AwayLimit.of("FOREVER"))
        assertEquals(AwayLimit.HOUR_1, AwayLimit.of("HOUR_1"))
    }
}
