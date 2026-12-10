package io.github.pedropasinn.mobilepad

import io.github.pedropasinn.mobilepad.net.FoundHost
import io.github.pedropasinn.mobilepad.net.KnownHosts
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class KnownHostsTest {
    private val book = FoundHost("galaxybook", "10.0.0.26", 47800)
    private val desk = FoundHost("desktop", "10.0.0.40", 47800)

    @Test fun roundTrip() {
        assertEquals(listOf(book, desk), KnownHosts.decode(KnownHosts.encode(listOf(book, desk))))
        assertEquals(emptyList<FoundHost>(), KnownHosts.decode(""))
        assertEquals(emptyList<FoundHost>(), KnownHosts.decode("broken line"))
    }

    @Test fun mostRecentFirstWithoutDuplicates() {
        assertEquals(listOf(book, desk), KnownHosts.remember(listOf(desk, book), book))
    }

    @Test fun newAddressReplacesTheSameComputer() {
        val moved = book.copy(host = "10.0.0.77")
        assertEquals(listOf(moved, desk), KnownHosts.remember(listOf(book, desk), moved))
    }

    @Test fun unnamedKeepsTheKnownName() {
        val bare = FoundHost(KnownHosts.UNNAMED, book.host, book.port)
        assertEquals(listOf(book), KnownHosts.remember(listOf(book), bare))
    }

    @Test fun unnamedHostsAtDifferentAddressesStayApart() {
        val a = FoundHost(KnownHosts.UNNAMED, "10.0.0.1", 47800)
        val b = FoundHost(KnownHosts.UNNAMED, "10.0.0.2", 47800)
        assertEquals(listOf(b, a), KnownHosts.remember(listOf(a), b))
    }

    @Test fun keepsOnlyTheLimit() {
        val many = (1..6).fold(emptyList<FoundHost>()) { acc, i -> KnownHosts.remember(acc, FoundHost("pc$i", "10.0.0.$i", 47800)) }
        assertEquals(KnownHosts.LIMIT, many.size)
        assertEquals("pc6", many.first().name)
    }

    @Test fun locateByNameThenAddress() {
        val moved = book.copy(host = "10.0.0.77")
        assertEquals(moved, KnownHosts.locate(book, listOf(desk, moved)))
        val bare = FoundHost(KnownHosts.UNNAMED, book.host, book.port)
        assertEquals(bare, KnownHosts.locate(book, listOf(bare)))
        assertNull(KnownHosts.locate(book, listOf(desk)))
    }

    @Test fun mergeShowsEachComputerOnce() {
        val moved = book.copy(host = "10.0.0.77")
        assertEquals(listOf(book, desk), KnownHosts.merge(listOf(book), listOf(moved, desk)))
    }
}
