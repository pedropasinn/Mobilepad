package io.github.pedropasinn.mobilepad.capturas

import androidx.compose.material.icons.rounded.Explore
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.android.resources.ScreenOrientation
import io.github.pedropasinn.mobilepad.net.FoundHost
import io.github.pedropasinn.mobilepad.net.PcLauncher
import io.github.pedropasinn.mobilepad.net.PlayTarget
import io.github.pedropasinn.mobilepad.previewResources
import io.github.pedropasinn.mobilepad.ui.AppTheme
import io.github.pedropasinn.mobilepad.ui.BluetoothPanel
import io.github.pedropasinn.mobilepad.ui.ControllerPanel
import io.github.pedropasinn.mobilepad.ui.HomeScreen
import io.github.pedropasinn.mobilepad.ui.LayoutPreset
import io.github.pedropasinn.mobilepad.ui.Link
import io.github.pedropasinn.mobilepad.ui.MobilepadTheme
import io.github.pedropasinn.mobilepad.ui.PlayPanel
import io.github.pedropasinn.mobilepad.ui.Section
import io.github.pedropasinn.mobilepad.ui.SettingsPanel
import io.github.pedropasinn.mobilepad.ui.SkinId
import io.github.pedropasinn.mobilepad.ui.StatusKind
import io.github.pedropasinn.mobilepad.ui.builtInStyle
import org.junit.Before
import org.junit.Rule
import org.junit.Test

private val Deitado = DeviceConfig.PIXEL_5.copy(
    screenWidth = 2340, screenHeight = 1080, xdpi = 480, ydpi = 480,
    density = Density.create(480), orientation = ScreenOrientation.LANDSCAPE, locale = "pt-rBR",
)

/** The home screen in its states, as the Galaxy S25 shows it (480 dpi: 780 × 360 dp), in Portuguese. */
abstract class BaseInicio(device: DeviceConfig) {
    @get:Rule
    val paparazzi = Paparazzi(deviceConfig = device, showSystemUi = false, maxPercentDifference = 0.1)

    @Before fun textos() { previewResources = paparazzi.context.resources }

    protected val cabo = PlayTarget.Cable("sala")
    protected val rede = PlayTarget.Network(FoundHost("quarto", "10.0.0.2", 47800), true)
    protected val mudo = PlayTarget.Network(FoundHost("escritorio", "10.0.0.3", 47800), false)
    protected val jogos = listOf(PcLauncher("1", "ES-DE", ""), PcLauncher("2", "Mario Kart 8 Deluxe", ""), PcLauncher("3", "Hollow Knight", ""))

    protected fun painel(kind: StatusKind, alvos: List<PlayTarget> = emptyList(), erro: String = "") = PlayPanel(
        kind, if (kind == StatusKind.CONNECTED) Link.USB else Link.NONE, if (kind == StatusKind.IDLE) "" else "sala", 1.4f.takeIf { kind == StatusKind.CONNECTED },
        erro, alvos, jogos, {}, {}, {}, {}, {},
    )

    protected fun guia(host: io.github.pedropasinn.mobilepad.ui.GuideHost? = null, passo: Int = 0, alvos: List<PlayTarget> = emptyList(), bt: Boolean = false) = paparazzi.snapshot {
        MobilepadTheme(AppTheme.DARK) {
            io.github.pedropasinn.mobilepad.ui.SetupGuideScreen(
                io.github.pedropasinn.mobilepad.ui.GuideStart.WELCOME, io.github.pedropasinn.mobilepad.ui.GuideConnection(alvos), bluetooth = io.github.pedropasinn.mobilepad.ui.BluetoothPanel(bt, "", listOf("a" to "TV da sala"), {}, {}, {}, "generic", {}, {}), startHost = host, startStep = passo, onDone = {},
            )
        }
    }

    protected fun pausa(pagina: io.github.pedropasinn.mobilepad.ui.PausePage) = paparazzi.snapshot {

        MobilepadTheme(AppTheme.DARK) {
            io.github.pedropasinn.mobilepad.ui.ControllerScreen(
                input = io.github.pedropasinn.mobilepad.input.GamepadInput(), status = "sala · Cabo", radial = null, rttMs = 1.4f,
                statusKind = StatusKind.CONNECTED, link = Link.USB, onDisconnect = {}, onEditLayout = {}, onSwapLayout = {}, pcLaunchers = jogos + PcLauncher("4", "Super Mario 3D Land (3DS)", "") + PcLauncher("5", "Pokémon X (3DS)", "") + PcLauncher("6", "Zelda (Switch)", ""), startWithMenu = true, startPage = pagina, onRumble = {}, rumble = true, onSteering = {},
            )
        }
    }

