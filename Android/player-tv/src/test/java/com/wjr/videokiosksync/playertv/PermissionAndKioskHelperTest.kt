package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.PermissionHelper
import com.wjr.videokiosksync.playertv.core.PermissionItemId
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PermissionAndKioskHelperTest {
    @Test
    fun evaluatesPendingCountsForNormalAndKioskModes() {
        val normal = PermissionHelper.evaluatePermissions(
            hasStorage = true,
            ignoringBattery = true,
            canInstallPackages = true,
            canDrawOverlays = true,
            isDefaultLauncher = false,
            isKioskMode = false
        )
        assertEquals(5, normal.size)
        assertEquals(0, PermissionHelper.pendingCount(normal, isKioskMode = false))
        assertFalse(normal.first { it.id == PermissionItemId.DEFAULT_LAUNCHER }.requiredForKiosk)

        val kiosk = PermissionHelper.evaluatePermissions(
            hasStorage = false,
            ignoringBattery = true,
            canInstallPackages = true,
            canDrawOverlays = true,
            isDefaultLauncher = false,
            isKioskMode = true
        )
        assertEquals(2, PermissionHelper.pendingCount(kiosk, isKioskMode = true))
        assertTrue(kiosk.first { it.id == PermissionItemId.DEFAULT_LAUNCHER }.requiredForKiosk)

        val tv = PermissionHelper.evaluatePermissions(
            hasStorage = true,
            ignoringBattery = false,
            canInstallPackages = true,
            canDrawOverlays = true,
            isDefaultLauncher = false,
            isKioskMode = false,
            isTv = true
        )
        assertEquals(4, tv.size)
        assertFalse(tv.any { it.id == PermissionItemId.BATTERY_OPTIMIZATION })
        assertEquals(0, PermissionHelper.pendingCount(tv, isKioskMode = false))
    }
}
