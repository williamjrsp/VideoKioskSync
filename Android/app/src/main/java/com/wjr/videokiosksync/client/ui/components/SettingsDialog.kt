package com.wjr.videokiosksync.client.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.ui.VksViewModel
import com.wjr.videokiosksync.client.ui.theme.VksTheme

@Composable
fun SettingsDialog(
    vm: VksViewModel,
    onRequestUnpair: () -> Unit,
    onDismiss: () -> Unit
) {
    val colors = VksTheme.colors
    var fixedPwdDraft by remember { mutableStateOf("") }
    var fixedPwdFeedback by remember { mutableStateOf<String?>(null) }
    var fixedPwdIsError by remember { mutableStateOf(false) }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Surface(
            color = colors.panel,
            shape = RoundedCornerShape(14.dp),
            border = BorderStroke(1.dp, colors.border),
            modifier = Modifier
                .fillMaxWidth(0.94f)
                .widthIn(max = 560.dp)
        ) {
            Column(
                modifier = Modifier
                    .padding(16.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Text(
                    text = "Configurações — VKS Remote",
                    color = colors.text,
                    fontSize = 17.sp,
                    fontWeight = FontWeight.Bold
                )

                HorizontalDivider(color = colors.divider)

                Text(
                    text = "NOTIFICAÇÕES E ALERTAS",
                    color = colors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )

                SettingSwitchRow(
                    title = "Conexão perdida",
                    subtitle = "Avisar quando o Player ficar offline",
                    checked = vm.notifyConnectionLost,
                    onCheckedChange = { vm.updateNotifyConnectionLost(it) }
                )
                SettingSwitchRow(
                    title = "Envio de mídia concluído",
                    subtitle = "Confirmar quando o upload terminar",
                    checked = vm.notifyUploadComplete,
                    onCheckedChange = { vm.updateNotifyUploadComplete(it) }
                )
                SettingSwitchRow(
                    title = "Sessão prestes a expirar",
                    subtitle = "Lembrete 1 minuto antes de encerrar a sessão",
                    checked = vm.notifySessionExpiring,
                    onCheckedChange = { vm.updateNotifySessionExpiring(it) }
                )
                SettingSwitchRow(
                    title = "Sons de alerta",
                    subtitle = "Tocar som nas notificações e lembretes",
                    checked = vm.notifySound,
                    onCheckedChange = { vm.updateNotifySound(it) }
                )

                HorizontalDivider(color = colors.divider)

                Text(
                    text = "PRIVACIDADE E SEGURANÇA",
                    color = colors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )

                val expText = if (vm.isConnected && vm.status.tokenExpiresAt.isNotBlank()) {
                    val d = if (vm.status.tokenRemainingDays > 0) vm.status.tokenRemainingDays else AppInfo.TOKEN_VALIDITY_DAYS
                    "Token válido até: ${vm.status.tokenExpiresAt} ($d dias)"
                } else if (vm.isPaired) {
                    "Token válido por ${AppInfo.TOKEN_VALIDITY_DAYS} dias"
                } else {
                    "Nenhum token salvo no momento"
                }

                Text(
                    text = expText,
                    color = colors.textSecondary,
                    fontSize = 12.sp
                )

                if (vm.isConnected && !vm.isObserverMode) {
                    OutlinedTextField(
                        value = fixedPwdDraft,
                        onValueChange = { raw -> fixedPwdDraft = raw.filter(Char::isDigit).take(AppInfo.FIXED_PASSWORD_LENGTH) },
                        label = { Text("Definir Senha Fixa (8 dígitos)") },
                        visualTransformation = PasswordVisualTransformation(),
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    fixedPwdFeedback?.let { msg ->
                        Text(
                            text = msg,
                            color = if (fixedPwdIsError) colors.danger else colors.success,
                            fontSize = 11.5.sp
                        )
                    }
                    OutlinedButton(
                        onClick = {
                            vm.setFixedPassword(
                                fixedPwdDraft,
                                onSuccess = {
                                    fixedPwdIsError = false
                                    fixedPwdFeedback = "Senha fixa salva com sucesso!"
                                    fixedPwdDraft = ""
                                },
                                onError = { err ->
                                    fixedPwdIsError = true
                                    fixedPwdFeedback = err
                                }
                            )
                        }
                    ) {
                        Text("Salvar Senha Fixa", fontSize = 12.sp)
                    }
                }

                Spacer(Modifier.height(4.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (vm.isPaired) {
                        Button(
                            onClick = {
                                onDismiss()
                                onRequestUnpair()
                            },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = colors.dangerButton,
                                contentColor = Color.White
                            )
                        ) {
                            Text("Desparear", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        }
                    } else {
                        Spacer(Modifier.weight(1f))
                    }

                    TextButton(onClick = onDismiss) {
                        Text("Fechar", color = colors.text)
                    }
                }
            }
        }
    }
}

@Composable
private fun SettingSwitchRow(
    title: String,
    subtitle: String,
    checked: Boolean,
    onCheckedChange: (Boolean) -> Unit
) {
    val colors = VksTheme.colors
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Column(modifier = Modifier.weight(1f).padding(end = 12.dp)) {
            Text(text = title, color = colors.text, fontSize = 13.sp, fontWeight = FontWeight.Medium)
            Text(text = subtitle, color = colors.textSecondary, fontSize = 11.5.sp)
        }
        Switch(checked = checked, onCheckedChange = onCheckedChange)
    }
}
