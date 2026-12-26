package io.github.pedropasinn.mobilepad.update

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageInstaller
import android.util.Log
import androidx.core.content.ContextCompat
import io.github.pedropasinn.mobilepad.BuildConfig
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch
import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/** A published version: its APK and the SHA-256 GitHub gives for it. */
data class Release(val version: String, val url: String, val size: Long, val sha256: String) {
    fun encode(): String = JSONObject().put("version", version).put("url", url).put("size", size).put("sha256", sha256).toString()

    companion object {
        fun decode(text: String): Release? = runCatching {
            JSONObject(text).run { Release(getString("version"), getString("url"), getLong("size"), getString("sha256")) }
        }.getOrNull()

        /** GitHub's "latest release" answer; null without an APK that can be checked. */
        fun parse(json: String): Release? = try {
            val o = JSONObject(json)
            val assets = o.getJSONArray("assets")
            (0 until assets.length()).map(assets::getJSONObject).firstOrNull { it.getString("name").endsWith(".apk") }?.let {
                val digest = it.optString("digest")
                if (!digest.startsWith("sha256:")) null
                else Release(o.getString("tag_name").removePrefix("v"), it.getString("browser_download_url"), it.getLong("size"), digest.removePrefix("sha256:").lowercase())
            }
        } catch (_: JSONException) {
            null
        }

        /** "0.10.0" is newer than "0.9.1"; anything that is not numbers and dots is never newer. */
        fun isNewer(version: String, than: String): Boolean {
            fun parts(v: String): List<Int>? = v.split('.').map { it.toIntOrNull() ?: return null }
            val a = parts(version) ?: return false
            val b = parts(than) ?: return false
            for (i in 0 until maxOf(a.size, b.size)) {
                val d = a.getOrElse(i) { 0 } - b.getOrElse(i) { 0 }
                if (d != 0) return d > 0
            }
            return false
        }
    }
}

sealed interface UpdateState {
    /** Nothing newer, as far as is known. */
    data object None : UpdateState
    data class Available(val release: Release) : UpdateState
    data class Downloading(val release: Release, val percent: Int) : UpdateState
    /** Android is asking the player to confirm. */
    data class Installing(val release: Release) : UpdateState
    data class Failed(val release: Release) : UpdateState
}

/**
 * Tells when a newer version is on the project's GitHub releases and installs it at the player's request.
 * Looks only with the app open, at most every [EVERY_MS]. Android itself refuses an APK that is not signed
 * with the same key as this one; the checksum catches a broken download before that.
 */
class Updater(context: Context) {
    private val app = context.applicationContext
    private val prefs = app.getSharedPreferences("update", Context.MODE_PRIVATE)
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    /** Tests only (debug builds): another address to ask. Debug builds never ask GitHub: its APK is another app to them. */
    var feed: String? = if (BuildConfig.DEBUG) null else FEED

    private val _state = MutableStateFlow(known())
    val state: StateFlow<UpdateState> = _state

    /** Version the player chose not to be told about again. */
    private val _hidden = MutableStateFlow(prefs.getString("hidden", "") ?: "")
    val hidden: StateFlow<String> = _hidden

    fun hide(version: String) {
        prefs.edit().putString("hidden", version).apply()
        _hidden.value = version
    }

    private fun known(): UpdateState =
        Release.decode(prefs.getString("found", "") ?: "")?.takeIf { Release.isNewer(it.version, BuildConfig.VERSION_NAME) }
            ?.let { UpdateState.Available(it) } ?: UpdateState.None

