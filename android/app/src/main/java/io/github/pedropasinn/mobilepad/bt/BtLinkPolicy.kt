package io.github.pedropasinn.mobilepad.bt

import kotlin.random.Random

/**
 * Gap between gamepad reports that follows the radio. `sendReport()` only queues; when the link is busy
 * (other controllers, audio on the same radio) it starts refusing reports or taking long to return. Then
 * the gap grows a step (12 → 16 → 20 → 24 ms), so reports stop piling up and arriving in bursts; after
 * [CALM_MS] without trouble it comes back a step. A base of 0 turns pacing off and stays off.
 */
class AdaptivePace(private val baseMs: Int) {
    var intervalMs: Int = baseMs
        private set
    private var lastChangeMs = Long.MIN_VALUE / 2
    private var lastTroubleMs = Long.MIN_VALUE / 2

    /** One report sent: [ok] what sendReport returned, [tookMs] how long the call took. Returns the gap to use now. */
    @Synchronized
    fun onSent(ok: Boolean, tookMs: Double, nowMs: Long): Int {
        if (baseMs <= 0) return 0
        val trouble = !ok || tookMs > SLOW_CALL_MS
        if (trouble) {
            lastTroubleMs = nowMs
            if (intervalMs < baseMs + MAX_EXTRA_MS && nowMs - lastChangeMs >= STEP_GAP_MS) {
                intervalMs += STEP_MS
                lastChangeMs = nowMs
            }
        } else if (intervalMs > baseMs && nowMs - lastTroubleMs >= CALM_MS && nowMs - lastChangeMs >= CALM_MS) {
            intervalMs -= STEP_MS
            lastChangeMs = nowMs
        }
        return intervalMs
    }

    companion object {
        const val STEP_MS = 4
        const val MAX_EXTRA_MS = 12
        const val SLOW_CALL_MS = 8.0
        const val STEP_GAP_MS = 1_000L
        const val CALM_MS = 5_000L
    }
}

/**
 * When the phone itself asks a paired host to connect. Phone and host both trying at the same moment
 * is what made hosts refuse ("operation already in progress") and the link connect several times in a
 * row: so the phone waits a random moment first (the host usually connects on its own meanwhile), waits
 * longer after each recent try, and gives up for a while after [MAX_PER_MINUTE] tries in a minute.
 */
class ConnectBackoff(private val random: Random = Random.Default) {
    private val attempts = ArrayDeque<Long>()

    /** How long to wait before trying now, or null when it tried too often in the last minute. */
    fun delayMs(nowMs: Long): Long? {
        while (attempts.isNotEmpty() && nowMs - attempts.first() > WINDOW_MS) attempts.removeFirst()
        if (attempts.size >= MAX_PER_MINUTE) return null
        val base = random.nextLong(MIN_DELAY_MS, MAX_DELAY_MS + 1)
        return base shl attempts.size
    }

    /** A try was made at [nowMs]. */
    fun tried(nowMs: Long) { attempts.addLast(nowMs) }

    /** Connected: the next drop starts from a short wait again. */
    fun reset() = attempts.clear()

    companion object {
        const val MIN_DELAY_MS = 300L
        const val MAX_DELAY_MS = 1_500L
        const val MAX_PER_MINUTE = 4
        const val WINDOW_MS = 60_000L
    }
}
