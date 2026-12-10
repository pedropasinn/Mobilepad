package io.github.pedropasinn.mobilepad.input

import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Multitouch bookkeeping: several controls with the same output, held buttons, focus loss. */
class GamepadInputTest {
    @Test
    fun releasingTheFaceButtonKeepsTheLatchedGas() {
        val input = GamepadInput()
        input.hold("mkw_gas", Buttons.A, down = true) // latched accelerator on A
        input.touch { it.with(Buttons.A, true) }      // a tap on the face button A…
        input.touch { it.with(Buttons.A, false) }     // …and its release
        assertTrue(input.state.value.isPressed(Buttons.A))
        input.hold("mkw_gas", Buttons.A, down = false)
        assertFalse(input.state.value.isPressed(Buttons.A))
    }

    @Test
    fun twoOwnersOfTheSameOutput() {
        val input = GamepadInput()
        input.hold("left", 0, rightTrigger = true, down = true)
        input.hold("right", 0, rightTrigger = true, down = true)
        input.hold("left", 0, rightTrigger = true, down = false)
        assertEquals(255, input.state.value.rightTrigger)
        input.hold("right", 0, rightTrigger = true, down = false)
        assertEquals(0, input.state.value.rightTrigger)
    }

    @Test
    fun focusLossReleasesEverything() {
        val input = GamepadInput()
        input.hold("gas", Buttons.A, down = true)
        input.touch { it.copy(leftX = 20000, leftTrigger = 255) }
        input.physical { it.with(Buttons.B, true) }
        assertTrue(input.touchHeld())
        input.releaseAll()
        assertEquals(ControllerState.NEUTRAL, input.state.value)
        assertFalse(input.isHeld("gas"))
        assertFalse(input.touchHeld())
        assertEquals(1, input.resets.value)
    }

    @Test
    fun remapAppliesToHeldOutputs() {
        val input = GamepadInput()
        input.remap = mapOf(Buttons.A to Buttons.B)
        input.hold("gas", Buttons.A, down = true)
        assertTrue(input.state.value.isPressed(Buttons.B))
        assertFalse(input.state.value.isPressed(Buttons.A))
    }
}