    /** [now]: asked by the player, whatever the time of the last look. [onDone]: false when GitHub could not be reached. */
    fun check(now: Boolean = false, onDone: (reached: Boolean) -> Unit = {}) {
        val address = feed ?: return onDone(true)
        if (_state.value is UpdateState.Downloading || _state.value is UpdateState.Installing) return
        val since = System.currentTimeMillis() - prefs.getLong("checked", 0)
        if (!now && since in 0 until EVERY_MS) return
        scope.launch {
            val reached = try {
                val found = open(address).run { inputStream.use { it.readBytes().toString(Charsets.UTF_8) } }.let(Release::parse)
                prefs.edit().putLong("checked", System.currentTimeMillis()).putString("found", found?.encode() ?: "").apply()
                _state.value = known()
                true
            } catch (e: IOException) {
                Log.i(TAG, "not checked: ${e.message}")
                false
            }
            launch(Dispatchers.Main) { onDone(reached) }
        }
    }

    fun install() {
        val release = when (val s = _state.value) {
            is UpdateState.Available -> s.release
            is UpdateState.Failed -> s.release
            is UpdateState.Installing -> s.release // the confirmation was left behind
            else -> return
        }
        _state.value = UpdateState.Downloading(release, 0)
        scope.launch {
            val file = File(app.cacheDir, "update.apk")
            try {
                download(release, file)
                _state.value = UpdateState.Installing(release)
                hand(file)
            } catch (e: Exception) {
                Log.w(TAG, "update failed", e)
                _state.value = UpdateState.Failed(release)
            } finally {
                file.delete()
            }
        }
    }

    private fun open(address: String) = (URL(address).openConnection() as HttpURLConnection).apply {
        connectTimeout = 10_000
        readTimeout = 20_000
        setRequestProperty("User-Agent", "Mobilepad")
        if (responseCode != 200) throw IOException("HTTP $responseCode")
    }

    private fun download(release: Release, file: File) {
        val sum = MessageDigest.getInstance("SHA-256")
        var done = 0L
        open(release.url).inputStream.use { input ->
            file.outputStream().use { output ->
                val buffer = ByteArray(64 * 1024)
                while (true) {
                    val n = input.read(buffer)
                    if (n < 0) break
                    done += n
                    if (done > release.size) throw IOException("longer than announced")
                    sum.update(buffer, 0, n)
                    output.write(buffer, 0, n)
                    _state.value = UpdateState.Downloading(release, (100 * done / release.size).toInt())
                }
            }
        }
        val got = sum.digest().joinToString("") { "%02x".format(it) }
        if (got != release.sha256) throw IOException("checksum does not match")
    }

    private fun hand(file: File) {
        val installer = app.packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply { setAppPackageName(app.packageName) }
        val id = installer.createSession(params)
        installer.openSession(id).use { session ->
            session.openWrite("base", 0, file.length()).use { out ->
                file.inputStream().use { it.copyTo(out) }
                session.fsync(out)
            }
            val action = "${app.packageName}.UPDATE"
            ContextCompat.registerReceiver(app, answer, IntentFilter(action), ContextCompat.RECEIVER_NOT_EXPORTED)
            // Mutable: Android fills in the answer.
            session.commit(PendingIntent.getBroadcast(app, id, Intent(action).setPackage(app.packageName),
                PendingIntent.FLAG_UPDATE_CURRENT or if (android.os.Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0).intentSender)
        }
    }

    private val answer = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)
            Log.i(TAG, "installer: $status ${intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE).orEmpty()}")
            if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
                @Suppress("DEPRECATION")
                val confirm = intent.getParcelableExtra<Intent>(Intent.EXTRA_INTENT) ?: return
                app.startActivity(confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                return
            }
            runCatching { app.unregisterReceiver(this) }
            val release = (_state.value as? UpdateState.Installing)?.release ?: return
            // Success ends this process; saying no is not a failure.
            _state.value = if (status == PackageInstaller.STATUS_FAILURE_ABORTED) UpdateState.Available(release) else UpdateState.Failed(release)
        }
    }

    private companion object {
        const val TAG = "Updater"
        const val FEED = "https://api.github.com/repos/pedropasinn/Mobilepad/releases/latest"
        const val EVERY_MS = 12 * 60 * 60_000L
    }
}
