package com.wjr.videokiosksync.playertv.core

import android.Manifest
import android.app.UiModeManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.PowerManager
import android.provider.Settings
import androidx.core.content.ContextCompat

enum class PermissionItemId {
    STORAGE,
    BATTERY_OPTIMIZATION,
    UNKNOWN_SOURCES,
    OVERLAY,
    DEFAULT_LAUNCHER
}

data class PermissionStatus(
    val id: PermissionItemId,
    val title: String,
    val description: String,
    val granted: Boolean,
    val requiredForKiosk: Boolean = false
)

object PermissionHelper {
    fun evaluatePermissions(
        hasStorage: Boolean,
        ignoringBattery: Boolean,
        canInstallPackages: Boolean,
        canDrawOverlays: Boolean,
        isDefaultLauncher: Boolean,
        isKioskMode: Boolean,
        isTv: Boolean = false
    ): List<PermissionStatus> = buildList {
        add(
            PermissionStatus(
                id = PermissionItemId.STORAGE,
                title = "Acesso a arquivos",
                description = "Permite usar Downloads/VKS Player e pendrive USB.",
                granted = hasStorage
            )
        )
        if (!isTv) {
            add(
                PermissionStatus(
                    id = PermissionItemId.BATTERY_OPTIMIZATION,
                    title = "Ignorar otimização de bateria",
                    description = "Mantém o servidor HTTPS/UDP ativo em segundo plano.",
                    granted = ignoringBattery
                )
            )
        }
        add(
            PermissionStatus(
                id = PermissionItemId.UNKNOWN_SOURCES,
                title = "Instalar apps desconhecidos",
                description = "Necessário para aplicar atualizações OTA do APK.",
                granted = canInstallPackages
            )
        )
        add(
            PermissionStatus(
                id = PermissionItemId.OVERLAY,
                title = "Exibir sobre outros apps",
                description = "Ajuda a reabrir o player no boot em TV Boxes restritivas.",
                granted = canDrawOverlays
            )
        )
        add(
            PermissionStatus(
                id = PermissionItemId.DEFAULT_LAUNCHER,
                title = "Launcher padrão (Modo Kiosk)",
                description = if (isKioskMode) {
                    "Recomendado para o modo Kiosk iniciar direto no VKS Player."
                } else {
                    "Opcional — ative o modo Kiosk para usar como tela inicial."
                },
                granted = isDefaultLauncher,
                requiredForKiosk = isKioskMode
            )
        )
    }

    fun pendingCount(items: List<PermissionStatus>, isKioskMode: Boolean): Int {
        return items.count { item ->
            !item.granted && (item.id != PermissionItemId.DEFAULT_LAUNCHER || isKioskMode)
        }
    }

    fun checkAll(context: Context, isKioskMode: Boolean): List<PermissionStatus> {
        val publicWritable = com.wjr.videokiosksync.playertv.data.PlayerConfig.isDirWritable(
            com.wjr.videokiosksync.playertv.data.PlayerConfig.publicDownloadsMediaDir()
        )
        val hasAllFilesScreen = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            Intent(
                Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION,
                Uri.parse("package:${context.packageName}")
            ).resolveActivity(context.packageManager) != null ||
                Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION).resolveActivity(context.packageManager) != null
        } else {
            true
        }
        val hasStorage = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            Environment.isExternalStorageManager() || publicWritable || !hasAllFilesScreen
        } else {
            ContextCompat.checkSelfPermission(
                context,
                Manifest.permission.WRITE_EXTERNAL_STORAGE
            ) == PackageManager.PERMISSION_GRANTED || publicWritable
        }

        val pm = context.getSystemService(Context.POWER_SERVICE) as? PowerManager
        val ignoringBattery = pm?.isIgnoringBatteryOptimizations(context.packageName) ?: true

        val canInstall = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            context.packageManager.canRequestPackageInstalls()
        } else {
            true
        }

        val canOverlay = Settings.canDrawOverlays(context)
        val isLauncher = KioskLauncherHelper.isDefaultLauncher(context)
        val uiMode = context.getSystemService(Context.UI_MODE_SERVICE) as? UiModeManager
        val isTv = uiMode?.currentModeType == Configuration.UI_MODE_TYPE_TELEVISION

        return evaluatePermissions(
            hasStorage = hasStorage,
            ignoringBattery = ignoringBattery,
            canInstallPackages = canInstall,
            canDrawOverlays = canOverlay,
            isDefaultLauncher = isLauncher,
            isKioskMode = isKioskMode,
            isTv = isTv
        )
    }

    fun openPermissionSettings(context: Context, id: PermissionItemId) {
        val pkgUri = Uri.parse("package:${context.packageName}")
        val candidates = when (id) {
            PermissionItemId.STORAGE -> {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                    listOf(
                        Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, pkgUri),
                        Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION),
                        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, pkgUri)
                    )
                } else {
                    listOf(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, pkgUri))
                }
            }
            PermissionItemId.BATTERY_OPTIMIZATION -> listOf(
                Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, pkgUri),
                Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)
            )
            PermissionItemId.UNKNOWN_SOURCES -> {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                    listOf(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, pkgUri))
                } else {
                    listOf(Intent(Settings.ACTION_SECURITY_SETTINGS))
                }
            }
            PermissionItemId.OVERLAY -> listOf(
                Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, pkgUri),
                Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, pkgUri)
            )
            PermissionItemId.DEFAULT_LAUNCHER -> {
                KioskLauncherHelper.setKioskHomeEnabled(context, true)
                listOf(
                    Intent(Settings.ACTION_HOME_SETTINGS),
                    Intent(Settings.ACTION_SETTINGS)
                )
            }
        }

        for (intent in candidates) {
            try {
                if (intent.resolveActivity(context.packageManager) == null) continue
                intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                context.startActivity(intent)
                return
            } catch (_: Exception) {
            }
        }
        try {
            val fallback = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, pkgUri)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            context.startActivity(fallback)
        } catch (_: Exception) {
        }
    }
}
