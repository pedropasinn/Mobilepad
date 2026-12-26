package io.github.pedropasinn.mobilepad.protocol

import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.flow

/**
 * Controller states handed from one part of the app to the next, for one collector. A StateFlow keeps
 * only the newest value: with the collector busy (a slow frame), a press that had already ended was
 * never seen. This keeps it, by the rules of [StateQueue].
 */
class StateStream {
    private val queue = StateQueue()
    private val ready = Channel<Unit>(Channel.CONFLATED)
    private var newest = ControllerState.NEUTRAL

    /** Repeated states are skipped, as a StateFlow does. */
    @Synchronized
    fun offer(state: ControllerState) {
        if (state == newest) return
        newest = state
        queue.offer(state)
        ready.trySend(Unit)
    }

    val states: Flow<ControllerState> = flow {
        while (true) {
            while (true) emit(queue.poll() ?: break)
            ready.receive()
        }
    }
}
