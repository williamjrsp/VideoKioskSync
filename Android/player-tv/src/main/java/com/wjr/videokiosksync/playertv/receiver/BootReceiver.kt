package com.wjr.videokiosksync.playertv.receiver

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.SystemClock
import android.util.Log
import com.wjr.videokiosksync.playertv.MainActivity
import com.wjr.videokiosksync.playertv.data.PlayerConfig

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        val action = intent?.action ?: return
        if (action == Intent.ACTION_BOOT_COMPLETED || action == "android.intent.action.QUICKBOOT_POWERON") {
            val uptimeSec = SystemClock.elapsedRealtime() / 1000L
            val config = PlayerConfig.fromContext(context)
            Log.i("VksBoot", "Broadcast $action recebido com uptime=${uptimeSec}s (startupMode=${config.startupMode})")
            if (config.startupMode.equals("Kiosk", ignoreCase = true)) {
                val launch = Intent(context, MainActivity::class.java).apply {
                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)
                }
                context.startActivity(launch)
            }
        }
    }
}
