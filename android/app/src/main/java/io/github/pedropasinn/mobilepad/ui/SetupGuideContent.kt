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
enum class GuideHost(@StringRes val label: Int, @StringRes val caption: Int) {
    WINDOWS(R.string.setup_host_windows, R.string.setup_links_pc),
    LINUX(R.string.setup_host_linux, R.string.setup_links_pc),
    MAC(R.string.setup_host_mac, R.string.setup_links_bt),
    ANDROID_TV(R.string.setup_host_android, R.string.setup_links_bt),
    SWITCH(R.string.setup_host_switch, R.string.setup_links_switch),
}

enum class GuideTag { NONE, RECOMMENDED, ALTERNATIVE }

/**
 * One instruction. [args]: texts put into the placeholders of [text], so the names of the app's
 * buttons are always the ones on screen. [download]: the releases address is shown under it.
 * [link]: a variant of the previous step for that link (cable or Wi-Fi), drawn with its icon
 * instead of a number.
 */
data class GuideStep(
    @StringRes val text: Int,
    val args: List<Int> = emptyList(),
    val download: Boolean = false,
    val link: GuideLink? = null,
)

/** One way of connecting: its steps and the Connect entries it ends at. */
data class GuideRoute(
    @StringRes val title: Int,
    val tag: GuideTag,
    /** Something has to be installed on the other device (companion or sysmodule). */
    val hostSoftware: Boolean,
    val steps: List<GuideStep>,
    val links: List<GuideLink>,
    @StringRes val note: Int? = null,
)

data class GuidePlan(val host: GuideHost, val routes: List<GuideRoute>)

/** Bluetooth with the generic profile: the same three steps on every host. */
private fun bluetoothSteps() = listOf(
    GuideStep(R.string.setup_bt_start, listOf(R.string.bt_generic, R.string.bt_enable, R.string.bt_visible)),
    GuideStep(R.string.setup_bt_pair),
    GuideStep(R.string.setup_bt_again),
)

private fun companionRoute(host: GuideHost): GuideRoute {
    val linux = host == GuideHost.LINUX
    return GuideRoute(
        title = R.string.setup_route_companion,
        tag = GuideTag.RECOMMENDED,
        hostSoftware = true,
        steps = listOf(
            GuideStep(R.string.setup_pc_download, download = true),
            GuideStep(if (linux) R.string.setup_linux_prepare else R.string.setup_win_prepare),
            GuideStep(if (linux) R.string.setup_linux_open else R.string.setup_win_open),
            GuideStep(R.string.setup_pc_connect),
            GuideStep(R.string.setup_pc_usb, listOf(R.string.usb_connect), link = GuideLink.USB),
            GuideStep(R.string.setup_pc_wifi, listOf(R.string.search, R.string.scan_qr), link = GuideLink.WIFI),
        ),
        links = listOf(GuideLink.USB, GuideLink.WIFI),
        note = R.string.setup_note_xbox,
    )
}

fun guidePlan(host: GuideHost): GuidePlan = GuidePlan(
    host,
    when (host) {
        GuideHost.WINDOWS, GuideHost.LINUX -> listOf(
            companionRoute(host),
            GuideRoute(
                R.string.setup_route_bt_free, GuideTag.ALTERNATIVE, hostSoftware = false,
                steps = bluetoothSteps(), links = listOf(GuideLink.BLUETOOTH), note = R.string.setup_note_generic,
            ),
        )
        GuideHost.MAC -> listOf(
            GuideRoute(
                R.string.setup_route_bt_free, GuideTag.NONE, hostSoftware = false,
                steps = bluetoothSteps(), links = listOf(GuideLink.BLUETOOTH), note = R.string.setup_note_mac,
            ),
        )
        GuideHost.ANDROID_TV -> listOf(
            GuideRoute(
                R.string.setup_route_bt_free, GuideTag.NONE, hostSoftware = false,
                steps = bluetoothSteps(), links = listOf(GuideLink.BLUETOOTH), note = R.string.setup_note_android,
            ),
        )
        GuideHost.SWITCH -> listOf(
            GuideRoute(
                R.string.setup_route_switch_bt, GuideTag.NONE, hostSoftware = false,
                steps = listOf(
                    GuideStep(R.string.setup_switch_shizuku, listOf(R.string.nav_settings_short, R.string.grant)),
                    GuideStep(R.string.setup_switch_bt_start, listOf(R.string.bt_enable)),
                    GuideStep(R.string.bt_switch_hint),
                ),
                links = listOf(GuideLink.BLUETOOTH),
            ),
            GuideRoute(
                R.string.setup_route_switch_wifi, GuideTag.NONE, hostSoftware = true,
                steps = listOf(
                    GuideStep(R.string.setup_switch_sysmodule, download = true),
                    GuideStep(R.string.setup_switch_wifi, listOf(R.string.search)),
                ),
                links = listOf(GuideLink.WIFI),
            ),
        )
    },
)
