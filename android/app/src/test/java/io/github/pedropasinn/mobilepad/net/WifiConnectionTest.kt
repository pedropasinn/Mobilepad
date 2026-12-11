package io.github.pedropasinn.mobilepad.net

import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Wire
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import java.io.DataInputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException

/**
 * The USB path end to end on the JVM: [WifiConnection] against a fake companion on loopback
 * (states on the TCP control channel, as through adb reverse). Checks that a state leaves as
 * soon as it changes, not on the keep-alive tick, and prints how long send() -> bytes takes.
 */
class WifiConnectionTest {
    private lateinit var server: ServerSocket
    private lateinit var connection: WifiConnection
    private lateinit var pc: Socket
    private lateinit var input: DataInputStream

    @Before
    fun setUp() {
        server = ServerSocket(0, 1, InetAddress.getLoopbackAddress())
        connection = WifiConnection(0x0123456789ABCDEFL)
        connection.connect(ConnectTarget(listOf("127.0.0.1"), server.localPort, mobilepad = true, usb = true))
        server.soTimeout = 5000
        acceptPhone()
        val deadline = System.currentTimeMillis() + 5000
        while (connection.status.value !is ConnectionStatus.Connected) {
            check(System.currentTimeMillis() < deadline) { "not connected: ${connection.status.value}" }
            Thread.sleep(5)
        }
    }

    /** Accepts the phone's (next) connection and answers its hello as the companion does. */
    private fun acceptPhone() {
        pc = server.accept()
        pc.tcpNoDelay = true
        input = DataInputStream(pc.getInputStream())
        val hello = readFrame()
        assertEquals(Wire.TYPE_HELLO, hello.type)
        // Reply: u16 UDP port 0 (USB), OS Windows, "MBP" + extension version.
        toPhone(Wire.TYPE_HELLO, byteArrayOf(0, 0, 1) + Wire.EXTENSION_MAGIC + Wire.EXTENSION_VERSION)
    }

    /** PC → phone frame (5-byte header). */
    private fun toPhone(type: Int, body: ByteArray) {
        val packet = ByteArray(Wire.RX_HEADER_SIZE + body.size)
        packet[0] = packet.size.toByte()
        packet[2] = Wire.MAJOR
        packet[3] = 22
        packet[4] = type.toByte()
        body.copyInto(packet, Wire.RX_HEADER_SIZE)
        synchronized(pc) { pc.getOutputStream().write(packet) }
    }

    private fun heartbeat(stamp: Int, rttTenths: Int = 0xFFFF, flags: Int = 0) = toPhone(
        Wire.TYPE_HEARTBEAT,
        java.nio.ByteBuffer.allocate(7).order(java.nio.ByteOrder.LITTLE_ENDIAN)
            .putInt(stamp).putShort(rttTenths.toShort()).put(flags.toByte()).array(),
    )

    @After
    fun tearDown() {
        connection.release()
        runCatching { pc.close() }
        server.close()
    }

    private class Frame(val type: Int, val payload: ByteArray, val receivedAt: Long)

    private fun readFrame(): Frame {
        val lo = input.readUnsignedByte()
        val hi = input.readUnsignedByte()
        val at = System.nanoTime()
        val rest = ByteArray((lo or (hi shl 8)) - 2)
        input.readFully(rest)
        return Frame(rest[4].toInt(), rest.copyOfRange(Wire.HEADER_SIZE - 2, rest.size), at)
    }

    /** Next state frame whose buttons are [buttons]; keep-alive repeats of older states are skipped. */
    private fun awaitState(buttons: Int): Frame {
        while (true) {
            val f = readFrame()
            if (f.type != Wire.TYPE_STATE) continue
            val b = (f.payload[0].toInt() and 0xFF) or ((f.payload[1].toInt() and 0xFF) shl 8)
            if (b == buttons) return f
        }
    }

    @Test
    fun stateChangesLeaveImmediately() {
        awaitState(0) // first (neutral) state or keep-alive: the loop is running
        val latencies = mutableListOf<Double>()
        repeat(300) { i ->
            val buttons = if (i % 2 == 0) 0x1000 else 0x2000
            val sent = System.nanoTime()
            connection.send(ControllerState(buttons = buttons))
            val f = awaitState(buttons)
            latencies += (f.receivedAt - sent) / 1e6
            Thread.sleep(2)
        }
        latencies.sort()
        val p50 = latencies[latencies.size / 2]
        val p99 = latencies[latencies.size * 99 / 100]
        println("send() -> bytes at the PC (loopback, ${latencies.size} states): p50 %.3f ms, p99 %.3f ms, max %.3f ms"
            .format(p50, p99, latencies.last()))
        // The keep-alive repeats every 200 ms: a timer-driven sender would sit near 100 ms.
        assertTrue("median $p50 ms", p50 < 20.0)
    }

