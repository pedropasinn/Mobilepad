package io.github.pedropasinn.mobilepad.net

import io.github.pedropasinn.mobilepad.macro.KeyboardState
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Wire
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.DataInputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket

/**
 * Ensaio do emissor: the link drops (the companion closes the socket, as a restart or a cable
 * re-plug does) while a button and a key are held, then [WifiConnection] reconnects by itself.
 * The new session must start with what is held now, and a key released after the reconnection
 * must reach the PC (a keyboard loop of the dead session used to swallow it).
 */
class ReconnectTest {
    private val server = ServerSocket(0, 4, InetAddress.getLoopbackAddress()).apply { soTimeout = 8000 }
    private val connection = WifiConnection(0x42L)

    @After
    fun tearDown() {
        connection.release()
        server.close()
    }

    private class Pc(val socket: Socket) {
        val input = DataInputStream(socket.getInputStream())
        fun read(): Pair<Int, ByteArray> {
            val lo = input.readUnsignedByte()
            val hi = input.readUnsignedByte()
            val rest = ByteArray((lo or (hi shl 8)) - 2)
            input.readFully(rest)
            return rest[4].toInt() to rest.copyOfRange(Wire.HEADER_SIZE - 2, rest.size)
        }
        fun firstOf(type: Int): ByteArray { while (true) { val (t, p) = read(); if (t == type) return p } }
    }

    private fun accept(): Pc {
        val pc = Pc(server.accept().apply { soTimeout = 5000 })
        assertEquals(Wire.TYPE_HELLO, pc.read().first)
        val body = byteArrayOf(0, 0, 1) + Wire.EXTENSION_MAGIC + Wire.EXTENSION_VERSION
        val reply = ByteArray(Wire.RX_HEADER_SIZE + body.size)
        reply[0] = reply.size.toByte(); reply[2] = Wire.MAJOR; reply[3] = 22; reply[4] = Wire.TYPE_HELLO.toByte()
        body.copyInto(reply, Wire.RX_HEADER_SIZE)
        pc.socket.getOutputStream().write(reply)
        val deadline = System.currentTimeMillis() + 5000
        while (connection.status.value !is ConnectionStatus.Connected) {
            check(System.currentTimeMillis() < deadline) { "not connected: ${connection.status.value}" }
            Thread.sleep(5)
        }
        return pc
    }

    private fun buttons(p: ByteArray) = (p[0].toInt() and 0xFF) or ((p[1].toInt() and 0xFF) shl 8)

    @Test(timeout = 30_000)
    fun heldInputSurvivesReconnection() {
        connection.connect(ConnectTarget(listOf("127.0.0.1"), server.localPort, mobilepad = true, usb = true))
        val first = accept()
        connection.send(ControllerState(buttons = 0x1000))
        connection.sendKeys(KeyboardState(0, listOf(0x2C)))
        while (buttons(first.firstOf(Wire.TYPE_STATE)) != 0x1000) Unit
        // Companion restarted: the socket closes, the app reconnects.
        first.socket.close()
        val second = accept()
        // The new session's first state and first keyboard report, in whichever order they come.
        var state: ByteArray? = null
        var keys: ByteArray? = null
        while (state == null || keys == null) {
            val (t, p) = second.read()
            if (t == Wire.TYPE_STATE && state == null) state = p
            if (t == Wire.TYPE_KEYBOARD && keys == null) keys = p
        }
        // A still held (not neutral until the next change); the held key restored.
        assertEquals(0x1000, buttons(state!!))
        assertEquals(listOf(0, 1, 0x2C), keys!!.map { it.toInt() and 0xFF })
        repeat(5) { i ->
            connection.sendKeys(KeyboardState(0, if (i % 2 == 0) emptyList() else listOf(0x2C)))
            val p = second.firstOf(Wire.TYPE_KEYBOARD)
            assertEquals("report $i", if (i % 2 == 0) 0 else 1, p[1].toInt())
        }
        second.socket.close()
    }

    /** Lab test `drop`: silent means no state at all, not even the keep-alive; then it goes on. */
    @Test(timeout = 30_000)
    fun aSilentLinkSendsNothing_thenGoesOn() {
        connection.connect(ConnectTarget(listOf("127.0.0.1"), server.localPort, mobilepad = true, usb = true))
        val pc = accept()
        pc.firstOf(Wire.TYPE_STATE)
        connection.labSilent = true
        Thread.sleep(300) // what was already on its way
        while (pc.input.available() > 0) pc.read()
        connection.send(ControllerState(buttons = 0x2000))
        Thread.sleep(600)
        assertEquals(0, pc.input.available())
        connection.labSilent = false
        while (buttons(pc.firstOf(Wire.TYPE_STATE)) != 0x2000) Unit
        pc.socket.close()
    }
}
