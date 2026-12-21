package com.wjr.videokiosksync.client.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.wjr.videokiosksync.client.ui.theme.VksTheme

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ConnectionStatusBar(
    isConnected: Boolean,
    isPaired: Boolean,
    isObserverMode: Boolean,
    connectionLabel: String,
    onRequestDisconnect: () -> Unit,
    onRequestUnpair: () -> Unit
) {
    val colors = VksTheme.colors
    val badgeBg = when {
        isConnected && !isObserverMode -> colors.successTint
        isConnected && isObserverMode -> colors.warningTint
        else -> colors.dangerTint
    }
    val badgeFg = when {
        isConnected && !isObserverMode -> colors.success
        isConnected && isObserverMode -> colors.warning
        else -> colors.danger
    }

    Surface(
        color = colors.panel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        FlowRow(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 12.dp, vertical = 10.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Surface(
                color = badgeBg,
                shape = RoundedCornerShape(16.dp),
                border = BorderStroke(1.dp, badgeFg.copy(alpha = 0.35f))
            ) {
                Row(
                    modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(8.dp)
                            .clip(CircleShape)
                            .background(badgeFg)
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(
                        text = connectionLabel,
                        color = badgeFg,
                        fontWeight = FontWeight.SemiBold,
                        fontSize = 12.5.sp
                    )
                }
            }

            if (isConnected || isPaired) {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (isConnected && !isObserverMode) {
                        OutlinedButton(
                            onClick = onRequestDisconnect,
                            border = BorderStroke(1.dp, colors.neutralBorder),
                            colors = ButtonDefaults.outlinedButtonColors(
                                containerColor = colors.neutral,
                                contentColor = colors.text
                            ),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                        ) {
                            Text("Desconectar", fontSize = 12.sp, fontWeight = FontWeight.Medium)
                        }
                    }

                    Button(
                        onClick = onRequestUnpair,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = colors.dangerButton,
                            contentColor = Color.White
                        ),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                    ) {
                        Text("Desparear", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun OfflineBanner(
    message: String,
    onReconnect: () -> Unit,
    onSearch: () -> Unit,
    onNewPin: () -> Unit
) {
    val colors = VksTheme.colors
    Surface(
        color = colors.offlineBannerBg,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.offlineBannerBorder),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.Warning,
                    contentDescription = null,
                    tint = colors.offlineBannerFg,
                    modifier = Modifier.size(18.dp)
                )
                Text(
                    text = message,
                    color = colors.offlineBannerFg,
                    fontSize = 12.5.sp,
                    fontWeight = FontWeight.Medium
                )
            }
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Button(
                    onClick = onReconnect,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.dangerButton,
                        contentColor = Color.White
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text("Reconectar", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
                OutlinedButton(
                    onClick = onSearch,
                    border = BorderStroke(1.dp, colors.offlineBannerBorder),
                    colors = ButtonDefaults.outlinedButtonColors(contentColor = colors.offlineBannerFg),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text("Buscar", fontSize = 12.sp, fontWeight = FontWeight.Medium)
                }
                OutlinedButton(
                    onClick = onNewPin,
                    border = BorderStroke(1.dp, colors.offlineBannerBorder),
                    colors = ButtonDefaults.outlinedButtonColors(contentColor = colors.offlineBannerFg),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text("Novo PIN", fontSize = 12.sp, fontWeight = FontWeight.Medium)
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ObserverBanner(
    message: String,
    onAssumeControl: () -> Unit,
    onForceUnlock: () -> Unit
) {
    val colors = VksTheme.colors
    Surface(
        color = colors.observerBannerBg,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.observerBannerBorder),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.Visibility,
                    contentDescription = null,
                    tint = colors.observerBannerFg,
                    modifier = Modifier.size(18.dp)
                )
                Text(
                    text = message,
                    color = colors.observerBannerFg,
                    fontSize = 12.5.sp,
                    fontWeight = FontWeight.Medium
                )
            }
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Button(
                    onClick = onAssumeControl,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.success,
                        contentColor = Color.White
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text("Assumir Controle", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
                Button(
                    onClick = onForceUnlock,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.dangerButton,
                        contentColor = Color.White
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text("Forçar Liberação", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}
