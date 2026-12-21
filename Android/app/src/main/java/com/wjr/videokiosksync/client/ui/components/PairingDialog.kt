package com.wjr.videokiosksync.client.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.KeyboardArrowDown
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Star
import androidx.compose.material.icons.filled.StarBorder
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.wjr.videokiosksync.client.ui.VksViewModel
import com.wjr.videokiosksync.client.ui.theme.VksTheme

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun PairingDialog(vm: VksViewModel) {
    val colors = VksTheme.colors
    var manualHost by remember { mutableStateOf(vm.pairingTargetHost) }
    var pin by remember { mutableStateOf("") }
    var useFixedPassword by remember { mutableStateOf(false) }
    var operatorDraft by remember { mutableStateOf(vm.operatorName) }
    var manualExpanded by remember { mutableStateOf(vm.pairingTargetHost.isNotBlank()) }
    var showUnpairConfirm by remember { mutableStateOf(false) }

    val pinFocusRequester = remember { FocusRequester() }

    LaunchedEffect(vm.pairingTargetHost) {
        if (vm.pairingTargetHost != manualHost) {
            manualHost = vm.pairingTargetHost
        }
        if (vm.pairingTargetHost.isNotBlank()) {
            manualExpanded = true
        }
    }

    LaunchedEffect(vm.pairingError) {
        val err = vm.pairingError.orEmpty()
        if (err.contains("IP", ignoreCase = true) || err.contains("Host", ignoreCase = true)) {
            manualExpanded = true
        }
    }

    LaunchedEffect(vm.pinFocusTick) {
        if (vm.pinFocusTick > 0) {
            runCatching { pinFocusRequester.requestFocus() }
        }
    }

    Dialog(
        onDismissRequest = { if (!vm.isConnecting) vm.showPairingSheet = false },
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Surface(
            color = colors.panel,
            shape = RoundedCornerShape(14.dp),
            border = BorderStroke(1.dp, colors.border),
            modifier = Modifier
                .fillMaxWidth(0.94f)
                .widthIn(max = 580.dp)
                .heightIn(max = 720.dp)
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(
                        text = "Conectar ou Parear Totem",
                        color = colors.text,
                        fontSize = 17.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = "Escolha um acesso anterior, selecione um totem na rede ou informe o IP manualmente",
                        color = colors.textSecondary,
                        fontSize = 11.5.sp
                    )
                }

                HorizontalDivider(color = colors.divider)

                Column(
                    modifier = Modifier
                        .weight(1f, fill = false)
                        .verticalScroll(rememberScrollState()),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    if (vm.savedTotems.isNotEmpty()) {
                        Text(
                            text = "ÚLTIMOS ACESSOS (PAREADOS)",
                            color = colors.textMuted,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                            vm.savedTotems.take(5).forEach { entry ->
                                Surface(
                                    color = colors.panelAlt,
                                    shape = RoundedCornerShape(8.dp),
                                    border = BorderStroke(1.dp, colors.border),
                                    modifier = Modifier.fillMaxWidth()
                                ) {
                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .padding(horizontal = 8.dp, vertical = 6.dp)
                                    ) {
                                        IconButton(
                                            onClick = { vm.toggleFavorite(entry) },
                                            enabled = !vm.isConnecting,
                                            modifier = Modifier.size(30.dp)
                                        ) {
                                            Icon(
                                                imageVector = if (entry.isFavorite) Icons.Default.Star else Icons.Default.StarBorder,
                                                contentDescription = "Favoritar",
                                                tint = if (entry.isFavorite) colors.favoriteStar else colors.textMuted,
                                                modifier = Modifier.size(18.dp)
                                            )
                                        }
                                        Column(
                                            modifier = Modifier
                                                .weight(1f)
                                                .clickable(enabled = !vm.isConnecting) { vm.connectSaved(entry) }
                                                .padding(horizontal = 6.dp)
                                        ) {
                                            val displayName = if (entry.isFavorite) {
                                                "★ ${entry.totemName}"
                                            } else {
                                                entry.totemName
                                            }
                                            Text(
                                                text = displayName,
                                                color = colors.text,
                                                fontWeight = FontWeight.SemiBold,
                                                fontSize = 13.sp,
                                                maxLines = 1,
                                                overflow = TextOverflow.Ellipsis
                                            )
                                            val sub = buildString {
                                                append("${entry.lastKnownIp}:${entry.httpPort}")
                                                if (entry.lastConnected.isNotBlank()) {
                                                    append("  •  ${entry.lastConnected}")
                                                }
                                            }
                                            Text(
                                                text = sub,
                                                color = colors.textSecondary,
                                                fontSize = 11.sp,
                                                maxLines = 1,
                                                overflow = TextOverflow.Ellipsis
                                            )
                                        }
                                        OutlinedButton(
                                            onClick = { vm.connectSaved(entry) },
                                            enabled = !vm.isConnecting,
                                            border = BorderStroke(1.dp, colors.neutralBorder),
                                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                        ) {
                                            Text("Conectar", fontSize = 11.5.sp, color = colors.text)
                                        }
                                        Spacer(Modifier.width(4.dp))
                                        IconButton(
                                            onClick = { vm.removeSaved(entry) },
                                            enabled = !vm.isConnecting,
                                            modifier = Modifier.size(28.dp)
                                        ) {
                                            Icon(
                                                imageVector = Icons.Default.Delete,
                                                contentDescription = "Remover",
                                                tint = colors.danger,
                                                modifier = Modifier.size(16.dp)
                                            )
                                        }
                                    }
                                }
                            }
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(
                            text = "TOTENS NA REDE LOCAL",
                            color = colors.textMuted,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold
                        )
                        TextButton(
                            onClick = { vm.scanNetwork() },
                            enabled = !vm.isScanning && !vm.isConnecting,
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Default.Refresh,
                                contentDescription = null,
                                tint = colors.accent,
                                modifier = Modifier.size(15.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text("Buscar na Rede", color = colors.accent, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        }
                    }

                    if (vm.isScanning) {
                        LinearProgressIndicator(
                            modifier = Modifier.fillMaxWidth(),
                            color = colors.accent
                        )
                    }

                    if (vm.scanMessage.isNotBlank()) {
                        Text(
                            text = vm.scanMessage,
                            color = if (vm.discoveredTotems.isEmpty() && !vm.isScanning) {
                                colors.warning
                            } else {
                                colors.textSecondary
                            },
                            fontSize = 11.5.sp
                        )
                    }

                    vm.discoveredTotems.forEach { t ->
                        val isSaved = vm.savedTotems.any {
                            it.totemId.equals(t.totemId, ignoreCase = true) ||
                                it.lastKnownIp.equals(t.ipAddress, ignoreCase = true)
                        }
                        val statusTag = if (isSaved) "[Pareado]" else "[Novo — requer PIN]"
                        val isSelected = manualHost.equals("${t.ipAddress}:${t.httpPort}", ignoreCase = true)
                        OutlinedButton(
                            onClick = {
                                vm.selectDiscoveredTotem(t)
                                manualHost = "${t.ipAddress}:${t.httpPort}"
                            },
                            enabled = !vm.isConnecting,
                            border = BorderStroke(1.dp, if (isSelected) colors.accent else colors.neutralBorder),
                            colors = ButtonDefaults.outlinedButtonColors(
                                containerColor = if (isSelected) colors.rowSelected else colors.neutral,
                                contentColor = colors.text
                            ),
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Text(
                                text = "${t.totemName}  •  ${t.ipAddress}:${t.httpPort}  $statusTag",
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                fontSize = 12.sp,
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    }

                    Surface(
                        color = colors.panelAlt,
                        shape = RoundedCornerShape(8.dp),
                        border = BorderStroke(1.dp, colors.border),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Column(
                            modifier = Modifier.padding(10.dp),
                            verticalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Text(
                                text = vm.pairingTargetLabel,
                                color = if (vm.pairingTargetIsPaired) colors.success else colors.textSecondary,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Medium
                            )

                            OutlinedTextField(
                                value = pin,
                                onValueChange = { raw ->
                                    val maxLen = if (useFixedPassword) {
                                        com.wjr.videokiosksync.client.AppInfo.FIXED_PASSWORD_LENGTH
                                    } else {
                                        com.wjr.videokiosksync.client.AppInfo.PIN_LENGTH
                                    }
                                    pin = raw.filter(Char::isDigit).take(maxLen)
                                },
                                label = {
                                    Text(
                                        if (useFixedPassword) "Senha Fixa de 8 dígitos" else "PIN de 4 dígitos (0000)"
                                    )
                                },
                                keyboardOptions = KeyboardOptions(
                                    keyboardType = KeyboardType.Number,
                                    imeAction = ImeAction.Done
                                ),
                                keyboardActions = KeyboardActions(
                                    onDone = {
                                        vm.updateOperatorName(operatorDraft)
                                        vm.pairAndConnect(manualHost, pin, useFixedPassword)
                                    }
                                ),
                                singleLine = true,
                                enabled = !vm.isConnecting,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .focusRequester(pinFocusRequester)
                            )

                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clickable(enabled = !vm.isConnecting) {
                                        useFixedPassword = !useFixedPassword
                                        pin = ""
                                    }
                            ) {
                                androidx.compose.material3.Checkbox(
                                    checked = useFixedPassword,
                                    onCheckedChange = {
                                        useFixedPassword = it
                                        pin = ""
                                    },
                                    enabled = !vm.isConnecting
                                )
                                Text(
                                    text = "Usar Senha Fixa de 8 dígitos",
                                    color = colors.textSecondary,
                                    fontSize = 12.sp
                                )
                            }

                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clickable { manualExpanded = true }
                                    .padding(vertical = 4.dp)
                            ) {
                                Icon(
                                    imageVector = if (manualExpanded) {
                                        Icons.Default.KeyboardArrowDown
                                    } else {
                                        Icons.AutoMirrored.Filled.KeyboardArrowRight
                                    },
                                    contentDescription = null,
                                    tint = colors.textSecondary,
                                    modifier = Modifier.size(18.dp)
                                )
                                Spacer(Modifier.width(4.dp))
                                Text(
                                    text = "Endereço IP / Hostname manual (opcional)",
                                    color = colors.textSecondary,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.Medium
                                )
                            }

                            if (manualExpanded) {
                                OutlinedTextField(
                                    value = manualHost,
                                    onValueChange = {
                                        manualHost = it
                                        vm.onManualHostChanged(it)
                                    },
                                    label = { Text("IP / Hostname") },
                                    placeholder = { Text("Ex: 192.168.1.50:8899") },
                                    singleLine = true,
                                    enabled = !vm.isConnecting,
                                    modifier = Modifier.fillMaxWidth()
                                )
                            }

                            OutlinedTextField(
                                value = operatorDraft,
                                onValueChange = { operatorDraft = it },
                                label = { Text("Nome deste Operador / Dispositivo") },
                                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
                                keyboardActions = KeyboardActions(
                                    onDone = { vm.updateOperatorName(operatorDraft) }
                                ),
                                singleLine = true,
                                enabled = !vm.isConnecting,
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    }

                    if (vm.isConnecting) {
                        LinearProgressIndicator(
                            modifier = Modifier.fillMaxWidth(),
                            color = colors.accent
                        )
                    }

                    vm.pairingError?.let { err ->
                        Text(
                            text = err,
                            color = colors.danger,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Medium
                        )
                    }
                }

                HorizontalDivider(color = colors.divider)

                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (vm.isConnected || vm.isPaired) {
                        Button(
                            onClick = { showUnpairConfirm = true },
                            enabled = !vm.isConnecting,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = colors.dangerButton,
                                contentColor = Color.White
                            ),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                        ) {
                            Text("Desparear Atual", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        }
                    } else {
                        Spacer(Modifier.width(1.dp))
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        TextButton(
                            onClick = { vm.showPairingSheet = false },
                            enabled = !vm.isConnecting
                        ) {
                            Text("Cancelar", color = colors.textSecondary)
                        }
                        Button(
                            onClick = {
                                vm.updateOperatorName(operatorDraft)
                                vm.pairAndConnect(manualHost, pin, useFixedPassword)
                            },
                            enabled = !vm.isConnecting,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = colors.accent,
                                contentColor = colors.accentText
                            )
                        ) {
                            Text(
                                text = if (vm.isConnecting) "Conectando..." else "Conectar / Parear",
                                fontWeight = FontWeight.SemiBold
                            )
                        }
                    }
                }
            }
        }
    }

    if (showUnpairConfirm) {
        ConfirmActionDialog(
            title = "Desparear Totem",
            message = "Deseja desparear o totem atual e remover seu token salvo?",
            isDanger = true,
            onConfirm = {
                showUnpairConfirm = false
                vm.unpairFromPairingModal()
            },
            onDismiss = { showUnpairConfirm = false }
        )
    }
}
