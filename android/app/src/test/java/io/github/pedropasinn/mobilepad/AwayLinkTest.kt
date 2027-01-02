package io.github.pedropasinn.mobilepad

import android.app.Activity
import android.app.AlarmManager
import android.content.Context
import android.os.Looper
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import java.util.concurrent.TimeUnit

/** Leaving the app, with Android's own activities, handler and alarms (simulated by Robolectric). */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34], application = MobilepadApp::class)
class AwayLinkTest {
    private val app get() = RuntimeEnvironment.getApplication() as MobilepadApp
    private var ended = 0
    private val links = object : MobilepadApp.Links {
        override var active = true
        override fun disconnect() { ended++; active = false }
    }

    @Before fun link() { app.links += links }

    private fun open() = Robolectric.buildActivity(Activity::class.java).create().start().resume()
    private fun pass(seconds: Long) = shadowOf(Looper.getMainLooper()).idleFor(seconds, TimeUnit.SECONDS)
    private val alarm get() = shadowOf(app.getSystemService(Context.ALARM_SERVICE) as AlarmManager).peekNextScheduledAlarm()

    @Test fun `left for the default five minutes, the link ends`() {
        val activity = open()
        pass(3600)
        assertEquals("playing for an hour", 0, ended)
        activity.pause().stop()
        assertNotNull("covers a sleeping phone", alarm)
        pass(299)
        assertEquals(0, ended)
        pass(1)
        assertEquals(1, ended)
        assertNull(alarm)
    }

    @Test fun `the time chosen in the settings counts`() {
        Prefs(app).awayLimit = AwayLimit.SEC_30
        val activity = open()
        activity.pause().stop()
        pass(29)
        assertEquals(0, ended)
        pass(1)
        assertEquals(1, ended)
    }

    @Test fun `back in time, nothing ends`() {
        val activity = open()
        activity.pause().stop()
        pass(200)
        activity.restart().start().resume()
        assertNull(alarm)
        pass(3600)
        assertEquals(0, ended)
    }

    @Test fun `another screen of the app, like the QR scanner, is still the app`() {
        val first = open()
        first.pause()
        val scanner = open()
        first.stop()
        pass(3600)
        assertEquals(0, ended)
        scanner.pause().stop()
        pass(300)
        assertEquals(1, ended)
    }

    @Test fun `a second activity does not save the link of the first`() {
        var other = 0
        app.links += object : MobilepadApp.Links {
            override val active = false
            override fun disconnect() { other++ }
        }
        open().pause().stop()
        pass(300)
        assertEquals(1, ended)
        assertEquals(1, other)
    }

    @Test fun `the service gone with a drop does not take the count with it`() {
        val service = Robolectric.buildService(LinkService::class.java).create().startCommand(0, 1)
        open().pause().stop()
        pass(60)
        service.destroy() // what Android did when the link dropped, refusing a new one from the background
        pass(240)
        assertEquals(1, ended)
    }

    @Test fun `the alarm alone ends the link`() {
        open().pause().stop()
        org.robolectric.shadows.ShadowSystemClock.advanceBy(6, TimeUnit.MINUTES)
        AwayAlarm().onReceive(app, android.content.Intent())
        assertEquals(1, ended)
    }
}
