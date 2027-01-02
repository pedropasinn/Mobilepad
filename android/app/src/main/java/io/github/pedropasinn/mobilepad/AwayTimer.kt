package io.github.pedropasinn.mobilepad

/** How long the phone stays connected after the player leaves the app without closing it. */
enum class AwayLimit(val ms: Long) {
    /** The shortest: choosing a file or scanning the QR code also leaves the app for a moment. */
    SEC_30(30_000L),
    MIN_1(60_000L),
    /** Long enough to answer a message and come back to the game. */
    MIN_5(5 * 60_000L),
    MIN_15(15 * 60_000L),
    MIN_30(30 * 60_000L),
    HOUR_1(60 * 60_000L);

    companion object {
        val DEFAULT = MIN_5
        fun of(name: String?) = entries.firstOrNull { it.name == name } ?: DEFAULT
    }
}

/**
 * Ends the link [limitMs] after the app left the screen. It counts from that moment whatever the link
 * does meanwhile: one that drops and comes back does not start the count again, and one that comes up
 * after the time is over ends at once.
 *
 * It belongs to the process, not to [LinkService]: Android stops that service when the link drops and
 * refuses to start it again from the background, and the count used to be lost with it (the phone then
 * stayed connected for hours).
 *
 * @param now milliseconds that also count while the phone sleeps.
 * @param schedule asks for a [check] after so many milliseconds, or for none (null).
 */
class AwayTimer(
    private val now: () -> Long,
    private val limitMs: () -> Long,
    private val schedule: (Long?) -> Unit,
    private val isLinked: () -> Boolean,
    private val close: () -> Unit,
) {
    private var since: Long? = null

    fun left() {
        if (since == null) since = now()
        check()
    }

    fun back() {
        since = null
        schedule(null)
    }

    /** Called when the time may be over, and when the link changes. Early calls do no harm. */
    fun check() {
        val left = (since ?: return) + limitMs() - now()
        if (left > 0) return schedule(left)
        schedule(null)
        if (isLinked()) close()
    }
}