    protected fun btSalvos(modo: String) = BluetoothPanel(
        true, if (modo == "switch") "No Switch, abra Controles → Mudar empunhadura/ordem e toque em Tornar visível: o celular aparece como \"Pro Controller\"" else "Pronto. No outro aparelho, abra o Bluetooth e adicione “Xbox Wireless Controller”.",
        emptyList(), {}, {}, {}, modo, {}, {}, phoneOn = true, switchAccepts = false,
        saved = listOf(io.github.pedropasinn.mobilepad.bt.SavedHost("a", "omarchy", "xbox"), io.github.pedropasinn.mobilepad.bt.SavedHost("b", "TV da sala", "playstation")),
    )

    protected val versaoNova = io.github.pedropasinn.mobilepad.update.UpdateState.Available(io.github.pedropasinn.mobilepad.update.Release("0.4.0", "", 1, ""))

    protected fun tela(play: PlayPanel, tema: AppTheme = AppTheme.DARK, secao: Section = Section.CONNECT, aberto: String? = null, novo: io.github.pedropasinn.mobilepad.update.UpdateState = io.github.pedropasinn.mobilepad.update.UpdateState.None, bt: BluetoothPanel = BluetoothPanel(false, "", emptyList(), {}, {}, {}, "", {}, {})) = paparazzi.snapshot {
        MobilepadTheme(tema) {
            HomeScreen(
                status = "Conectado", statusKind = play.kind, link = play.link, onScan = {}, searching = false, onSearch = {},
                play = play, initialTarget = "", found = listOf(FoundHost("quarto", "10.0.0.2", 47800)), onFound = {}, onUsb = {}, onConnect = {},
                bluetooth = bt,
                controller = ControllerPanel(
                    builtIn = SkinId.VIOLET, onBuiltIn = {}, skins = emptyList(), selected = null, onSelect = {}, onImport = {}, onDelete = {}, preview = null, onPreviewDone = {},
                    currentName = "Violeta", macroSummary = "2 macros, 1 roda", onMacros = {}, orientation = io.github.pedropasinn.mobilepad.ScreenOrientation.LANDSCAPE,
                    onOrientation = {}, remap = emptyMap(), onRemap = {}, style = builtInStyle(SkinId.VIOLET, "Violeta"),
                    layout = LayoutPreset.MARIO_KART_8.build(772f, 360f, false),
                ),
                settings = SettingsPanel(theme = tema, onTheme = {}, language = "", onLanguage = {}, shizuku = io.github.pedropasinn.mobilepad.screen.ShizukuScreen.Availability.READY, onShizukuPermission = {}, update = io.github.pedropasinn.mobilepad.ui.UpdatePanel(novo)),
                section = secao, startOpen = aberto, motion = { listOf(io.github.pedropasinn.mobilepad.ui.PaneItem("a", androidx.compose.material.icons.Icons.Rounded.Explore, io.github.pedropasinn.mobilepad.ui.Hue.TEAL, "Volante por inclinação", "Ligado", on = true) {}, io.github.pedropasinn.mobilepad.ui.PaneItem("b", androidx.compose.material.icons.Icons.Rounded.Explore, io.github.pedropasinn.mobilepad.ui.Hue.VIOLET, "Giroscópio", "Desligado", on = false) {}) },
            )
        }
    }
}

