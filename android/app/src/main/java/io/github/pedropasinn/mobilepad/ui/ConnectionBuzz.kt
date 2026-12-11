package io.github.pedropasinn.mobilepad.ui

import android.os.Build
import android.view.HapticFeedbackConstants
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalView

/** What the phone should do when the link changes: nothing, one buzz for a drop, one for coming back. */
internal enum class Buzz { NONE, DROP, BACK }

/**
 * When to buzz, from what the connection did. Only a link that was up and dropped counts (the first
 * connection is watched on the home screen), a drop buzzes once however long it lasts or however it
 * moves between reconnecting and failed, and coming back buzzes once. A disconnect asked by the
 * player says nothing.
 */
internal class BuzzLogic {
    private var wasUp = false
    private var dropped = false

    fun next(kind: StatusKind): Buzz = when (kind) {
        StatusKind.CONNECTED -> {
            val back = dropped
            wasUp = true; dropped = false
            if (back) Buzz.BACK else Buzz.NONE
        }
        StatusKind.BUSY, StatusKind.ERROR -> if (wasUp && !dropped) { dropped = true; Buzz.DROP } else Buzz.NONE
        StatusKind.IDLE -> { wasUp = false; dropped = false; Buzz.NONE }
    }
}

/**
 * The connection felt rather than seen, for the player looking at the monitor: the phone vibrates when
 * the link drops and again when it is back. Nothing is drawn; HOME's ring keeps showing the state.
 */
@Composable
internal fun ConnectionBuzz(kind: StatusKind) {
    val logic = remember { BuzzLogic() }
    val view = LocalView.current
    LaunchedEffect(kind) {
        val buzz = logic.next(kind)
        if (buzz == Buzz.NONE) return@LaunchedEffect
        val drop = buzz == Buzz.DROP
        val effect = if (Build.VERSION.SDK_INT >= 30) {
            if (drop) HapticFeedbackConstants.REJECT else HapticFeedbackConstants.CONFIRM
        } else {
            if (drop) HapticFeedbackConstants.LONG_PRESS else HapticFeedbackConstants.VIRTUAL_KEY
        }
        view.performHapticFeedback(effect)
    }
}
