package io.github.pedropasinn.mobilepad

import android.app.Activity
import android.app.AlarmManager
import android.app.Application
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.res.Configuration
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import io.github.pedropasinn.mobilepad.bt.BluetoothGamepad
import io.github.pedropasinn.mobilepad.net.ConnectionStatus
import java.util.Locale

class MobilepadApp : Application() {
    override fun onCreate() {
        super.onCreate()
        instance = this
        applyLanguage(Prefs(this).language)
        registerActivityLifecycleCallbacks(Presence())
    }

    /** One HID registration per process: it outlives the activity while Bluetooth mode is on. */
    val bluetooth: BluetoothGamepad by lazy { BluetoothGamepad(this) }

    val updater by lazy { io.github.pedropasinn.mobilepad.update.Updater(this) }

    /** The links an activity holds, from when it is created until it is destroyed. */
    interface Links {
        /** Up, coming back or being tried. */
        val active: Boolean
        fun disconnect()
    }

    /** Usually one. Two when the app is opened again right after closing, or by the cable over another screen. */
    val links = mutableSetOf<Links>()

    /** On screen or not, whatever the activity: the QR scanner is still the app. */
    private inner class Presence : ActivityLifecycleCallbacks {
        private var started = 0

        override fun onActivityStarted(activity: Activity) {
            started++
            away.back()
        }

        override fun onActivityStopped(activity: Activity) {
            started--
            // A new one starts before the old one stops; one rebuilt for a new setting stops first.
            if (started == 0 && !activity.isChangingConfigurations) away.left()
        }

        override fun onActivityCreated(activity: Activity, state: Bundle?) = Unit
        override fun onActivityResumed(activity: Activity) = Unit
        override fun onActivityPaused(activity: Activity) = Unit
        override fun onActivitySaveInstanceState(activity: Activity, state: Bundle) = Unit
        override fun onActivityDestroyed(activity: Activity) = Unit
    }

    private val main = Handler(Looper.getMainLooper())
    private val awayCheck = Runnable { away.check() }

    /** Counts from when the app leaves the screen; see [AwayTimer]. */
    val away by lazy {
        AwayTimer(
            now = SystemClock::elapsedRealtime,
            limitMs = { Prefs(this).awayLimit.ms },
            schedule = ::scheduleAwayCheck,
            isLinked = { links.any { it.active } || LinkService.isUp(ConnectionStatus.Idle, bluetooth.state.value) },
            close = {
                Log.i("MobilepadApp", "disconnecting: away for ${Prefs(this).awayLimit}")
                closeLinks()
            },
        )
    }

    /**
     * The handler's clock stops while the phone sleeps, so it looks often and the real time decides; the
     * alarm covers a phone that never wakes up. Android may deliver the alarm some minutes late.
     */
    private fun scheduleAwayCheck(inMs: Long?) {
        main.removeCallbacks(awayCheck)
        val alarms = getSystemService(AlarmManager::class.java)
        val alarm = PendingIntent.getBroadcast(this, 0, Intent(this, AwayAlarm::class.java), PendingIntent.FLAG_IMMUTABLE)
        if (inMs == null) return alarms.cancel(alarm)
        main.postDelayed(awayCheck, minOf(inMs, AWAY_LOOK_MS))
        alarms.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + inMs, alarm)
    }

    /** The app was closed, left for long, or told to disconnect from its notification. */
    fun closeLinks() {
        links.toList().forEach { it.disconnect() }
        // Without an activity only Bluetooth can still be up.
        Prefs(this).bluetoothEnabled = false
        bluetooth.stop()
        LinkService.show(this, null)
    }

    /** Texts come from here: the app itself (system language) or a copy set to the chosen language. */
    var localized: Context = this
        private set

    /** [tag]: "" for the system language, otherwise a BCP 47 tag such as "it" or "zh-Hant". */
    fun applyLanguage(tag: String) {
        localized = if (tag.isEmpty()) this else createConfigurationContext(
            Configuration(resources.configuration).apply { setLocale(Locale.forLanguageTag(tag)) },
        )
    }

    companion object {
        private const val AWAY_LOOK_MS = 15_000L

        /** Set before any activity or service starts; null only in plain JVM unit tests. */
        var instance: MobilepadApp? = null
            private set

        /** Languages offered in the settings, named in their own language; "" = system. */
        val LANGUAGES = listOf("en" to "English", "it" to "Italiano", "pt-BR" to "Português (Brasil)", "zh-Hans" to "简体中文", "zh-Hant" to "繁體中文", "ja" to "日本語")
    }
}

/** The alarm of [MobilepadApp.away]. */
class AwayAlarm : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) = (context.applicationContext as MobilepadApp).away.check()
}
