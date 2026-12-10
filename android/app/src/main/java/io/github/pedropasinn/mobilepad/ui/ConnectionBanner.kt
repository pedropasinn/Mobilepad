package io.github.pedropasinn.mobilepad.ui

import android.os.Build
import android.view.HapticFeedbackConstants
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.LinkOff
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.str
import kotlinx.coroutines.delay

/** What [ConnectionBanner] says; [NONE] while the link is fine or was never up. */
internal enum class BannerState { NONE, RECONNECTING, LOST, BACK }

/**
 * Whether the banner shows, from what the connection did: only a link that was up and dropped
 * counts (the first connection has the home screen for that), and coming back is said once.
 */
internal class BannerLogic {
    private var wasUp = false
    private var dropped = false

    /** The state to show for [kind], and whether the phone should vibrate now (a change the player must feel). */
    fun next(kind: StatusKind): Pair<BannerState, Boolean> = when (kind) {
        StatusKind.CONNECTED -> {
            val back = dropped
            wasUp = true; dropped = false
            (if (back) BannerState.BACK else BannerState.NONE) to back
        }
        StatusKind.BUSY -> if (wasUp) {
            val first = !dropped
            dropped = true
            BannerState.RECONNECTING to first
        } else BannerState.NONE to false
        StatusKind.ERROR -> if (wasUp) {
            val first = !dropped
            dropped = true
            BannerState.LOST to first
        } else BannerState.NONE to false
        // Disconnected by the user: nothing to report.
        StatusKind.IDLE -> { wasUp = false; dropped = false; BannerState.NONE to false }
    }
}

/**
 * The connection while the player looks at the monitor, not at the phone: when the link drops a
 * panel in the middle of the controller says so and the phone vibrates; when it comes back it says
 * that for a moment and vibrates once more. The panel takes no touches, so the controls under it
 * keep working. Steady states stay on HOME's ring only.
 */
@Composable
internal fun ConnectionBanner(kind: StatusKind, words: String, modifier: Modifier = Modifier) {
    val logic = remember { BannerLogic() }
    var state by remember { mutableStateOf(BannerState.NONE) }
    val view = LocalView.current
    LaunchedEffect(kind) {
        val (next, buzz) = logic.next(kind)
        state = next
        if (buzz) {
            val drop = next != BannerState.BACK
            val effect = when {
                Build.VERSION.SDK_INT >= 30 -> if (drop) HapticFeedbackConstants.REJECT else HapticFeedbackConstants.CONFIRM
                else -> if (drop) HapticFeedbackConstants.LONG_PRESS else HapticFeedbackConstants.VIRTUAL_KEY
            }
            view.performHapticFeedback(effect)
        }
        if (next == BannerState.BACK) { delay(BACK_SHOWN_MS); state = BannerState.NONE }
    }
    AnimatedVisibility(state != BannerState.NONE, modifier.fillMaxSize(), enter = fadeIn(), exit = fadeOut()) {
        Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            BannerPanel(state, words)
        }
    }
}

/** The panel itself: one icon, a title and one line, on a dark plate readable over any skin. */
@Composable
internal fun BannerPanel(state: BannerState, words: String) {
    val (icon, color, title) = when (state) {
        BannerState.LOST -> Triple(Icons.Rounded.LinkOff, Danger, str(R.string.banner_lost))
        BannerState.BACK -> Triple(Icons.Rounded.CheckCircle, Success, str(R.string.banner_back))
        else -> Triple(Icons.Rounded.Sync, Warning, str(R.string.banner_reconnecting))
    }
    val line = if (state == BannerState.LOST) str(R.string.banner_hint_error) else words
    val turn by rememberInfiniteTransition(label = "banner").animateFloat(
        0f, 360f, infiniteRepeatable(tween(1100, easing = LinearEasing), RepeatMode.Restart), label = "banner",
    )
    Row(
        Modifier
            .widthIn(max = 340.dp)
            .background(BannerPlate, RoundedCornerShape(18.dp))
            .padding(horizontal = 20.dp, vertical = 14.dp)
            .semantics { liveRegion = LiveRegionMode.Polite },
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Icon(icon, null, tint = color, modifier = Modifier.size(30.dp).then(if (state == BannerState.RECONNECTING) Modifier.rotate(turn) else Modifier))
        Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(title, color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1)
            if (line.isNotBlank()) {
                Text(line, color = Color.White.copy(alpha = 0.78f), fontSize = 13.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

/** Near-black plate: white text on it stays above 15:1 whatever the skin behind. */
internal val BannerPlate = Color(0xEB0E0C14)

private const val BACK_SHOWN_MS = 1500L
