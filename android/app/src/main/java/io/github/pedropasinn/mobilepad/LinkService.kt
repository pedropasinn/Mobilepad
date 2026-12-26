package io.github.pedropasinn.mobilepad

import android.app.AlarmManager
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.widget.RemoteViews
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import io.github.pedropasinn.mobilepad.bt.BluetoothGamepad
import io.github.pedropasinn.mobilepad.net.ConnectionStatus

/**
 * On while the phone is a controller, by cable, Wi-Fi or Bluetooth: says so in the notifications, with
 * a way to disconnect, and keeps the link up for a moment away from the app (Android's HID Device
 * service also unregisters apps that leave the foreground, which would break pairing).
 *
 * The link ends with the app: at once when it is closed, after [AWAY_MS] when it is only left.
 */
class LinkService : Service() {
    private val main = Handler(Looper.getMainLooper())
    private val leave = Runnable { close("away for ${AWAY_MS / 60_000} min") }
    private var text = ""

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_DISCONNECT -> close("notification")
            ACTION_AWAY -> close("away, by alarm")
            else -> {
                running = this
                text = intent?.getStringExtra(EXTRA_TEXT).orEmpty()
                ServiceCompat.startForeground(
                    this, NOTIFICATION_ID, notification(),
                    if (Build.VERSION.SDK_INT >= 29) ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE else 0,
                )
            }
        }
        // Restarted by the system it would announce a controller that no longer exists.
        return START_NOT_STICKY
    }

    /** The app was swiped away from the recent ones. */
    override fun onTaskRemoved(rootIntent: Intent?) = close("app closed")

    override fun onDestroy() {
        setAway(false)
        if (running === this) running = null
        super.onDestroy()
    }

    private fun close(why: String) {
        Log.i(TAG, "disconnecting: $why")
        (application as MobilepadApp).closeLinks()
        stopSelf()
    }

    /** The handler is on time while the phone is awake, the alarm covers a phone asleep. */
    private fun setAway(away: Boolean) {
        main.removeCallbacks(leave)
        val alarms = getSystemService(AlarmManager::class.java)
        val alarm = command(ACTION_AWAY)
        alarms.cancel(alarm)
        if (!away) return
        main.postDelayed(leave, AWAY_MS)
        alarms.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + AWAY_MS, alarm)
    }

    private fun command(action: String) =
        PendingIntent.getService(this, 0, Intent(this, LinkService::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE)

    private fun notification(): android.app.Notification {
        val manager = getSystemService(NotificationManager::class.java)
        manager.deleteNotificationChannel("bluetooth") // before 26/12/2026
        manager.createNotificationChannel(NotificationChannel(CHANNEL, str(R.string.link_channel), NotificationManager.IMPORTANCE_LOW))
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        // Drawn by us: a standard action hides while the notification is folded, and phones ignore its colour.
        fun view(layout: Int) = RemoteViews(packageName, layout).apply {
            setTextViewText(R.id.text, text)
            setTextViewText(R.id.disconnect, str(R.string.play_disconnect))
            setOnClickPendingIntent(R.id.disconnect, command(ACTION_DISCONNECT))
        }
        return NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_pad)
            .setContentTitle("Mobilepad")
            .setContentText(text)
            .setOngoing(true)
            .setShowWhen(false)
            .setContentIntent(open)
            .setStyle(NotificationCompat.DecoratedCustomViewStyle())
            .setCustomContentView(view(R.layout.notice_small))
            .setCustomBigContentView(view(R.layout.notice_big))
            .build()
    }

    companion object {
        private const val TAG = "LinkService"
        private const val CHANNEL = "link"
        private const val NOTIFICATION_ID = 1
        private const val EXTRA_TEXT = "text"
        private const val ACTION_DISCONNECT = "disconnect"
        private const val ACTION_AWAY = "away"

        /** Long enough to answer a message and come back to the game. */
        const val AWAY_MS = 5 * 60_000L

        private var running: LinkService? = null

        /** Shows [text], or ends the service when null: nothing is connected. */
        fun show(context: Context, text: String?) {
            val service = running
            when {
                text == null -> context.stopService(Intent(context, LinkService::class.java))
                service == null -> runCatching {
                    ContextCompat.startForegroundService(context, Intent(context, LinkService::class.java).putExtra(EXTRA_TEXT, text))
                }.onFailure { Log.w(TAG, "not allowed to start", it) }
                service.text != text -> {
                    service.text = text
                    refresh()
                }
            }
        }

        /** Posts it again: Android dropped it while notifications were not allowed. */
        fun refresh() {
            running?.let { it.getSystemService(NotificationManager::class.java).notify(NOTIFICATION_ID, it.notification()) }
        }

        /** The app left the screen, or came back to it. */
        fun away(away: Boolean) { running?.setAway(away) }

        /** Is the phone a controller, or about to be one again? A first attempt does not count yet. */
        internal fun isUp(link: ConnectionStatus, bluetooth: BluetoothGamepad.State): Boolean =
            link is ConnectionStatus.Connected || (link is ConnectionStatus.Connecting && link.attempt > 0) ||
                bluetooth is BluetoothGamepad.State.Registering || bluetooth is BluetoothGamepad.State.Ready ||
                bluetooth is BluetoothGamepad.State.Connecting || bluetooth is BluetoothGamepad.State.Connected
    }
}
