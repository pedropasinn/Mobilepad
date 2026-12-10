package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.unit.dp
import com.github.takahirom.roborazzi.captureRoboImage
import io.github.pedropasinn.mobilepad.input.GamepadInput
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode

/**
 * The two proposals of docs/design/README.md drawn by the app's own composables, at the size of a
 * Galaxy S25 in landscape (832 × 384 dp, 2340 × 1080 px), in use and while reconnecting.
 * `./gradlew testDebugUnitTest --tests '*DesignScreenshots*'` writes the PNGs to app/build/design/.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [35], qualifiers = "pt-rBR-w832dp-h384dp-land-450dpi")
class DesignScreenshots {
    @get:Rule val compose = createComposeRule()

    private val w = 832f
    private val h = 384f
    private val wifi = "Wi-Fi: Galaxy Book"
    private val retrying = "Conectando a 192.168.0.12:47800…"

    @Composable
    private fun Controller(layout: PadLayout, kind: StatusKind, words: String, link: Link, strip: Boolean) {
        MobilepadTheme(AppTheme.DARK) {
            Box(Modifier.fillMaxSize()) {
                ControllerScreen(
                    input = GamepadInput(), status = words, radial = null,
                    statusKind = kind, link = link, onDisconnect = {},
                    landscapeLayout = layout, connectionBanner = !strip,
                )
                // Proposal B: the state always on, in a strip at the top (free in the compact layout).
                if (strip) StatusPill(words, kind, Modifier.align(Alignment.TopCenter).padding(top = 10.dp))
            }
        }
    }

    /** Connected, then (if [drop]) the link drops: the banner shows what the player would feel. */
    private fun shoot(name: String, layout: PadLayout, strip: Boolean, drop: StatusKind?) {
        val kind = mutableStateOf(StatusKind.CONNECTED)
        val words = mutableStateOf(wifi)
        val link = mutableStateOf(Link.WIFI)
        compose.mainClock.autoAdvance = false
        compose.setContent { Controller(layout, kind.value, words.value, link.value, strip) }
        compose.mainClock.advanceTimeBy(800)
        if (drop != null) {
            kind.value = drop
            link.value = Link.NONE
            words.value = if (drop == StatusKind.ERROR) "192.168.0.12: Connection refused" else retrying
            compose.mainClock.advanceTimeBy(800)
        }
        compose.onRoot().captureRoboImage("build/design/$name.png")
    }

    private val monitor get() = LayoutPreset.MONITOR.build(w, h, false)
    private val compact get() = LayoutPreset.COMPACT.build(w, h, false)

    @Test fun a_uso() = shoot("A-polegares-uso", monitor, strip = false, drop = null)
    @Test fun a_reconexao() = shoot("A-polegares-reconexao", monitor, strip = false, drop = StatusKind.BUSY)
    @Test fun a_perdida() = shoot("A-polegares-conexao-perdida", monitor, strip = false, drop = StatusKind.ERROR)
    @Test fun b_uso() = shoot("B-faixa-uso", compact, strip = true, drop = null)
    @Test fun b_reconexao() = shoot("B-faixa-reconexao", compact, strip = true, drop = StatusKind.BUSY)
    @Test fun atual_uso() = shoot("atual-padrao-uso", PadLayout(), strip = false, drop = null)
}