class InicioCapturas : BaseInicio(Deitado) {
    @Test fun atualizacao() = tela(painel(StatusKind.IDLE, listOf(cabo, rede, mudo)), novo = versaoNova)
    @Test fun atualizacao_sobre() = tela(painel(StatusKind.IDLE), secao = Section.SETTINGS, aberto = "about", novo = versaoNova)
    @Test fun guia_1() = guia()
    @Test fun guia_2() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX)
    @Test fun guia_3() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 1)
    @Test fun guia_4() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 1, listOf(cabo, rede))
    @Test fun guia_5() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.SWITCH)
    @Test fun guia_6() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.ANDROID_TV)
    @Test fun guia_7() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.ANDROID_TV, bt = true)
    @Test fun guia_cabo_linux() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 2)
    @Test fun guia_cabo_windows() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.WINDOWS, 2)
    @Test fun menu() = pausa(io.github.pedropasinn.mobilepad.ui.PausePage.MAIN)
    @Test fun menu_jogos() = pausa(io.github.pedropasinn.mobilepad.ui.PausePage.GAMES)
    @Test fun menu_layouts() = pausa(io.github.pedropasinn.mobilepad.ui.PausePage.LAYOUTS)
    @Test fun menu_macros() = pausa(io.github.pedropasinn.mobilepad.ui.PausePage.MACROS)

    @Test fun pronto() = tela(painel(StatusKind.IDLE, listOf(cabo, rede, mudo)))
    @Test fun vazio() = tela(painel(StatusKind.IDLE))
    @Test fun erro() = tela(painel(StatusKind.IDLE, listOf(rede), "10.0.0.2 não respondeu. O companion está aberto no PC?"))
    @Test fun conectando() = tela(painel(StatusKind.BUSY))
    @Test fun conectado() = tela(painel(StatusKind.CONNECTED))
    @Test fun movimento() = tela(painel(StatusKind.IDLE), secao = Section.MOTION)
    @Test fun controle_skin() = tela(painel(StatusKind.IDLE), secao = Section.CONTROLLER, aberto = "skin")
    @Test fun controle_layout() = tela(painel(StatusKind.IDLE), secao = Section.CONTROLLER, aberto = "layout")
    @Test fun wifi() = tela(painel(StatusKind.IDLE), aberto = "wifi")
    @Test fun bluetooth() = tela(painel(StatusKind.IDLE), aberto = "bt", bt = btSalvos("xbox"))
    @Test fun bluetooth_switch() = tela(painel(StatusKind.IDLE), aberto = "bt", bt = btSalvos("switch"))
    @Test fun bluetooth_novo() = tela(painel(StatusKind.IDLE), aberto = "bt", bt = BluetoothPanel(false, "", emptyList(), {}, {}, {}, "generic", {}, {}))
    @Test fun idioma() = tela(painel(StatusKind.IDLE), secao = Section.SETTINGS, aberto = "language")
    @Test fun conectado_oled() = tela(painel(StatusKind.CONNECTED), AppTheme.OLED)
    @Test fun controle() = tela(painel(StatusKind.CONNECTED), secao = Section.CONTROLLER)
    @Test fun ajustes() = tela(painel(StatusKind.CONNECTED), secao = Section.SETTINGS)
    @Test fun ajustes_sair() = tela(painel(StatusKind.CONNECTED), secao = Section.SETTINGS, aberto = "away")
}

class InicioEmPeCapturas : BaseInicio(Deitado.copy(orientation = ScreenOrientation.PORTRAIT, screenWidth = 1080, screenHeight = 2340)) {
    @Test fun atualizacao() = tela(painel(StatusKind.IDLE, listOf(cabo, rede, mudo)), novo = versaoNova)
    @Test fun atualizacao_sobre() = tela(painel(StatusKind.IDLE), secao = Section.SETTINGS, aberto = "about", novo = versaoNova)
    @Test fun guia_busca() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 1)
    @Test fun guia_cabo_linux() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 2)
    @Test fun guia_cabo_windows() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.WINDOWS, 2)
    @Test fun bluetooth() = tela(painel(StatusKind.IDLE), aberto = "bt", bt = btSalvos("playstation"))
    @Test fun guia_1() = guia()
    @Test fun guia_2() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX)
    @Test fun guia_3() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 1)
    @Test fun guia_4() = guia(io.github.pedropasinn.mobilepad.ui.GuideHost.LINUX, 1, listOf(cabo, rede))
    @Test fun pronto() = tela(painel(StatusKind.IDLE, listOf(cabo, rede, mudo)))
    @Test fun conectado() = tela(painel(StatusKind.CONNECTED), AppTheme.DARK)
    @Test fun ajustes() = tela(painel(StatusKind.IDLE), secao = Section.SETTINGS)
    @Test fun ajustes_sair() = tela(painel(StatusKind.IDLE), secao = Section.SETTINGS, aberto = "away")
    @Test fun controle() = tela(painel(StatusKind.IDLE), secao = Section.CONTROLLER)
    @Test fun wifi() = tela(painel(StatusKind.IDLE), aberto = "wifi")
    @Test fun vazio() = tela(painel(StatusKind.IDLE))
    @Test fun menu() = pausa(io.github.pedropasinn.mobilepad.ui.PausePage.MAIN)
}
