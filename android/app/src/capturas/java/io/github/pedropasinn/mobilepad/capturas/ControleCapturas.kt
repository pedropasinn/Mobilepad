package io.github.pedropasinn.mobilepad.capturas

import androidx.compose.runtime.Composable
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.android.resources.ScreenOrientation
import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.previewResources
import io.github.pedropasinn.mobilepad.ui.AppTheme
import io.github.pedropasinn.mobilepad.ui.ControllerScreen
import io.github.pedropasinn.mobilepad.ui.Link
import io.github.pedropasinn.mobilepad.ui.MobilepadTheme
import io.github.pedropasinn.mobilepad.ui.PadLayout
import io.github.pedropasinn.mobilepad.ui.StatusKind
import io.github.pedropasinn.mobilepad.ui.SkinId
import io.github.pedropasinn.mobilepad.ui.builtInStyle
import org.junit.Before
import org.junit.Rule
import org.junit.Test

/**
 * The controller as the Galaxy S25 shows it in landscape (2340 × 1080 px, 420 dpi: 891 × 411 dp),
 * in Portuguese, rendered on the JVM. Run with
 * `./gradlew -Pcapturas :app:recordPaparazziDebug`; images land in app/src/test/snapshots/images.
 */
class ControleCapturas {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 2340, screenHeight = 1080, xdpi = 416, ydpi = 416,
            density = Density.create(420), orientation = ScreenOrientation.LANDSCAPE, locale = "pt-rBR",
        ),
        showSystemUi = false,
        maxPercentDifference = 0.1,
    )

    @Before fun textos() { previewResources = paparazzi.context.resources }

    private fun controle(status: String, kind: StatusKind, link: Link, layout: PadLayout = PadLayout(), skin: SkinId = SkinId.VIOLET) {
        paparazzi.snapshot {
            Tema {
                ControllerScreen(
                    input = GamepadInput(), status = status, radial = null,
                    statusKind = kind, link = link, style = builtInStyle(skin, ""), onDisconnect = {}, landscapeLayout = layout,
                )
            }
        }
    }

    @Composable private fun Tema(content: @Composable () -> Unit) = MobilepadTheme(AppTheme.DARK, content)

    @Test fun atual_conectado_usb() = controle("Conectado por USB", StatusKind.CONNECTED, Link.USB)
    @Test fun atual_reconectando() = controle("Conectando a USB…", StatusKind.BUSY, Link.NONE)
    @Test fun atual_falhou() = controle("Conexão perdida", StatusKind.ERROR, Link.NONE)
    @Test fun skin_rosa() = controle("", StatusKind.CONNECTED, Link.WIFI, skin = SkinId.ROSE)
    @Test fun skin_creme() = controle("", StatusKind.CONNECTED, Link.WIFI, skin = SkinId.CREAM)
    @Test fun skin_neon() = controle("", StatusKind.CONNECTED, Link.WIFI, skin = SkinId.NEON)
    @Test fun skin_gelo() = controle("", StatusKind.CONNECTED, Link.WIFI, skin = SkinId.FROST)
}
