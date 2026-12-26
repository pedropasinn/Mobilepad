package io.github.pedropasinn.mobilepad.protocol

import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.macro.MacroEngine
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class StateStreamTest {
    /** The path of a touch, as MainActivity joins it, with nobody collecting between press and release. */
    @Test
    fun aPressThatEndsWhileTheAppIsBusyStillReachesTheLink() = runTest {
        val input = GamepadInput()
        val macros = MacroEngine(backgroundScope, clock = { testScheduler.currentTime })
        val sent = mutableListOf<Int>()
        backgroundScope.launch { input.states.collect { macros.onInput(it) } }
        backgroundScope.launch { macros.outputs.collect { sent += it.buttons } }
        runCurrent()
        repeat(3) {
            input.touch { it.copy(buttons = Buttons.B) }
            input.touch { it.copy(buttons = 0) }
            runCurrent()
        }
        assertEquals(listOf(Buttons.B, 0, Buttons.B, 0, Buttons.B, 0), sent)
    }

    @Test
    fun aMovingStickArrivesOnceWithTheNewestPosition() = runTest {
        val stream = StateStream()
        val got = mutableListOf<Int>()
        for (x in 1..50) stream.offer(ControllerState(leftX = x.toShort()))
        backgroundScope.launch { stream.states.collect { got += it.leftX.toInt() } }
        runCurrent()
        stream.offer(ControllerState(leftX = 50))
        runCurrent()
        assertEquals(listOf(50), got)
    }
}
