package io.github.pedropasinn.mobilepad.protocol

/**
 * States waiting for the link. Only the newest matters (a moving stick must not pile up behind a busy
 * radio), with one exception: a press that began and ended while waiting. Keeping just the newest would
 * swallow it, and the game would never see the button (Lab test `tap`, 23/12/2026). So a waiting state is
 * replaced only when no button changes twice; otherwise the new one waits behind it.
 */
class StateQueue {
    private var sent = ControllerState.NEUTRAL
    private val waiting = ArrayDeque<ControllerState>(MAX_WAITING)

    @get:Synchronized
    val isEmpty: Boolean get() = waiting.isEmpty()

    @Synchronized
    fun offer(state: ControllerState) {
        val last = waiting.lastOrNull()
        if (last != null) {
            val before = if (waiting.size > 1) waiting[waiting.size - 2] else sent
            val swallowed = (held(before) xor held(last)) and (held(last) xor held(state))
            if (swallowed == 0 || waiting.size == MAX_WAITING) waiting.removeLast()
        }
        waiting.addLast(state)
    }

    /** The next state to send, or null. */
    @Synchronized
    fun poll(): ControllerState? = waiting.removeFirstOrNull()?.also { sent = it }

    /** [state] is going out by another way (the first one of a link): nothing older may follow it. */
    @Synchronized
    fun restart(state: ControllerState) {
        waiting.clear()
        sent = state
    }

    /** Buttons, and the triggers as buttons: pressed at all or not. */
    private fun held(s: ControllerState) =
        s.buttons or (if (s.leftTrigger > 0) 1 shl 16 else 0) or (if (s.rightTrigger > 0) 1 shl 17 else 0)

    private companion object {
        /** A press and its release. More would only add delay when buttons change faster than the link. */
        const val MAX_WAITING = 2
    }
}
