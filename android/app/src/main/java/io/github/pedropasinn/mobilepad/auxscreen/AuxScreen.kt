package io.github.pedropasinn.mobilepad.auxscreen

import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Process
import android.view.InputDevice
import android.view.MotionEvent
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.str
import java.io.DataInputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Second screen (experimental): a video of a screen on the PC, shown on the phone, with the
 * touches on it sent back. The PC side is labs/tela-auxiliar/pc/servidor.py, reached on [PORT] over
 * the USB cable ("adb reverse") or over Wi-Fi at the PC's address ([host]); it is a separate channel,
 * so a video frame never waits in front of a controller state.
 *
 * Wire, big-endian. PC → phone: `[u32 length][u8 type][u32 field][payload]`, with type `H` (field =
 * width << 16 | height, sent once), `V` (field = sequence, payload = one H.264 access unit) and `K`
 * (keep-alive, every couple of seconds while the picture stands still).
 * Phone → PC: `A` + u32 sequence (frame received), `T` + u8 count + count × (u8 id, u16 x, u16 y),
 * the fingers now down, x and y as fractions of the picture (see [AuxTouchMap]).
 */
class AuxScreenClient {
    /** Picture size announced by the PC; 4:3 until it says otherwise. */
    val size = mutableStateOf(lastSize)
    val connected = mutableStateOf(false)

    private val outbox = LinkedBlockingQueue<ByteArray>()
    @Volatile private var socket: Socket? = null
    private var worker: Thread? = null
    /** One per [start]: a worker that is still winding down never mistakes the next start for its own. */
    private var alive: AtomicBoolean? = null

    @Synchronized fun start(surface: Surface) {
        if (alive?.get() == true) return
        val mine = AtomicBoolean(true)
        alive = mine
        worker = Thread({ run(surface, mine) }, "aux-screen").apply { start() }
    }

    /** Returns once the decoder has let go of the surface (or after a short wait). */
    @Synchronized fun stop() {
        alive?.set(false)
        alive = null
        runCatching { socket?.close() }
        worker?.let { it.interrupt(); runCatching { it.join(600) } }
        worker = null
        connected.value = false
    }

    /** Fingers that landed on the picture (not on a bar around it): only these go to the PC. UI thread only. */
    private val onPicture = HashSet<Int>()

