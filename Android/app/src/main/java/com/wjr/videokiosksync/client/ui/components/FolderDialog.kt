package com.wjr.videokiosksync.client.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.wjr.videokiosksync.client.ui.VksViewModel
import com.wjr.videokiosksync.client.ui.theme.VksTheme

private val FOLDER_PLACEHOLDERS = setOf(
    "Pasta: Nenhum totem conectado",
    "Pasta: Totem despareado",
    "Pasta: Carregando...",
    "Pasta: Clique em \"Conectar / Parear\" para iniciar",
    "Pasta: (não configurada)"
)

internal fun sanitizeInitialFolder(currentFolder: String): String {
    val trimmed = currentFolder.trim()
    if (trimmed in FOLDER_PLACEHOLDERS) return ""
    return trimmed.removePrefix("Pasta: ").trim()
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FolderDialog(
    vm: VksViewModel,
    onDismiss: () -> Unit
) {
    val colors = VksTheme.colors
    var path by remember(vm.currentFolder) { mutableStateOf(sanitizeInitialFolder(vm.currentFolder)) }
    var errorMessage by remember { mutableStateOf<String?>(null) }
    var isSaving by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = { if (!isSaving) onDismiss() },
        containerColor = colors.panel,
        titleContentColor = colors.text,
        textContentColor = colors.textSecondary,
        title = { Text("Pasta de Mídias no Totem", fontWeight = FontWeight.SemiBold, fontSize = 16.sp) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedTextField(
                    value = path,
                    onValueChange = {
                        path = it
                        errorMessage = null
                    },
                    label = { Text("Caminho da pasta no Totem") },
                    singleLine = true,
                    enabled = !isSaving,
                    modifier = Modifier.fillMaxWidth()
                )

                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    OutlinedButton(
                        onClick = {
                            path = "%USERPROFILE%\\Desktop"
                            errorMessage = null
                        },
                        enabled = !isSaving,
                        border = BorderStroke(1.dp, colors.neutralBorder),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                    ) {
                        Text("Desktop", fontSize = 11.5.sp, color = colors.text)
                    }
                    OutlinedButton(
                        onClick = {
                            path = "%USERPROFILE%\\Videos"
                            errorMessage = null
                        },
                        enabled = !isSaving,
                        border = BorderStroke(1.dp, colors.neutralBorder),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                    ) {
                        Text("Videos", fontSize = 11.5.sp, color = colors.text)
                    }
                    OutlinedButton(
                        onClick = {
                            path = "C:\\"
                            errorMessage = null
                        },
                        enabled = !isSaving,
                        border = BorderStroke(1.dp, colors.neutralBorder),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                    ) {
                        Text("C:\\", fontSize = 11.5.sp, color = colors.text)
                    }
                }

                Text(
                    text = "Este caminho será verificado e carregado diretamente no Totem ao salvar.",
                    fontSize = 11.5.sp,
                    color = colors.textMuted
                )

                if (isSaving) {
                    LinearProgressIndicator(
                        modifier = Modifier.fillMaxWidth(),
                        color = colors.accent
                    )
                }

                errorMessage?.let { err ->
                    Text(
                        text = err,
                        color = colors.danger,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Medium
                    )
                }
            }
        },
        confirmButton = {
            Button(
                onClick = {
                    val clean = path.trim()
                    if (clean.isEmpty()) {
                        errorMessage = "O caminho da pasta não pode ser vazio."
                        return@Button
                    }
                    isSaving = true
                    errorMessage = null
                    vm.changeRemoteFolder(
                        folderPath = clean,
                        onSuccess = {
                            isSaving = false
                            onDismiss()
                        },
                        onError = { err ->
                            isSaving = false
                            errorMessage = err
                        }
                    )
                },
                enabled = !isSaving,
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = colors.accentText
                )
            ) {
                Text("Salvar e Carregar", fontWeight = FontWeight.SemiBold)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss, enabled = !isSaving) {
                Text("Cancelar", color = colors.textSecondary)
            }
        }
    )
}