    @Test
    fun idleLinkGetsKeepAlive() {
        awaitState(0)
        pc.soTimeout = 1000
        val first = awaitState(0)
        val second = try { awaitState(0) } catch (e: SocketTimeoutException) { throw AssertionError("no keep-alive", e) }
        val gapMs = (second.receivedAt - first.receivedAt) / 1e6
        assertTrue("keep-alive gap $gapMs ms", gapMs in 100.0..600.0)
    }

    /** A held button (the latched accelerator) is pressed again as the first state of a re-established link. */
    @Test
    fun reconnectionStartsFromTheHeldState() {
        connection.send(ControllerState(buttons = 0x1000, rightTrigger = 255))
        awaitState(0x1000)
        pc.close() // the companion restarts, the cable is re-plugged…
        server.soTimeout = 5000
        acceptPhone()
        pc.soTimeout = 1000
        // The very first state on the new link, not a keep-alive 200 ms later and not neutral.
        var f = readFrame()
        while (f.type != Wire.TYPE_STATE) f = readFrame()
        val buttons = (f.payload[0].toInt() and 0xFF) or ((f.payload[1].toInt() and 0xFF) shl 8)
        assertEquals(0x1000, buttons)
        assertEquals(255, f.payload[11].toInt() and 0xFF)
        val status = connection.status.value
        assertTrue("$status", status is ConnectionStatus.Connected)
        assertEquals(1, connection.health.value.reconnects)
    }

    @Test
    fun heartbeatIsEchoedAndReported() {
        awaitState(0)
        heartbeat(0x12345678, rttTenths = 42, flags = Wire.HEARTBEAT_STALLED)
        pc.soTimeout = 2000
        var f = readFrame()
        while (f.type != Wire.TYPE_HEARTBEAT_ECHO) f = readFrame()
        assertEquals(0x12345678, java.nio.ByteBuffer.wrap(f.payload).order(java.nio.ByteOrder.LITTLE_ENDIAN).int)
        val health = connection.health.value
        assertTrue(health.heartbeat)
        assertEquals(4.2f, health.rttMs!!, 0.01f)
        assertTrue(health.hostStalled)
    }

    /** A host that sent heartbeats and went silent (TCP still open) is left and reconnected. */
    @Test
    fun silentHostIsReconnected() {
        awaitState(0)
        heartbeat(1)
        val silentSince = System.nanoTime()
        server.soTimeout = (WifiConnection.HEARTBEAT_TIMEOUT_MS + 3000).toInt()
        // Keep reading the old link so it does not block; the phone must come back by itself.
        Thread { runCatching { while (true) readFrame() } }.apply { isDaemon = true }.start()
        val again = server.accept()
        val waitedMs = (System.nanoTime() - silentSince) / 1e6
        println("silent host detected and reconnected after %.0f ms".format(waitedMs))
        assertTrue("reconnected after $waitedMs ms", waitedMs >= WifiConnection.HEARTBEAT_TIMEOUT_MS - 50)
        again.close()
    }

    /** No heartbeat ever (an older companion, the Switch sysmodule): silence is not a drop. */
    @Test
    fun noHeartbeatNoTimeout() {
        awaitState(0)
        Thread.sleep(WifiConnection.HEARTBEAT_TIMEOUT_MS + 700)
        assertTrue(connection.status.value is ConnectionStatus.Connected)
    }

    @Test
    fun disconnectSaysGoodbye() {
        awaitState(0)
        connection.disconnect()
        pc.soTimeout = 2000
        var f = readFrame()
        while (f.type != Wire.TYPE_GOODBYE) f = readFrame()
        assertEquals(0, f.payload.size)
    }

    @Test
    fun sequenceNeverGoesNegative() {
        val p = Wire.frame(Wire.TYPE_STATE, -1, ByteArray(12))
        val seq = (p[4].toInt() and 0xFF) or ((p[5].toInt() and 0xFF) shl 8)
        assertEquals(65534, seq)
    }
}
