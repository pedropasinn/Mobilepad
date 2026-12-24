package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.lab.LabProbe
import io.github.pedropasinn.mobilepad.lab.LabStage
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.StateQueue

/**
 * Sends states at the pace the radio takes them. Sending only queues: when states come faster than the
 * radio delivers them (a stick moving at touch rate, ~200+ per second), the queue grows and every later
 * input waits behind it (the Lab measured 200 ms+ at 250 states/s). So reports go out at most one per
 * [minIntervalMs], always the newest state: a change after a quiet moment still leaves at once, and a
 * burst is conflated instead of queued, except for a whole press ([StateQueue]).
 */
class PacedSender(private val minIntervalMs: () -> Int, private val write: (ControllerState) -> Boolean) {
    private val lock = Object()
    private val pending = StateQueue()
    private var lastSentNs = 0L
    private var sender: Thread? = null
    @Volatile private var pace = AdaptivePace(minIntervalMs())

    /** The gap in use now: the minimum, longer while the radio is busy ([AdaptivePace]). */
    val intervalMs: Int get() = pace.intervalMs

    fun reset() { pace = AdaptivePace(minIntervalMs()) }

    fun offer(state: ControllerState) {
        val interval = pace.intervalMs * 1_000_000L
        synchronized(lock) {
            if (interval <= 0 || (pending.isEmpty && System.nanoTime() - lastSentNs >= interval)) {
                lastSentNs = System.nanoTime()
                pending.restart(state)
                send(state)
                return
            }
            pending.offer(state)
            if (sender == null) {
                sender = Thread(::loop, "bt-pace").apply {
                    isDaemon = true
                    priority = Thread.MAX_PRIORITY
                    start()
                }
            }
            lock.notifyAll()
        }
    }

    private fun loop() {
        while (true) {
            val next = synchronized(lock) {
                while (pending.isEmpty) lock.wait()
                val wait = lastSentNs + pace.intervalMs * 1_000_000L - System.nanoTime()
                if (wait > 0) {
                    lock.wait(wait / 1_000_000L, (wait % 1_000_000L).toInt())
                    return@synchronized null
                }
                lastSentNs = System.nanoTime()
                pending.poll()
            } ?: continue
            send(next)
        }
    }

    private fun send(state: ControllerState) {
        val start = System.nanoTime()
        val sent = write(state)
        val end = System.nanoTime()
        pace.onSent(sent, (end - start) / 1e6, end / 1_000_000L)
        // Lab stage `send`: the report was handed over (off outside a lab run).
        if (sent && LabProbe.enabled) LabProbe.record(LabStage.SEND, state)
    }
}
