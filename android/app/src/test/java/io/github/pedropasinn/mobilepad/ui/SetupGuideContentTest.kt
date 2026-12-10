package io.github.pedropasinn.mobilepad.ui

import io.github.pedropasinn.mobilepad.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SetupGuideContentTest {
    @Test
    fun everyHostHasRoutesWithStepsAndAWayOut() {
        for (host in GuideHost.entries) {
            val plan = guidePlan(host)
            assertEquals(host, plan.host)
            assertTrue("$host has no route", plan.routes.isNotEmpty())
            for (route in plan.routes) {
                assertTrue("$host: route without steps", route.steps.isNotEmpty())
                assertTrue("$host: route that opens nothing", route.links.isNotEmpty())
                // A step for one link only belongs to a route that ends at that link.
                for (step in route.steps) step.link?.let { assertTrue("$host: stray $it step", it in route.links) }
            }
        }
    }

    @Test
    fun computersGetTheCompanionFirstAndBluetoothAsTheAlternative() {
        for (host in listOf(GuideHost.WINDOWS, GuideHost.LINUX)) {
            val (companion, bluetooth) = guidePlan(host).routes
            assertEquals(GuideTag.RECOMMENDED, companion.tag)
            assertTrue(companion.hostSoftware)
            assertEquals(listOf(GuideLink.USB, GuideLink.WIFI), companion.links)
            assertTrue("the download address comes first", companion.steps.first().download)
            assertEquals(GuideTag.ALTERNATIVE, bluetooth.tag)
            assertFalse(bluetooth.hostSoftware)
            assertEquals(listOf(GuideLink.BLUETOOTH), bluetooth.links)
        }
    }

    @Test
    fun linuxMentionsTheUdevRuleAndWindowsDoesNot() {
        fun texts(host: GuideHost) = guidePlan(host).routes.first().steps.map { it.text }
        assertTrue(R.string.setup_linux_prepare in texts(GuideHost.LINUX))
        assertFalse(R.string.setup_linux_prepare in texts(GuideHost.WINDOWS))
        assertTrue(R.string.setup_win_prepare in texts(GuideHost.WINDOWS))
    }

    @Test
    fun macAndAndroidAreBluetoothOnlyWithNothingToInstall() {
        for (host in listOf(GuideHost.MAC, GuideHost.ANDROID_TV)) {
            val route = guidePlan(host).routes.single()
            assertEquals(listOf(GuideLink.BLUETOOTH), route.links)
            assertFalse(route.hostSoftware)
            assertTrue(route.steps.none { it.download })
        }
    }

    @Test
    fun switchOffersBluetoothAndTheSysmoduleOverWifi() {
        val (bluetooth, wifi) = guidePlan(GuideHost.SWITCH).routes
        assertEquals(listOf(GuideLink.BLUETOOTH), bluetooth.links)
        assertEquals(R.string.setup_switch_shizuku, bluetooth.steps.first().text)
        assertEquals(listOf(GuideLink.WIFI), wifi.links)
        assertTrue(wifi.hostSoftware)
        assertTrue(wifi.steps.first().download)
    }

    @Test
    fun linksPointAtTheEntriesOfTheConnectPage() {
        assertEquals(listOf("usb", "wifi", "bt"), GuideLink.entries.map { it.card })
        assertTrue(RELEASES_URL.endsWith(RELEASES_SHOWN))
    }
}
