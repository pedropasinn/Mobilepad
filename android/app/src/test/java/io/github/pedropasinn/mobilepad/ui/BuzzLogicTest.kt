package io.github.pedropasinn.mobilepad.ui

import org.junit.Assert.assertEquals
import org.junit.Test

class BuzzLogicTest {
    private fun run(vararg kinds: StatusKind): List<Buzz> { val l = BuzzLogic(); return kinds.map(l::next) }

    @Test fun firstConnectionIsQuiet() =
        assertEquals(listOf(Buzz.NONE, Buzz.NONE), run(StatusKind.BUSY, StatusKind.CONNECTED))

    @Test fun dropAndBackBuzzOnceEach() = assertEquals(
        listOf(Buzz.NONE, Buzz.DROP, Buzz.NONE, Buzz.NONE, Buzz.BACK),
        run(StatusKind.CONNECTED, StatusKind.BUSY, StatusKind.ERROR, StatusKind.BUSY, StatusKind.CONNECTED),
    )

    @Test fun failingBeforeEverConnectingIsQuiet() =
        assertEquals(listOf(Buzz.NONE, Buzz.NONE), run(StatusKind.BUSY, StatusKind.ERROR))

    @Test fun disconnectByThePlayerIsQuiet() = assertEquals(
        listOf(Buzz.NONE, Buzz.NONE, Buzz.NONE, Buzz.NONE),
        run(StatusKind.CONNECTED, StatusKind.IDLE, StatusKind.BUSY, StatusKind.CONNECTED),
    )

    @Test fun secondDropBuzzesAgain() = assertEquals(
        listOf(Buzz.NONE, Buzz.DROP, Buzz.BACK, Buzz.DROP),
        run(StatusKind.CONNECTED, StatusKind.ERROR, StatusKind.CONNECTED, StatusKind.BUSY),
    )
}
