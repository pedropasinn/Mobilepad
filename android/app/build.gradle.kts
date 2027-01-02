import java.util.Properties
import org.jetbrains.kotlin.gradle.dsl.JvmTarget

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

// Screenshots of the controller rendered on the JVM (Paparazzi, no phone or emulator):
// ./gradlew -Pcapturas :app:recordPaparazziDebug writes them to app/src/capturas/imagens/.
// Off by default, so the normal build and CI do not download the renderer.
val capturas = providers.gradleProperty("capturas").isPresent
if (capturas) {
    apply(plugin = "app.cash.paparazzi")
    android.sourceSets.getByName("test").java.srcDir("src/capturas/java")
}

// Short hash of HEAD ("unknown" without git), for BuildConfig.GIT_COMMIT.
val gitCommit: String = runCatching {
    providers.exec {
        commandLine("git", "rev-parse", "--short", "HEAD")
        isIgnoreExitValue = true
    }.standardOutput.asText.get().trim()
}.getOrNull()?.takeIf { it.isNotEmpty() && it.all { c -> c.isLetterOrDigit() } } ?: "unknown"

android {
    namespace = "io.github.pedropasinn.mobilepad"
    compileSdk = 36

    defaultConfig {
        applicationId = "io.github.pedropasinn.mobilepad"
        minSdk = 28
        targetSdk = 36
        versionCode = 8
        // -PappVersion=9.9.9: a pretend version, to try the updater.
        versionName = (project.findProperty("appVersion") as String?) ?: "0.4.3"
        // Commit the app was built from, written by the Lab into done.json.
        buildConfigField("String", "GIT_COMMIT", "\"$gitCommit\"")
    }

    // Release signing: keystore.properties (local, never committed) or environment variables (CI).
    val keystoreFile = rootProject.file("keystore.properties")
    val keystore = Properties().apply { if (keystoreFile.exists()) keystoreFile.inputStream().use(::load) }
    fun secret(key: String, env: String): String? = keystore.getProperty(key) ?: System.getenv(env)
    val releaseStore = secret("storeFile", "MOBILEPAD_KEYSTORE")

    signingConfigs {
        if (releaseStore != null) {
            create("release") {
                storeFile = rootProject.file(releaseStore)
                storePassword = secret("storePassword", "MOBILEPAD_KEYSTORE_PASSWORD")
                keyAlias = secret("keyAlias", "MOBILEPAD_KEY_ALIAS")
                keyPassword = secret("keyPassword", "MOBILEPAD_KEY_PASSWORD")
            }
        }
    }

    buildTypes {
        // Installs next to the published app (different signature) instead of replacing it.
        debug {
            // -PdevSuffix=.tela -PdevLabel="Mobilepad Tela": a second debug build beside the first
            // (another machine's debug key cannot update an installed one).
            applicationIdSuffix = (project.findProperty("devSuffix") as String?) ?: ".dev"
            manifestPlaceholders["appLabel"] = (project.findProperty("devLabel") as String?) ?: "Mobilepad"
        }
        release {
            manifestPlaceholders["appLabel"] = "Mobilepad"
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            // Without a release key the APK is signed with the debug key: fine locally, not for publishing.
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }

    buildFeatures {
        compose = true
        aidl = true
        buildConfig = true
    }

    testOptions {
        // android.util.Log and friends return defaults in JVM unit tests
        unitTests.isReturnDefaultValues = true
        unitTests.isIncludeAndroidResources = true // for Robolectric
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

kotlin {
    compilerOptions {
        jvmTarget.set(JvmTarget.JVM_17)
    }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2025.06.01"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("androidx.activity:activity-compose:1.10.1")
    implementation("androidx.core:core-ktx:1.16.0")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.9.1")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.10.2")

    // Screen-off with elevated permissions (ADB/Shizuku)
    implementation("dev.rikka.shizuku:api:13.1.5")
    implementation("dev.rikka.shizuku:provider:13.1.5")
    implementation("org.lsposed.hiddenapibypass:hiddenapibypass:6.1")

    // QR scanner (fully open source, no Google Play Services)
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")

    testImplementation("junit:junit:4.13.2")
    testImplementation("org.jetbrains.kotlinx:kotlinx-coroutines-test:1.10.2")
    testImplementation("org.json:json:20240303")
    // Activities, handler and alarms of Android on the JVM (AwayLinkTest).
    testImplementation("org.robolectric:robolectric:4.16")
}
