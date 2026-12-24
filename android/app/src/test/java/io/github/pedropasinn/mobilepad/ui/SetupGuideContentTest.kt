package io.github.pedropasinn.mobilepad.ui

import io.github.pedropasinn.mobilepad.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SetupGuideContentTest {
    @Test
    fun everyHostHasRoutesWithSteps() {
        for (host in GuideHost.entries) {
            val plan = guidePlan(host)
            assertEquals(host, plan.host)
            assertTrue("$host has no route", plan.routes.isNotEmpty())
            assertTrue("$host: route without steps", plan.routes.all { it.steps.isNotEmpty() })
        }
    }

    @Test
    fun onlyWindowsAndLinuxHaveACompanionAndBluetoothIsTheirAlternative() {
        assertEquals(listOf(GuideHost.WINDOWS, GuideHost.LINUX), GuideHost.entries.filter { guidePlan(it).companion })
        for (host in listOf(GuideHost.WINDOWS, GuideHost.LINUX)) {
            assertEquals(GuideLink.BLUETOOTH, guidePlan(host).routes.single().link)
        }
    }

    @Test
    fun macAndAndroidAreBluetoothOnlyWithNothingToInstall() {
        for (host in listOf(GuideHost.MAC, GuideHost.ANDROID_TV)) {
            val plan = guidePlan(host)
            assertFalse(plan.companion)
            val route = plan.routes.single()
            assertEquals(GuideLink.BLUETOOTH, route.link)
            assertTrue(route.steps.none { it.download })
        }
    }

    @Test
    fun switchOffersBluetoothAndTheSysmoduleOverWifi() {
        val (bluetooth, wifi) = guidePlan(GuideHost.SWITCH).routes
        assertEquals(GuideLink.BLUETOOTH, bluetooth.link)
        // The console refuses the phone without Shizuku: it comes before pairing.
        assertEquals(listOf(R.string.setup_switch_shizuku, R.string.bt_switch_hint), bluetooth.steps.map { it.text })
        assertEquals(GuideLink.WIFI, wifi.link)
        assertTrue(wifi.steps.first().download)
    }

    @Test
    fun whenThePhoneCannotSayItIsAGamepadTheSwitchGoesByWifiFirst() {
        val (wifi, bluetooth) = guidePlan(GuideHost.SWITCH, switchAccepts = false).routes
        assertEquals(GuideLink.WIFI, wifi.link)
        assertEquals(R.string.bt_switch_blocked, bluetooth.note)
        assertEquals(listOf(R.string.bt_switch_hint), bluetooth.steps.map { it.text })
    }

    @Test
    fun linksPointAtTheEntriesOfTheConnectPage() {
        assertEquals(listOf("usb", "wifi", "bt"), GuideLink.entries.map { it.card })
        assertTrue(RELEASES_URL.endsWith(RELEASES_SHOWN))
    }
}
