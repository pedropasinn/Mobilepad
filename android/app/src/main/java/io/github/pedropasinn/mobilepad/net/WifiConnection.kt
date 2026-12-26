package io.github.pedropasinn.mobilepad.net

import io.github.pedropasinn.mobilepad.str
import io.github.pedropasinn.mobilepad.R
import android.os.Process
import android.util.Log
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import io.github.pedropasinn.mobilepad.lab.LabProbe
import io.github.pedropasinn.mobilepad.lab.LabStage
import io.github.pedropasinn.mobilepad.macro.KeyboardState
import io.github.pedropasinn.mobilepad.motion.MotionSample
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Feedback
import io.github.pedropasinn.mobilepad.protocol.Message
import io.github.pedropasinn.mobilepad.protocol.StateQueue
import io.github.pedropasinn.mobilepad.protocol.Wire
import java.io.DataInputStream
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicInteger

sealed interface ConnectionStatus {
    data object Idle : ConnectionStatus
    /**
     * [attempt] 0 is the first try; from 1 up the link was up, dropped and is being re-established by
     * itself ([lastError] says why it dropped). See docs/ESTADO-CONEXAO.md.
     */
    data class Connecting(val target: String, val attempt: Int = 0, val lastError: String? = null) : ConnectionStatus
    /** [host] is the address that answered, of the several a target may list ("127.0.0.1" over USB). */
    data class Connected(val target: String, val pcOs: String, val host: String = "") : ConnectionStatus
    data class Failed(val reason: String) : ConnectionStatus
}

/**
 * Health of the current link, next to [ConnectionStatus] (docs/ESTADO-CONEXAO.md).
 * [heartbeat] is true once the host sent its first heartbeat (Mobilepad companion 0.3+): only then
 * are [rttMs] and [hostStalled] meaningful and a silent host is detected within [WifiConnection.HEARTBEAT_TIMEOUT_MS].
 */
data class LinkHealth(
    val heartbeat: Boolean = false,
    /** Control-channel round trip measured by the host, ms. */
    val rttMs: Float? = null,
    /** The host has had no state from us for a while and set its pad to neutral. */
    val hostStalled: Boolean = false,
    /** Monotonic ms (System.nanoTime / 1e6) of the last message from the host, 0 when none. */
    val lastHostMessageAt: Long = 0,
    /** Reconnections since [WifiConnection.connect] (drops the user did not ask for). */
    val reconnects: Int = 0,
)

/**
 * Wi-Fi link to the PC: a TCP control channel (handshake, feedback) plus UDP for
 * controller states, as the original app does.
 */
