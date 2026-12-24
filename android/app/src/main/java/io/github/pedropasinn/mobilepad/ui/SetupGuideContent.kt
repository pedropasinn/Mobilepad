package io.github.pedropasinn.mobilepad.ui

import androidx.annotation.StringRes
import io.github.pedropasinn.mobilepad.R

/**
 * What the setup guide says for each place to play: plain data, no UI. The facts follow the
 * project README (Features, Getting started) and pc-companion/README.md.
 */

/** Where the companion, the sysmodule and the app are downloaded. */
const val RELEASES_URL = "https://github.com/pedropasinn/Mobilepad/releases"

/** The address as shown on screen, short enough to type on the computer. */
const val RELEASES_SHOWN = "github.com/pedropasinn/Mobilepad/releases"

/** The three links; [card] is the key of its entry on the Connect page. */
enum class GuideLink(val card: String) { USB("usb"), WIFI("wifi"), BLUETOOTH("bt") }

/** Where the user wants to play. */
enum class GuideHost(@StringRes val label: Int) {
    WINDOWS(R.string.setup_host_windows),
    LINUX(R.string.setup_host_linux),
    MAC(R.string.setup_host_mac),
    ANDROID_TV(R.string.setup_host_android),
    SWITCH(R.string.setup_host_switch),
}

/**
 * One instruction. [args]: texts put into the placeholders of [text], so the names of the app's
 * buttons are always the ones on screen. [download]: the releases address is shown under it.
 */
data class GuideStep(@StringRes val text: Int, val args: List<Int> = emptyList(), val download: Boolean = false)

/**
 * One way of connecting. The last step of a Bluetooth way comes with the Bluetooth buttons; the
 * others end at the Connect page. [note]: what the other device makes of the phone.
 */
data class GuideRoute(@StringRes val title: Int, val link: GuideLink, val steps: List<GuideStep>, @StringRes val note: Int? = null)

/** [companion]: the computer can run it; that way comes first and has scenes of its own. */
data class GuidePlan(val host: GuideHost, val companion: Boolean, val routes: List<GuideRoute>)

private fun bluetooth(@StringRes note: Int) =
    GuideRoute(R.string.setup_route_bt_free, GuideLink.BLUETOOTH, listOf(GuideStep(R.string.setup_bt_pair)), note)

/** [switchAccepts]: this phone can present itself as a gamepad to a Switch ([BluetoothPanel.switchAccepts]); else Wi-Fi comes first. */
fun guidePlan(host: GuideHost, switchAccepts: Boolean = true): GuidePlan = when (host) {
    GuideHost.WINDOWS, GuideHost.LINUX -> GuidePlan(host, companion = true, listOf(bluetooth(R.string.setup_note_generic)))
    GuideHost.MAC -> GuidePlan(host, companion = false, listOf(bluetooth(R.string.setup_note_mac)))
    GuideHost.ANDROID_TV -> GuidePlan(host, companion = false, listOf(bluetooth(R.string.setup_note_android)))
    GuideHost.SWITCH -> {
        val wifi = GuideRoute(
            R.string.setup_route_switch_wifi, GuideLink.WIFI,
            listOf(
                GuideStep(R.string.setup_switch_sysmodule, download = true),
                GuideStep(R.string.setup_switch_wifi, listOf(R.string.search)),
            ),
        )
        val pair = GuideStep(R.string.bt_switch_hint)
        val bluetooth = if (switchAccepts) GuideRoute(
            R.string.setup_route_switch_bt, GuideLink.BLUETOOTH,
            listOf(GuideStep(R.string.setup_switch_shizuku, listOf(R.string.nav_settings_short, R.string.grant)), pair),
        ) else GuideRoute(R.string.setup_route_switch_old, GuideLink.BLUETOOTH, listOf(pair), R.string.bt_switch_blocked)
        GuidePlan(host, companion = false, if (switchAccepts) listOf(bluetooth, wifi) else listOf(wifi, bluetooth))
    }
}
