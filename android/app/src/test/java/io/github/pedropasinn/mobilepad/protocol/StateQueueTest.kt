package io.github.pedropasinn.mobilepad.protocol

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class StateQueueTest {
    private val queue = StateQueue()
    private fun drain() = generateSequence { queue.poll() }.toList()

    @Test
    fun aStickThatMovesKeepsOnlyTheNewest() {
        for (x in 1..50) queue.offer(ControllerState(leftX = x.toShort()))
        assertEquals(listOf(ControllerState(leftX = 50)), drain())
        assertNull(queue.poll())
    }

    @Test
    fun aPressThatEndedWhileWaitingIsStillSent() {
        queue.offer(ControllerState(buttons = Buttons.A))
        queue.offer(ControllerState(leftX = 5))
        queue.offer(ControllerState(leftX = 9))
        assertEquals(listOf(ControllerState(buttons = Buttons.A), ControllerState(leftX = 9)), drain())
        // The same for a button let go and pressed again, and for a trigger.
        queue.restart(ControllerState(buttons = Buttons.B))
        queue.offer(ControllerState.NEUTRAL)
        queue.offer(ControllerState(buttons = Buttons.B))
        assertEquals(2, drain().size)
        queue.restart(ControllerState.NEUTRAL)
        queue.offer(ControllerState(rightTrigger = 200))
        queue.offer(ControllerState.NEUTRAL)
        assertEquals(listOf(200, 0), drain().map { it.rightTrigger })
    }

    @Test
    fun buttonsPressedTogetherOrInTurnDoNotPileUp() {
        queue.offer(ControllerState(buttons = Buttons.A))
        queue.offer(ControllerState(buttons = Buttons.A or Buttons.B))
        assertEquals(listOf(ControllerState(buttons = Buttons.A or Buttons.B)), drain())
    }

    @Test
    fun aFloodNeverWaitsLongerThanTwo_andEndsInTheNewest() {
        for (i in 1..101) queue.offer(ControllerState(buttons = if (i % 2 == 0) Buttons.A else 0, leftX = i.toShort()))
        val out = drain()
        assertTrue(out.size <= 2)
        assertEquals(101, out.last().leftX.toInt())
    }
}
