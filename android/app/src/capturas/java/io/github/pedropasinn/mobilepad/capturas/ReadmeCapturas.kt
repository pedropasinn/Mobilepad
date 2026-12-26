package io.github.pedropasinn.mobilepad.capturas

import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Explore
import androidx.compose.runtime.Composable
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.android.resources.ScreenOrientation
import io.github.pedropasinn.mobilepad.GameProfile
import io.github.pedropasinn.mobilepad.bt.SavedHost
import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.macro.MacroConfig
import io.github.pedropasinn.mobilepad.net.FoundHost
import io.github.pedropasinn.mobilepad.net.PcLauncher
import io.github.pedropasinn.mobilepad.net.PlayTarget
import io.github.pedropasinn.mobilepad.previewResources
import io.github.pedropasinn.mobilepad.screen.ShizukuScreen
import io.github.pedropasinn.mobilepad.ui.AppTheme
import io.github.pedropasinn.mobilepad.ui.BluetoothPanel
import io.github.pedropasinn.mobilepad.ui.ControllerPanel
import io.github.pedropasinn.mobilepad.ui.ControllerScreen
import io.github.pedropasinn.mobilepad.ui.GuideConnection
import io.github.pedropasinn.mobilepad.ui.GuideHost
import io.github.pedropasinn.mobilepad.ui.GuideStart
import io.github.pedropasinn.mobilepad.ui.HomeScreen
import io.github.pedropasinn.mobilepad.ui.LayoutPreset
import io.github.pedropasinn.mobilepad.ui.Link
import io.github.pedropasinn.mobilepad.ui.MobilepadTheme
import io.github.pedropasinn.mobilepad.ui.PadLayout
import io.github.pedropasinn.mobilepad.ui.PausePage
import io.github.pedropasinn.mobilepad.ui.PlayPanel
import io.github.pedropasinn.mobilepad.ui.Section
import io.github.pedropasinn.mobilepad.ui.SettingsPanel
import io.github.pedropasinn.mobilepad.ui.SetupGuideScreen
import io.github.pedropasinn.mobilepad.ui.SkinId
import io.github.pedropasinn.mobilepad.ui.StatusKind
import io.github.pedropasinn.mobilepad.ui.UpdatePanel
import io.github.pedropasinn.mobilepad.ui.builtInStyle
import io.github.pedropasinn.mobilepad.ui.editor.MacroHomeScreen
import io.github.pedropasinn.mobilepad.update.Release
import io.github.pedropasinn.mobilepad.update.UpdateState
import kotlinx.coroutines.flow.MutableStateFlow
import org.junit.Before
import org.junit.Rule
import org.junit.Test

/**
 * The README's pictures: the current screens in English, with made-up computers, at the Galaxy S25's
 * full size. `tools/imagens-readme.sh` renders them and puts them in docs/images.
 */