class WifiConnection(private val deviceId: Long) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    /**
     * Controller states leave from their own thread, at display priority: on Dispatchers.IO the
     * loop shares a pool with blocking reads and other work and wakes on whichever worker is free.
     */
    private val sendExecutor = Executors.newSingleThreadExecutor { task ->
        Thread({
            runCatching { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY) }
            task.run()
        }, "mobilepad-send").apply { isDaemon = true }
    }
    private val sendDispatcher = sendExecutor.asCoroutineDispatcher()
    private val outgoing = StateQueue()
    private val outgoingReady = Channel<Unit>(Channel.CONFLATED)
    // Every key change must arrive (press and release), so this one is not conflated.
    private val keyboard = Channel<KeyboardState>(Channel.UNLIMITED)
    private val writeLock = Any()
    @Volatile var motionPreview: (() -> ByteArray)? = null
    @Volatile private var previewEnabled = false
    @Volatile private var companion = false
    private val sequence = AtomicInteger(0)
    /** Sequence numbers count modulo 65535, like the companion's order check; the counter never wraps negative. */
    private fun nextSequence() = sequence.getAndUpdate { (it + 1) % 65535 }
    // Diagnostics (logcat tag WifiConnection): which connection sends what.
    private val sessionCounter = AtomicInteger(0)
    @Volatile private var sessionId = 0
    private val statesSent = AtomicInteger(0)
    private val motionSent = AtomicInteger(0)

    private val _status = MutableStateFlow<ConnectionStatus>(ConnectionStatus.Idle)
    val status: StateFlow<ConnectionStatus> = _status

    private val _health = MutableStateFlow(LinkHealth())
    val health: StateFlow<LinkHealth> = _health

    /** Last state handed to [send]: a new or re-established link starts from it, not from neutral. */
    @Volatile private var latest = ControllerState.NEUTRAL
    /** Last PC-key state from macros, re-sent when the link is re-established. */
    @Volatile private var latestKeys = KeyboardState()
    @Volatile private var lastHeartbeatAt = 0L

    private val _feedback = MutableSharedFlow<Feedback>(extraBufferCapacity = 8)
    val feedback: SharedFlow<Feedback> = _feedback

    /** Other host messages (Mobilepad extension types from 18 up), for whoever collects them. */
    private val _hostMessages = MutableSharedFlow<Message>(extraBufferCapacity = 32)
    val hostMessages: SharedFlow<Message> = _hostMessages

    @Volatile private var tcpWriter: ((ByteArray) -> Unit)? = null

    private var tcp: Socket? = null
    @Volatile private var udp: DatagramSocket? = null
    private var session: Job? = null

    /** Target of the last [connect] (kept after a disconnect, so the Lab can reconnect it). */
    @Volatile var lastTarget: ConnectTarget? = null
        private set

    fun connect(target: ConnectTarget) {
        disconnect()
        lastTarget = target
        session = scope.launch {
            val label = target.toString()
            // A link that was up and then dropped (companion restarted, cable re-plugged, Wi-Fi
            // blip) reconnects by itself until the user disconnects; a first attempt that fails
            // still reports the error, as before.
            var wasConnected = false
            var retry = 0
            var dropReason: String? = null
            _health.value = LinkHealth()
            while (isActive) {
                _status.value = ConnectionStatus.Connecting(label, retry, dropReason)
                var lastError = str(R.string.no_address)
                var ended = false
                for (host in target.hosts) {
                    try {
                        runSession(host, target, label)
                        ended = true // the session ran and has now ended: the link dropped
                        break
                    } catch (e: IOException) {
                        // Over the cable the address is always 127.0.0.1, which tells the player nothing:
                        // a refused connection there means the PC has not set up this phone (adb reverse).
                        lastError = if (target.usb) str(R.string.usb_not_seen) else when (e) {
                            is java.net.ConnectException, is java.net.SocketTimeoutException, is java.net.NoRouteToHostException ->
                                str(R.string.host_silent, host)
                            else -> "$host: ${e.message ?: e.javaClass.simpleName}"
                        }
                        Log.w(TAG, "connection to $host failed", e)
                        closeSockets()
                    }
                }
                if (ended) { wasConnected = true; retry = 0; dropReason = lastDrop ?: str(R.string.pc_closed) } else dropReason = lastError
                if (!wasConnected) {
                    _status.value = ConnectionStatus.Failed(lastError)
                    return@launch
                }
                closeSockets()
                retry++
                _health.value = _health.value.copy(heartbeat = false, rttMs = null, hostStalled = false, reconnects = _health.value.reconnects + (if (retry == 1) 1 else 0))
                delay(reconnectDelayMs(retry))
                Log.i(TAG, "reconnecting to $label (attempt $retry)")
            }
        }
    }

    /**
     * Lab only (test `drop`): plays dead, as a pulled cable or a Wi-Fi out of range would look from
     * both ends. Nothing leaves, nothing that arrives is read, and no goodbye is sent.
     */
    @Volatile var labSilent = false

    private suspend fun runSession(host: String, target: ConnectTarget, label: String) {
        if (labSilent) throw java.net.NoRouteToHostException("lab drop")
        val id = sessionCounter.incrementAndGet()
        sessionId = id
        statesSent.set(0)
        motionSent.set(0)
        lastHeartbeatAt = 0L
        lastDrop = null
        // Looked up each time: a cable plugged again leads through another port.
        val port = (if (target.usb) AccessoryLink.port else null) ?: target.port
        Log.i(TAG, "connessione $id: verso $host:$port")
        val address = withContext(Dispatchers.IO) { InetAddress.getByName(host) }
        val socket = Socket().apply {
            tcpNoDelay = true
            connect(InetSocketAddress(address, port), CONNECT_TIMEOUT_MS)
        }
        tcp = socket
        val input = DataInputStream(socket.getInputStream())
        val output = socket.getOutputStream()

        // Device id (big-endian, as the original); the extension block only goes to our companion.
        val hello = ByteBuffer.allocate(if (target.mobilepad) 12 else 8).putLong(deviceId)
        if (target.mobilepad) hello.put(Wire.EXTENSION_MAGIC).put(Wire.EXTENSION_VERSION)
        output.write(Wire.frame(Wire.TYPE_HELLO, 0, hello.array()))
        output.flush()

        socket.soTimeout = HANDSHAKE_TIMEOUT_MS
        var reply = readMessage(input)
        // Feedback packets can arrive before the reply: skip them (bounded by the timeout).
        while (reply.type != Wire.TYPE_HELLO) {
            Feedback.from(reply)?.let { _feedback.tryEmit(it) }
            reply = readMessage(input)
        }
        socket.soTimeout = 0
        Log.i(TAG, "connessione $id: risposta $reply")
        // The PC answers with type 0: u16 UDP port, then (v1.1+) u8 operating system.
        val body = reply.payloadBuffer()
        if (body.remaining() < 2) throw IOException(str(R.string.bad_handshake))
        val udpPort = body.short.toInt() and 0xFFFF
        val pcOs = if (body.hasRemaining()) osName(body.get().toInt()) else "Windows"
        val companion = body.remaining() >= 4 &&
            ByteArray(3).also { body.get(it) }.contentEquals(Wire.EXTENSION_MAGIC)
        val pcName = if (companion) "$pcOs, Mobilepad" else pcOs

        this.companion = companion
        // After MBP and the extension version, the Linux UI advertises "MP" v1.
        previewEnabled = companion && body.remaining() >= 4 && body.get().let {
            body.get().toInt() == 77 && body.get().toInt() == 80 && body.get().toInt() == 1
        }
        fun writeTcp(packet: ByteArray) {
            if (labSilent) return
            synchronized(writeLock) { output.write(packet); output.flush() }
        }
        tcpWriter = if (companion) ::writeTcp else null

        // Readers and the keyboard writer belong to this session only: a keyboard loop left over from
        // a dropped session took reports from the shared channel and lost them on its dead socket
        // (a key release lost after a reconnection = a key stuck on the PC).
        val sessionJob = SupervisorJob(scope.coroutineContext[Job])
        val sessionScope = CoroutineScope(scope.coroutineContext + sessionJob)
        try {
        sessionScope.launch { receiveTcp(input, socket) }
        sessionScope.launch { watchHeartbeat(socket) }
        // Reports queued for the old session are history; keys held by a macro when the link dropped
        // are pressed again on the new one.
        while (keyboard.tryReceive().isSuccess) Unit
        if (companion && (latestKeys.modifiers != 0 || latestKeys.keys.isNotEmpty())) keyboard.trySend(latestKeys)
        if (companion) sessionScope.launch {
            for (state in keyboard) {
                val payload = byteArrayOf(state.modifiers.toByte(), state.keys.size.toByte()) +
                    state.keys.map { it.toByte() }.toByteArray()
                try {
                    writeTcp(Wire.frame(Wire.TYPE_KEYBOARD, nextSequence(), payload))
                } catch (_: IOException) {
                    break
                }
            }
        }
        if (previewEnabled) sessionScope.launch {
            try {
                while (isActive) {
                    val data = motionPreview?.invoke()
                    if (data != null) writeTcp(Wire.frame(Wire.TYPE_MOTION_PREVIEW, nextSequence(), data))
                    delay(if (data == null || data[0].toInt() == 0) 250L else 40L)
                }
            } catch (_: IOException) {
                // The state loop handles disconnects.
            }
        }
        if (target.usb || udpPort == 0) {
            // adb reverse carries only TCP: states go on the control channel.
            _status.value = ConnectionStatus.Connected(label, "$pcName, TCP", host)
            withContext(sendDispatcher) { sendLoop(::writeTcp) }
        } else {
            val datagram = DatagramSocket().apply { connect(InetSocketAddress(address, udpPort)) }
            udp = datagram
            _status.value = ConnectionStatus.Connected(label, pcName, host)
            sessionScope.launch { receiveUdp(datagram) }
            withContext(sendDispatcher) { sendLoop { packet -> datagram.send(DatagramPacket(packet, packet.size)) } }
        }
        } finally {
            sessionJob.cancel()
        }
    }

    /** The next state to send, or null when nothing changed for [KEEPALIVE_MS]. */
    private suspend fun nextState(): ControllerState? {
        while (true) {
            outgoing.poll()?.let { return it }
            // A signal may be left over from a state already taken: then it goes back to waiting.
            withTimeoutOrNull(KEEPALIVE_MS) { outgoingReady.receive() } ?: return outgoing.poll()
        }
    }

    /**
     * Sends every new state immediately and repeats the last one as a keep-alive. The first packet
     * is the current state: after a reconnection a held button or latched accelerator is pressed
     * again at once (before, the loop started from neutral and waited for the next change).
     */
    private suspend fun sendLoop(send: (ByteArray) -> Unit) {
        var last = latest
        outgoing.restart(last)
        val id = sessionId
        var reportAt = System.nanoTime()
        var first = true
        while (scope.isActive && tcp?.isClosed == false) {
            if (System.nanoTime() - reportAt > 5_000_000_000L) {
                reportAt = System.nanoTime()
                Log.i(TAG, "connessione $id: stati ${statesSent.get()}, movimento ${motionSent.get()}")
            }
            if (!first) last = nextState() ?: last
            first = false
            if (labSilent) continue
            val packet = Wire.frame(Wire.TYPE_STATE, nextSequence(), last.encode())
            try {
                send(packet)
                // Lab stage `send`: the bytes were handed to the socket (off outside a lab run).
                if (LabProbe.enabled) LabProbe.record(LabStage.SEND, last)
                statesSent.incrementAndGet()
            } catch (e: IOException) {
                Log.w(TAG, "connessione $id: invio fallito", e)
                fail(str(R.string.send_failed, e.message ?: ""))
                return
            }
        }
        Log.i(TAG, "connessione $id: invio stati terminato (attiva ${scope.isActive}, tcp ${tcp?.isClosed}, connessione corrente ${sessionId})")
    }

    /**
     * A host that sends heartbeats and then falls silent is gone (Wi‑Fi lost, PC asleep, cable
     * pulled behind adb): TCP alone may never notice, since over Wi‑Fi the phone writes nothing on it.
     */
    private suspend fun watchHeartbeat(socket: Socket) {
        while (scope.isActive && tcp === socket) {
            delay(HEARTBEAT_CHECK_MS)
            val at = lastHeartbeatAt
            if (at != 0L && nowMs() - at > HEARTBEAT_TIMEOUT_MS && tcp === socket) {
                Log.w(TAG, "connessione $sessionId: nessun heartbeat da ${HEARTBEAT_TIMEOUT_MS} ms")
                lastDrop = str(R.string.pc_closed)
                fail(str(R.string.pc_closed))
                return
            }
        }
    }

    @Volatile private var lastDrop: String? = null

    /** Monotonic ms (System.nanoTime, so that it also runs in JVM tests). */
    private fun nowMs() = System.nanoTime() / 1_000_000

    private suspend fun receiveTcp(input: DataInputStream, socket: Socket) {
        try {
            while (scope.isActive) handleIncoming(readMessage(input))
        } catch (e: IOException) {
            // A connection replaced by a newer one ends here too: it must not close the new one.
            if (tcp === socket) fail(str(R.string.pc_closed))
        }
    }

    private fun receiveUdp(datagram: DatagramSocket) {
        val buffer = ByteArray(512)
        val packet = DatagramPacket(buffer, buffer.size)
        try {
            while (scope.isActive) {
                datagram.receive(packet)
                Wire.parse(buffer, packet.length)?.let(::handleIncoming)
            }
        } catch (_: IOException) {
            // closed with the session
        }
    }

    private fun handleIncoming(message: Message) {
        if (labSilent) return
        val feedback = Feedback.from(message)
        val now = nowMs()
        if (message.type == Wire.TYPE_HEARTBEAT && message.payload.size >= 7) {
            lastHeartbeatAt = now
            val body = message.payloadBuffer()
            val stamp = body.int
            val rtt = body.short.toInt() and 0xFFFF
            val flags = body.get().toInt() and 0xFF
            _health.value = _health.value.copy(
                heartbeat = true,
                rttMs = if (rtt == 0xFFFF) null else rtt / 10f,
                hostStalled = flags and Wire.HEARTBEAT_STALLED != 0,
                lastHostMessageAt = now,
            )
            val echo = ByteBuffer.allocate(4).order(java.nio.ByteOrder.LITTLE_ENDIAN).putInt(stamp).array()
            tcpWriter?.let { w -> runCatching { w(Wire.frame(Wire.TYPE_HEARTBEAT_ECHO, nextSequence(), echo)) } }
            return
        }
        if (_health.value.heartbeat) _health.value = _health.value.copy(lastHostMessageAt = now)
        when {
            feedback != null -> _feedback.tryEmit(feedback)
            message.type >= FIRST_HOST_MESSAGE_TYPE -> _hostMessages.tryEmit(message)
            else -> Log.d(TAG, "ignored $message")
        }
    }

    private fun readMessage(input: DataInputStream): Message {
        val lo = input.readUnsignedByte()
        val hi = input.readUnsignedByte()
        val length = lo or (hi shl 8)
        if (length < Wire.RX_HEADER_SIZE) throw IOException(str(R.string.bad_packet_len, length))
        val packet = ByteArray(length)
        packet[0] = lo.toByte()
        packet[1] = hi.toByte()
        input.readFully(packet, 2, length - 2)
        if (Log.isLoggable(TAG, Log.VERBOSE)) Log.v(TAG, "rx " + packet.joinToString(" ") { "%02x".format(it) })
        return Wire.parse(packet) ?: throw IOException(str(R.string.bad_packet))
    }

    fun send(state: ControllerState) {
        latest = state
        outgoing.offer(state)
        outgoingReady.trySend(Unit)
    }

    /**
     * Gyro passthrough (type 17), over UDP only and only to Mobilepad hosts. Called from the
     * sensor thread: the datagram goes out directly, without waiting for the state loop.
     */
    fun sendMotion(sample: MotionSample) {
        val socket = udp ?: return
        if (previewEnabled || labSilent || !companion || _status.value !is ConnectionStatus.Connected) return
        val packet = Wire.frame(Wire.TYPE_MOTION, nextSequence(), sample.encode())
        try {
            socket.send(DatagramPacket(packet, packet.size))
            motionSent.incrementAndGet()
        } catch (_: IOException) {
            // the state loop reports broken links
        }
    }

    /**
     * An Mobilepad request on the control channel (such as the motion recentre); dropped when the host is
     * not an Mobilepad host or the link is down. Safe to call from the main thread.
     */
    fun sendControl(type: Int, payload: ByteArray) {
        val writer = tcpWriter ?: return
        if (_status.value !is ConnectionStatus.Connected) return
        scope.launch {
            try {
                writer(Wire.frame(type, nextSequence(), payload))
            } catch (_: IOException) {
                // the state loop reports broken links
            }
        }
    }

    /** PC keys from macros; only our companion understands them. */
    fun sendKeys(state: KeyboardState) {
        latestKeys = state
        if (companion && _status.value is ConnectionStatus.Connected) keyboard.trySend(state)
    }

    private fun fail(reason: String) {
        Log.i(TAG, "connessione $sessionId: chiusa ($reason)")
        if (_status.value is ConnectionStatus.Connected) _status.value = ConnectionStatus.Failed(reason)
        closeSockets()
    }

    fun disconnect() {
        if (tcp != null) Log.i(TAG, "connessione $sessionId: chiusa dall'app")
        // A Mobilepad host is told this is on purpose, so it unplugs the pad now instead of keeping
        // it for a reconnection. Off the caller's thread (often the main one); the sockets close after.
        val goodbye = if (companion) tcpWriter else null
        companion = false
        session?.cancel()
        session = null
        closeSockets(goodbye)
        _status.value = ConnectionStatus.Idle
        _health.value = LinkHealth()
    }

    private fun closeSockets(goodbye: ((ByteArray) -> Unit)? = null) {
        tcpWriter = null
        val t = tcp
        val u = udp
        tcp = null
        udp = null
        lastHeartbeatAt = 0L
        if (goodbye == null) {
            runCatching { t?.close() }
            runCatching { u?.close() }
            return
        }
        Thread({
            runCatching { goodbye(Wire.frame(Wire.TYPE_GOODBYE, nextSequence(), ByteArray(0))) }
            runCatching { t?.close() }
            runCatching { u?.close() }
        }, "mobilepad-goodbye").start()
    }

    fun release() {
        disconnect()
        scope.cancel()
        sendExecutor.shutdown()
    }

    private fun osName(code: Int) = when (code) {
        1 -> "Windows"
        2 -> "Linux"
        3 -> "Mac"
        4 -> "Switch"
        else -> str(R.string.unknown_os, code)
    }

    companion object {
        private const val TAG = "WifiConnection"
        /** Host messages with this type or above go to [hostMessages]. */
        private const val FIRST_HOST_MESSAGE_TYPE = 18
        private const val CONNECT_TIMEOUT_MS = 4000
        private const val HANDSHAKE_TIMEOUT_MS = 5000
        /**
         * Wait before reconnect try [retry] (1 first): a cable that blinked or a companion that restarted
         * is usually back within a second, so the first tries come quickly (250 ms, 500 ms), then every
         * second, and every 3 s after ten tries.
         */
        fun reconnectDelayMs(retry: Int): Long = when {
            retry <= 1 -> 250L
            retry == 2 -> 500L
            retry <= 10 -> RECONNECT_FAST_MS
            else -> RECONNECT_SLOW_MS
        }

        const val RECONNECT_FAST_MS = 1_000L
        const val RECONNECT_SLOW_MS = 3_000L
        private const val KEEPALIVE_MS = 200L
        /** Host heartbeats come every 500 ms: four missed ones mean the host is gone. */
        const val HEARTBEAT_TIMEOUT_MS = 2_000L
        private const val HEARTBEAT_CHECK_MS = 250L
    }
}
