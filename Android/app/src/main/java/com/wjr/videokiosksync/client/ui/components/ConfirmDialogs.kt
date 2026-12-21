package com.wjr.videokiosksync.client.ui.components

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.wjr.videokiosksync.client.ui.theme.VksTheme

@Composable
fun ConfirmActionDialog(
    title: String,
    message: String,
    confirmText: String = "Sim",
    cancelText: String = "Não",
    isDanger: Boolean = false,
    onConfirm: () -> Unit,
    onDismiss: () -> Unit
) {
    val colors = VksTheme.colors
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.panel,
        titleContentColor = colors.text,
        textContentColor = colors.textSecondary,
        title = { Text(title, fontWeight = FontWeight.SemiBold, fontSize = 16.sp) },
        text = { Text(message, fontSize = 13.sp, lineHeight = 19.sp) },
        confirmButton = {
            Button(
                onClick = onConfirm,
                colors = if (isDanger) {
                    ButtonDefaults.buttonColors(
                        containerColor = colors.dangerButton,
                        contentColor = Color.White
                    )
                } else {
                    ButtonDefaults.buttonColors(
                        containerColor = colors.accent,
                        contentColor = colors.accentText
                    )
                }
            ) {
                Text(confirmText, fontWeight = FontWeight.SemiBold)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(cancelText, color = colors.textSecondary)
            }
        }
    )
}

@Composable
fun PromptTextDialog(
    title: String,
    prompt: String,
    label: String,
    initialValue: String,
    onConfirm: (String) -> Unit,
    onDismiss: () -> Unit
) {
    val colors = VksTheme.colors
    var text by remember(initialValue) { mutableStateOf(initialValue) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.panel,
        titleContentColor = colors.text,
        textContentColor = colors.textSecondary,
        title = { Text(title, fontWeight = FontWeight.SemiBold, fontSize = 16.sp) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(prompt, fontSize = 12.5.sp, color = colors.textSecondary)
                OutlinedTextField(
                    value = text,
                    onValueChange = { text = it },
                    label = { Text(label) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        },
        confirmButton = {
            Button(
                onClick = { onConfirm(text) },
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = colors.accentText
                )
            ) {
                Text("Salvar", fontWeight = FontWeight.SemiBold)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text("Cancelar", color = colors.textSecondary)
            }
        }
    )
}

@Composable
fun StartupInfoDialog(onDismiss: () -> Unit) {
    val colors = VksTheme.colors
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.panel,
        titleContentColor = colors.text,
        textContentColor = colors.textSecondary,
        title = {
            Text("Modos de Inicialização do Totem", fontWeight = FontWeight.SemiBold, fontSize = 16.sp)
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    "• Desligado: O VideoKiosk Player não inicia automaticamente com o Windows.",
                    fontSize = 12.5.sp,
                    color = colors.text
                )
                Text(
                    "• Kiosk: Substitui o shell do Windows para abrir apenas o Player em tela cheia no logon (modo totem dedicado).",
                    fontSize = 12.5.sp,
                    color = colors.text
                )
                Text(
                    "• Área de Trabalho: Inicia o Player automaticamente após o carregamento da Área de Trabalho do Windows.",
                    fontSize = 12.5.sp,
                    color = colors.text
                )
            }
        },
        confirmButton = {
            Button(
                onClick = onDismiss,
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = colors.accentText
                )
            ) {
                Text("OK", fontWeight = FontWeight.SemiBold)
            }
        }
    )
}

@Composable
fun ToastAlertDialog(
    message: String,
    onDismiss: () -> Unit
) {
    val colors = VksTheme.colors
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.panel,
        titleContentColor = colors.text,
        textContentColor = colors.textSecondary,
        title = { Text("Aviso", fontWeight = FontWeight.SemiBold, fontSize = 16.sp) },
        text = { Text(message, fontSize = 13.sp, lineHeight = 19.sp) },
        confirmButton = {
            Button(
                onClick = onDismiss,
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = colors.accentText
                )
            ) {
                Text("OK", fontWeight = FontWeight.SemiBold)
            }
        }
    )
}
