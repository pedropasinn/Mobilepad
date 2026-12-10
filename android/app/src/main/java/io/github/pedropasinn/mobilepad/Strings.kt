package io.github.pedropasinn.mobilepad

import androidx.annotation.StringRes

/**
 * Text in the system language (values/ is English, the fallback; also it, zh-Hans, zh-Hant, ja).
 * Works outside the UI too, through the application context.
 */
fun str(@StringRes id: Int, vararg args: Any): String =
    // shortcut: plain JVM unit tests have no Android resources, so they get a placeholder.
    MobilepadApp.instance?.localized?.getString(id, *args) ?: previewResources?.getString(id, *args) ?: "#$id"

/** Resources for renderings without the app (the screenshots in app/src/capturas); null in the app. */
@Volatile var previewResources: android.content.res.Resources? = null
