package io.github.pedropasinn.mobilepad.net

import android.content.Context
import android.hardware.usb.UsbAccessory
import android.hardware.usb.UsbManager
import android.os.ParcelFileDescriptor
import android.os.Process
import android.util.Log
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.IOException
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.ConcurrentHashMap

/**
 * What travels on the direct cable: u8 type, u8 connection, u16 LE length, bytes.
 * Twin of pc-companion Core/CableFrames.cs.
 */
internal object CableFrames {
    const val PING = 0
    const val OPEN = 1
    const val DATA = 2
    const val CLOSE = 3
    const val HEADER = 4
    /** A frame is always shorter than one 512-byte USB packet: a full one would leave the reader waiting for more. */
    const val MAX_DATA = 500

    fun frame(type: Int, connection: Int, data: ByteArray = ByteArray(0), count: Int = data.size): ByteArray {
        require(count <= MAX_DATA)
        val frame = ByteArray(HEADER + count)
        frame[0] = type.toByte()
        frame[1] = connection.toByte()
        frame[2] = count.toByte()
        frame[3] = (count shr 8).toByte()
        data.copyInto(frame, HEADER, 0, count)
        return frame
    }

    /** Every whole frame of one transfer; anything malformed ends the reading of it. */
    inline fun read(buffer: ByteArray, count: Int, onFrame: (type: Int, connection: Int, offset: Int, length: Int) -> Unit) {
        var at = 0
        while (at + HEADER <= count) {
            val length = (buffer[at + 2].toInt() and 0xFF) or ((buffer[at + 3].toInt() and 0xFF) shl 8)
            if (length > MAX_DATA || at + HEADER + length > count) return
            onFrame(buffer[at].toInt() and 0xFF, buffer[at + 1].toInt() and 0xFF, at + HEADER, length)
            at += HEADER + length
        }
    }
}

/**
 * The cable without USB debugging. The companion puts the phone in Android's accessory mode, Android
 * offers to open this app, and from then on a local port leads to the companion, as "adb reverse" does.
 */
object AccessoryLink {
    private const val TAG = "AccessoryLink"
    private const val SILENT_MS = 2_500L

    private class Pipe(val fd: ParcelFileDescriptor) {
        val input = FileInputStream(fd.fileDescriptor)
        private val output = FileOutputStream(fd.fileDescriptor)
        val server = ServerSocket(0, 4, InetAddress.getByAddress(byteArrayOf(127, 0, 0, 1)))
        val connections = ConcurrentHashMap<Int, Socket>()
        @Volatile var pingAt = 0L
        @Volatile var wanted = true

        fun send(frame: ByteArray) = synchronized(output) { output.write(frame) }
    }

    @Volatile private var pipe: Pipe? = null

    /** The local port that leads to the companion; null unless it is there, answering. */
    val port: Int?
        get() = pipe?.takeIf { it.wanted && now() - it.pingAt < SILENT_MS }?.server?.localPort

    /** Opens the cable if a companion is at the other end and Android has given the permission. */
    @Synchronized
    fun open(context: Context) {
        pipe?.let { it.wanted = true; return }
        val usb = context.getSystemService(UsbManager::class.java) ?: return
        val accessory: UsbAccessory = usb.accessoryList?.firstOrNull { it.manufacturer == "Mobilepad" && it.model == "Companion" } ?: return
        if (!usb.hasPermission(accessory)) return
        val fd = runCatching { usb.openAccessory(accessory) }.onFailure { Log.w(TAG, "not opened", it) }.getOrNull() ?: return
        val opened = Pipe(fd)
        pipe = opened
        Log.i(TAG, "cable open")
        thread("cable-read") { read(opened) }
        thread("cable-accept") { accept(opened) }
    }

    /** The app was closed. The reader leaves at the companion's next ping: closing under it does not wake it. */
    fun close() { pipe?.wanted = false }

    private fun read(p: Pipe) {
        val buffer = ByteArray(16384)
        try {
            while (p.wanted) {
                val n = p.input.read(buffer)
                if (n < 0) break
                CableFrames.read(buffer, n) { type, id, offset, length ->
                    when (type) {
                        CableFrames.PING -> { p.pingAt = now(); p.send(CableFrames.frame(CableFrames.PING, 0)) }
                        CableFrames.DATA -> p.connections[id]?.let { socket ->
                            try { socket.getOutputStream().write(buffer, offset, length) } catch (_: IOException) { runCatching { socket.close() } }
                        }
                        CableFrames.CLOSE -> p.connections.remove(id)?.let { runCatching { it.close() } }
                    }
                }
            }
        } catch (e: IOException) {
            Log.i(TAG, "cable gone: ${e.message}")
        }
        synchronized(this) { if (pipe === p) pipe = null }
        runCatching { p.server.close() }
        p.connections.values.forEach { runCatching { it.close() } }
        runCatching { p.fd.close() }
        Log.i(TAG, "cable closed")
    }

    private fun accept(p: Pipe) {
        var next = 0
        try {
            while (true) {
                val socket = p.server.accept().apply { tcpNoDelay = true }
                val id = next++ and 0xFF
                p.connections[id] = socket
                p.send(CableFrames.frame(CableFrames.OPEN, id))
                thread("cable-tcp") { forward(p, id, socket) }
            }
        } catch (_: IOException) {
            // closed with the cable
        }
    }

    private fun forward(p: Pipe, id: Int, socket: Socket) {
        val buffer = ByteArray(CableFrames.MAX_DATA)
        try {
            val input = socket.getInputStream()
            while (true) {
                val n = input.read(buffer)
                if (n < 0) break
                p.send(CableFrames.frame(CableFrames.DATA, id, buffer, n))
            }
        } catch (_: IOException) {
            // either end closed
        }
        runCatching { socket.close() }
        // Unless the companion closed it first.
        if (p.connections.remove(id, socket)) runCatching { p.send(CableFrames.frame(CableFrames.CLOSE, id)) }
    }

    private fun thread(name: String, body: () -> Unit) = Thread({
        runCatching { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY) }
        body()
    }, name).apply { isDaemon = true }.start()

    private fun now() = System.nanoTime() / 1_000_000
}