class ReadmeCapturas {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 2340, screenHeight = 1080, xdpi = 480, ydpi = 480,
            density = Density.create(480), orientation = ScreenOrientation.LANDSCAPE, locale = "en",
        ),
        showSystemUi = false, maxPercentDifference = 0.1, useDeviceResolution = true,
    )

    @Before fun textos() { previewResources = paparazzi.context.resources }

    private val computers = listOf(
        PlayTarget.Cable("desktop"),
        PlayTarget.Network(FoundHost("living-room", "192.168.0.12", 47800), true),
    )
    private val games = listOf("Hollow Knight", "Celeste", "Mario Kart 8 Deluxe", "Stardew Valley", "Dolphin", "RetroArch")
        .mapIndexed { i, n -> PcLauncher("$i", n, "") }

    private fun snap(content: @Composable () -> Unit) = paparazzi.snapshot { MobilepadTheme(AppTheme.DARK, content) }

    private fun pad(
        layout: PadLayout = PadLayout(), skin: SkinId = SkinId.VIOLET, link: Link = Link.USB, menu: Boolean = false, editing: Boolean = false,
    ) = snap {
        ControllerScreen(
            input = GamepadInput(), status = "desktop · Cable", radial = null, rttMs = 1.0f, statusKind = StatusKind.CONNECTED, link = link,
            style = builtInStyle(skin, ""), landscapeLayout = layout, onDisconnect = {}, onEditLayout = {}, onSwapLayout = {},
            pcLaunchers = games, startWithMenu = menu, startPage = PausePage.MAIN, rumble = true, onRumble = {}, onSteering = {},
            editingLayout = editing,
        )
    }

    private fun preset(p: LayoutPreset) = p.build(780f, 360f, false)

    private fun profile(id: String, name: String, skin: SkinId, p: LayoutPreset) =
        GameProfile(id, name, skin.name, "", preset(p).encode(), "", "AUTO", "", "", "")

    private fun home(
        kind: StatusKind = StatusKind.IDLE, targets: List<PlayTarget> = emptyList(), section: Section = Section.CONNECT, open: String? = null,
        update: UpdateState = UpdateState.None,
    ) = snap {
        val connected = kind == StatusKind.CONNECTED
        HomeScreen(
            status = "", statusKind = kind, link = if (connected) Link.USB else Link.NONE, onScan = {}, searching = false, onSearch = {},
            play = PlayPanel(kind, if (connected) Link.USB else Link.NONE, if (connected) "desktop" else "", 1.0f.takeIf { connected }, "", targets, games.take(3), {}, {}, {}, {}, {}),
            initialTarget = "", found = emptyList(), onFound = {}, onUsb = {}, onConnect = {},
            bluetooth = BluetoothPanel(
                true, "", emptyList(), {}, {}, {}, "xbox", {}, {}, phoneOn = true, switchAccepts = false,
                saved = listOf(SavedHost("a", "desktop", "xbox"), SavedHost("b", "Living room TV", "generic")),
            ),
            controller = ControllerPanel(
                builtIn = SkinId.VIOLET, onBuiltIn = {}, skins = emptyList(), selected = null, onSelect = {}, onImport = {}, onDelete = {},
                preview = null, onPreviewDone = {}, currentName = "Violet", macroSummary = "3 macros, 1 wheel", onMacros = {},
                orientation = io.github.pedropasinn.mobilepad.ScreenOrientation.LANDSCAPE, onOrientation = {},
                style = builtInStyle(SkinId.VIOLET, "Violet"),
                profiles = listOf(
                    profile("1", "Mario Kart 8", SkinId.VIOLET, LayoutPreset.MARIO_KART_8),
                    profile("2", "Hollow Knight", SkinId.FROST, LayoutPreset.DEFAULT),
                    profile("3", "Retro", SkinId.CREAM, LayoutPreset.RETRO),
                ),
                activeProfile = "1",
            ),
            settings = SettingsPanel(theme = AppTheme.DARK, onTheme = {}, language = "", onLanguage = {}, shizuku = ShizukuScreen.Availability.READY, onShizukuPermission = {}, update = UpdatePanel(update)),
            section = section, startOpen = open,
            motion = { emptyList() },
        )
    }

    @Test fun controller() = pad()
    @Test fun mario_kart() = pad(preset(LayoutPreset.MARIO_KART_8))
    @Test fun skin_frost() = pad(skin = SkinId.FROST, link = Link.WIFI)
    @Test fun skin_cream() = pad(skin = SkinId.CREAM, link = Link.BLUETOOTH)
    @Test fun layout_editor() = pad(preset(LayoutPreset.MARIO_KART_8), editing = true)
    @Test fun menu() = pad(menu = true)
    @Test fun home() = home(targets = computers)
    @Test fun update() = home(targets = computers, update = UpdateState.Available(Release("0.5.0", "", 1, "")))
    @Test fun bluetooth() = home(open = "bt")
    @Test fun skins() = home(section = Section.CONTROLLER, open = "skin")
    @Test fun layouts() = home(section = Section.CONTROLLER, open = "layout")
    @Test fun profiles() = home(section = Section.CONTROLLER, open = "profiles")
    @Test fun macros() = snap { MacroHomeScreen(MacroConfig.parse(MacroConfig.EXAMPLE), MutableStateFlow(GamepadInput().state.value), {}, {}, {}) }
    @Test fun cable_guide() = snap {
        SetupGuideScreen(GuideStart.WELCOME, GuideConnection(emptyList()), bluetooth = BluetoothPanel(false, "", emptyList(), {}, {}, {}, "generic", {}, {}), startHost = GuideHost.LINUX, startStep = 2, onDone = {})
    }
}