    /**
     * The fingers on [view] right now, as fractions of the picture shown in it ([AuxTouchMap]); none
     * once the last one lifts. A finger that lands on a bar around the picture is never sent.
     */
    fun touch(view: View, e: MotionEvent) {
        val action = e.actionMasked
        // Same as the controller's own parts: no waiting for the next frame to see a touch.
        // (Android 11 on; before it the touch simply arrives with the frame.)
        if (action == MotionEvent.ACTION_DOWN && android.os.Build.VERSION.SDK_INT >= 30) view.requestUnbufferedDispatch(InputDevice.SOURCE_CLASS_POINTER)
        val picture = size.value
        val vw = view.width.toFloat()
        val vh = view.height.toFloat()
        when (action) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> {
                if (action == MotionEvent.ACTION_DOWN) onPicture.clear()
                val i = e.actionIndex
                if (AuxTouchMap.toPicture(e.getX(i), e.getY(i), vw, vh, picture.width, picture.height, landed = true) != null) onPicture.add(e.getPointerId(i))
            }
            MotionEvent.ACTION_POINTER_UP -> onPicture.remove(e.getPointerId(e.actionIndex))
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> onPicture.clear()
        }
        val fingers = ArrayList<Triple<Int, Int, Int>>(e.pointerCount)
        for (i in 0 until e.pointerCount) {
            val id = e.getPointerId(i)
            if (id !in onPicture) continue
            val (x, y) = AuxTouchMap.toPicture(e.getX(i), e.getY(i), vw, vh, picture.width, picture.height, landed = false) ?: continue
            fingers.add(Triple(id, x, y))
        }
        val m = ByteBuffer.allocate(2 + fingers.size * 5).put('T'.code.toByte()).put(fingers.size.toByte())
        for ((id, x, y) in fingers) m.put(id.toByte()).putShort(x.toShort()).putShort(y.toShort())
        if (connected.value) outbox.offer(m.array())
    }

    private fun run(surface: Surface, alive: AtomicBoolean) {
        runCatching { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY) }
        while (alive.get()) {
            val sk = Socket()
            socket = sk
            var codec: MediaCodec? = null
            var writer: Thread? = null
            var drain: Thread? = null
            try {
                sk.tcpNoDelay = true
                sk.connect(InetSocketAddress(host, PORT), 1000)
                // The PC sends a keep-alive every couple of seconds: silence means it is gone.
                sk.soTimeout = SILENCE_MS
                val out = sk.getOutputStream()
                outbox.clear()
                writer = Thread({
                    runCatching { while (true) { out.write(outbox.take()); out.flush() } }
                }, "aux-screen-out").apply { start() }
                val input = DataInputStream(sk.getInputStream())
                while (alive.get()) {
                    val length = input.readInt()
                    // Whatever answers on the port is not trusted: a wrong length ends the session.
                    if (length < 5 || length > MAX_MESSAGE) throw java.io.IOException("bad length $length")
                    val type = input.readUnsignedByte()
                    val field = input.readInt()
                    val payload = ByteArray(length - 5).also { input.readFully(it) }
                    when (type.toChar()) {
                        'H' -> {
                            val w = field ushr 16
                            val h = field and 0xFFFF
                            if (w !in 16..4096 || h !in 16..4096) throw java.io.IOException("bad size ${w}x$h")
                            lastSize = IntSize(w, h); size.value = lastSize
                            connected.value = true
                        }
                        'V' -> {
                            outbox.offer(ByteBuffer.allocate(5).put('A'.code.toByte()).putInt(field).array())
                            val c = codec ?: decoder(surface).also { made ->
                                codec = made
                                drain = Thread({ drain(made, alive) }, "aux-screen-draw").apply { start() }
                            }
                            // Every frame goes in: the stream has P-frames, so a dropped one would
                            // leave the picture broken until the next key frame.
                            var i = -1
                            while (i < 0 && alive.get()) i = c.dequeueInputBuffer(20_000)
                            if (i >= 0) {
                                val buffer = c.getInputBuffer(i)!!
                                if (payload.size > buffer.capacity()) throw java.io.IOException("frame larger than the decoder takes")
                                buffer.clear(); buffer.put(payload)
                                c.queueInputBuffer(i, 0, payload.size, field.toLong(), 0)
                            }
                        }
                        // 'K' (keep-alive) and anything newer: nothing to do.
                    }
                }
            } catch (_: Exception) {
                // PC side not there (yet), cable pulled, or stop(): try again while wanted.
            } catch (_: OutOfMemoryError) {
                // A length within the limit that still does not fit: same as a broken stream.
            } finally {
                connected.value = false
                runCatching { sk.close() }
                writer?.interrupt()
                drain?.interrupt()
                runCatching { drain?.join(300) }
                runCatching { codec?.stop() }
                runCatching { codec?.release() }
            }
            if (alive.get()) runCatching { Thread.sleep(700) }
        }
    }

    private fun decoder(surface: Surface): MediaCodec {
        val s = size.value
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, s.width.coerceAtLeast(16), s.height.coerceAtLeast(16))
        format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        format.setInteger(MediaFormat.KEY_PRIORITY, 0)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, MAX_MESSAGE)
        return MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC).apply { configure(format, surface, null, 0); start() }
    }

    /** Every decoded frame goes straight to the screen. */
    private fun drain(codec: MediaCodec, alive: AtomicBoolean) {
        runCatching { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY) }
        val info = MediaCodec.BufferInfo()
        runCatching {
            while (alive.get() && !Thread.currentThread().isInterrupted) {
                val i = codec.dequeueOutputBuffer(info, 20_000)
                if (i >= 0) codec.releaseOutputBuffer(i, true)
            }
        }
    }

    companion object {
        /** The last picture size any session was told: a new view starts at the right shape. */
        @Volatile var lastSize = IntSize(4, 3)
        const val PORT = 47810
        /** Largest message taken from the PC: far above any frame of a 4096 × 4096 picture. */
        private const val MAX_MESSAGE = 4 shl 20
        private const val SILENCE_MS = 6000

        /**
         * Where the PC is: the phone itself over the cable ("adb reverse"), the PC's address over
         * Wi-Fi. Set by the activity from the controller's own connection.
         */
        @Volatile var host = "127.0.0.1"
    }
}

/** The second screen, as large as fits in [modifier] at the picture's own shape; touches go to the PC. */
@Composable
fun AuxScreenView(modifier: Modifier = Modifier) {
    val client = remember { AuxScreenClient() }
    val size by client.size
    val connected by client.connected
    Box(modifier, contentAlignment = Alignment.Center) {
        AndroidView(
            factory = { context ->
                SurfaceView(context).apply {
                    holder.addCallback(object : SurfaceHolder.Callback {
                        override fun surfaceCreated(holder: SurfaceHolder) = client.start(holder.surface)
                        override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {}
                        override fun surfaceDestroyed(holder: SurfaceHolder) = client.stop()
                    })
                    setOnTouchListener { v, e -> client.touch(v, e); true }
                }
            },
            modifier = Modifier.aspectRatio(size.width.coerceAtLeast(1).toFloat() / size.height.coerceAtLeast(1)),
            // The buffer always has the picture's size and the system scales it to the view:
            // a view that changes shape after the first frames cannot leave the picture stretched.
            update = { if (size.width >= 16 && size.height >= 16) it.holder.setFixedSize(size.width, size.height) },
        )
        if (!connected) {
            // Where it is looking, under the message: a wrong address is the usual reason to wait.
            val from = AuxScreenClient.host.let { if (it == "127.0.0.1") "USB" else "$it:${AuxScreenClient.PORT}" }
            androidx.compose.foundation.layout.Column(
                Modifier.background(Color.Black.copy(alpha = 0.55f), androidx.compose.foundation.shape.RoundedCornerShape(12.dp))
                    .padding(horizontal = 14.dp, vertical = 10.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
            ) {
                Text(str(R.string.aux_waiting), color = Color.White.copy(alpha = 0.85f), fontSize = 13.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.Center)
                Text(from, color = Color.White.copy(alpha = 0.55f), fontSize = 11.sp, textAlign = TextAlign.Center)
            }
        }
    }
}
