plugins {
    id("com.android.application") version "8.11.1" apply false
    id("org.jetbrains.kotlin.android") version "2.2.0" apply false
    id("org.jetbrains.kotlin.plugin.compose") version "2.2.0" apply false
    // Screenshots of the controller (app/src/capturas), only with -Pcapturas: see app/build.gradle.kts.
    id("app.cash.paparazzi") version "2.0.0-alpha02" apply false
}
