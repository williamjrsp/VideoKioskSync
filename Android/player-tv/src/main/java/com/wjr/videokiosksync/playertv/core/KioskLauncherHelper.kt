package com.wjr.videokiosksync.playertv.core

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.provider.Settings

object KioskLauncherHelper {
    private const val KIOSK_ALIAS_SUFFIX = ".KioskHomeAlias"

    fun setKioskHomeEnabled(context: Context, enabled: Boolean) {
        try {
            val comp = ComponentName(context, context.packageName + KIOSK_ALIAS_SUFFIX)
            val newState = if (enabled) {
                PackageManager.COMPONENT_ENABLED_STATE_ENABLED
            } else {
                PackageManager.COMPONENT_ENABLED_STATE_DISABLED
            }
            context.packageManager.setComponentEnabledSetting(
                comp,
                newState,
                PackageManager.DONT_KILL_APP
            )
        } catch (_: Exception) {
        }
    }

    fun isDefaultLauncher(context: Context): Boolean {
        return try {
            val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
            val resolve = context.packageManager.resolveActivity(intent, PackageManager.MATCH_DEFAULT_ONLY)
            resolve?.activityInfo?.packageName == context.packageName
        } catch (_: Exception) {
            false
        }
    }

    fun openHomeSettings(context: Context) {
        val candidates = listOf(
            Intent(Settings.ACTION_HOME_SETTINGS),
            Intent(Settings.ACTION_SETTINGS)
        )
        for (intent in candidates) {
            try {
                intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                context.startActivity(intent)
                return
            } catch (_: Exception) {
            }
        }
    }

    fun launchAlternativeHome(context: Context): Boolean {
        return try {
            val query = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
            val matches = context.packageManager.queryIntentActivities(query, 0)
            val target = matches.firstOrNull { it.activityInfo.packageName != context.packageName }
            if (target != null) {
                val launch = Intent(Intent.ACTION_MAIN).apply {
                    addCategory(Intent.CATEGORY_HOME)
                    setClassName(target.activityInfo.packageName, target.activityInfo.name)
                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                }
                context.startActivity(launch)
                true
            } else {
                openHomeSettings(context)
                false
            }
        } catch (_: Exception) {
            openHomeSettings(context)
            false
        }
    }
}
