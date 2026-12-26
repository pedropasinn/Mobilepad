package io.github.pedropasinn.mobilepad

import io.github.pedropasinn.mobilepad.bt.BluetoothGamepad.State
import io.github.pedropasinn.mobilepad.net.ConnectionStatus
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LinkServiceTest {
    @Test
    fun `the notice stays while a link is up or coming back, and only then`() {
        val idle = ConnectionStatus.Idle
        assertFalse(LinkService.isUp(idle, State.Off))
        assertFalse(LinkService.isUp(ConnectionStatus.Failed("x"), State.Failed("x")))
        assertFalse("a first attempt", LinkService.isUp(ConnectionStatus.Connecting("pc"), State.Unsupported))
        assertTrue(LinkService.isUp(ConnectionStatus.Connecting("pc", 1), State.Off))
        assertTrue(LinkService.isUp(ConnectionStatus.Connected("pc", "Linux"), State.Off))
        for (s in listOf(State.Registering, State.Ready, State.Connecting("pc"), State.Connected("pc"))) assertTrue(LinkService.isUp(idle, s))
    }
}
