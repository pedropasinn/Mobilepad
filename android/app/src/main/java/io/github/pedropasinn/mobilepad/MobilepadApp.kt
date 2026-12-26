package io.github.pedropasinn.mobilepad

import android.app.Application
import android.content.Context
import android.content.res.Configuration
import io.github.pedropasinn.mobilepad.bt.BluetoothGamepad
import java.util.Locale

class MobilepadApp : Application() {
    override fun onCreate() {
        super.onCreate()
        instance = this
        applyLanguage(Prefs(this).language)
    }

    /** One HID registration per process: it outlives the activity while Bluetooth mode is on. */
    val bluetooth: BluetoothGamepad by lazy { BluetoothGamepad(this) }

    val updater by lazy { io.github.pedropasinn.mobilepad.update.Updater(this) }

    /** Ends every link the activity holds; null while there is no activity. */
    var disconnect: (() -> Unit)? = null

    /** The app was closed, left for long, or told to disconnect from its notification. */
    fun closeLinks() {
        disconnect?.invoke()
        // Without an activity only Bluetooth can still be up.
        Prefs(this).bluetoothEnabled = false
        bluetooth.stop()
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
        /** Set before any activity or service starts; null only in plain JVM unit tests. */
        var instance: MobilepadApp? = null
            private set

        /** Languages offered in the settings, named in their own language; "" = system. */
        val LANGUAGES = listOf("en" to "English", "it" to "Italiano", "pt-BR" to "Português (Brasil)", "zh-Hans" to "简体中文", "zh-Hant" to "繁體中文", "ja" to "日本語")
    }
}
