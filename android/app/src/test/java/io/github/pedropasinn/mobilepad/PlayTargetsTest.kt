package io.github.pedropasinn.mobilepad

import io.github.pedropasinn.mobilepad.net.CableLink
import io.github.pedropasinn.mobilepad.net.FoundHost
import io.github.pedropasinn.mobilepad.net.KnownHosts
import io.github.pedropasinn.mobilepad.net.PlayTarget
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress
import java.net.ServerSocket

class PlayTargetsTest {
    private val desk = FoundHost("desk", "10.0.0.2", 47800)
    private val sofa = FoundHost("sofa", "10.0.0.3", 47800)

    private fun names(l: List<PlayTarget>) = l.map { it.name }

    @Test fun `the cable comes first, then who answers, then the silent ones`() {
        val r = PlayTarget.rank(true, "desk", listOf(desk, sofa), listOf(sofa))
        assertEquals(listOf("desk", "sofa", "desk"), names(r))
        assertTrue(r[0] is PlayTarget.Cable)
        assertEquals(listOf(true, true, false), r.map { it.ready })
    }

    @Test fun `a computer that changed address is offered once, at the new one`() {
        val moved = desk.copy(host = "10.0.0.9")
        val r = PlayTarget.rank(false, "", listOf(desk), listOf(moved))
        assertEquals(listOf(PlayTarget.Network(moved, true)), r)
    }

    @Test fun `an unnamed answer keeps the name already known`() {
        val r = PlayTarget.rank(false, "", listOf(desk), listOf(desk.copy(name = KnownHosts.UNNAMED)))
        assertEquals(listOf("desk"), names(r))
    }

    @Test fun `a new computer on the network is offered after the ones used before`() {
        assertEquals(listOf("desk", "sofa"), names(PlayTarget.rank(false, "", listOf(desk), listOf(sofa, desk))))
    }

    @Test fun `play tries only what answers, or the last one used when nothing does`() {
        val some = PlayTarget.rank(true, "", listOf(desk, sofa), listOf(sofa))
        assertEquals(listOf("", "sofa"), names(PlayTarget.attempts(some)))
        assertEquals(listOf("desk"), names(PlayTarget.attempts(PlayTarget.rank(false, "", listOf(desk, sofa), emptyList()))))
        assertTrue(PlayTarget.attempts(emptyList()).isEmpty())
    }

    @Test fun `the cable is seen without connecting to it`() {
        val server = ServerSocket(0, 5, InetAddress.getByName("127.0.0.1"))
        server.soTimeout = 100
        assertTrue(CableLink.overAdb(server.localPort))
        assertTrue(runCatching { server.accept() }.isFailure) // nobody knocked
        val port = server.localPort
        server.close()
        assertFalse(CableLink.overAdb(port))
    }
}
