package com.wjr.videokiosksync.client

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.VolumeOff
import androidx.compose.material.icons.automirrored.filled.VolumeUp
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.DarkMode
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.FolderOpen
import androidx.compose.material.icons.filled.Image
import androidx.compose.material.icons.filled.LightMode
import androidx.compose.material.icons.filled.Movie
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.SkipNext
import androidx.compose.material.icons.filled.SkipPrevious
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material.icons.filled.Upload
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.FilledIconButton
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.RadioButton
import androidx.compose.material3.RadioButtonDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.viewmodel.compose.viewModel
import com.wjr.videokiosksync.client.ui.VksViewModel
import com.wjr.videokiosksync.client.ui.components.ConfirmActionDialog
import com.wjr.videokiosksync.client.ui.components.ConnectionStatusBar
import com.wjr.videokiosksync.client.ui.components.FolderDialog
import com.wjr.videokiosksync.client.ui.components.MediaPreviewDialog
import com.wjr.videokiosksync.client.ui.components.ObserverBanner
import com.wjr.videokiosksync.client.ui.components.OfflineBanner
import com.wjr.videokiosksync.client.ui.components.PairingDialog
import com.wjr.videokiosksync.client.ui.components.PromptTextDialog
import com.wjr.videokiosksync.client.ui.components.SettingsDialog
import com.wjr.videokiosksync.client.ui.components.StartupInfoDialog
import com.wjr.videokiosksync.client.ui.components.ToastAlertDialog
import com.wjr.videokiosksync.client.ui.theme.VksTheme
import java.util.Locale

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            val vm: VksViewModel = viewModel()
            VksClientApp(vm)
        }
    }
}

@Composable
fun VksClientApp(vm: VksViewModel) {
    var showRenameTotemDialog by remember { mutableStateOf(false) }
    var showRenameOpDialog by remember { mutableStateOf(false) }
    var showFolderDialog by remember { mutableStateOf(false) }
    var showDisconnectConfirm by remember { mutableStateOf(false) }
    var showForceUnlockConfirm by remember { mutableStateOf(false) }
    var showUnpairConfirm by remember { mutableStateOf(false) }
    var pendingDeleteFile by remember { mutableStateOf<String?>(null) }
    var showStartupInfo by remember { mutableStateOf(false) }
    var showSettingsDialog by remember { mutableStateOf(false) }
    var showPreviewDialog by remember { mutableStateOf(false) }

    var playImmediately by remember { mutableStateOf(true) }
    var overwriteExisting by remember { mutableStateOf(true) }

    val filePicker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNotEmpty()) {
            vm.selectUploadFiles(uris)
        }
    }

    val canControl = vm.isConnected && !vm.isObserverMode

    VksTheme(darkTheme = vm.darkTheme) {
        val colors = VksTheme.colors

        Scaffold(
            containerColor = colors.background,
            topBar = {
                val subtitleText = when {
                    vm.isConnected && vm.isObserverMode && vm.status.priorityGraceRemainingSeconds > 0 ->
                        "Prioridade de reconexão: ${vm.status.priorityGraceRemainingSeconds}s"
                    vm.isConnected && !vm.isObserverMode && vm.status.sessionRemainingSeconds > 0 -> {
                        val sec = vm.status.sessionRemainingSeconds
                        String.format(Locale.US, "Sessão expira em: %02d:%02d", sec / 60, sec % 60)
                    }
                    else -> "Controle remoto e envio de mídia para VKS Players"
                }
                HeaderBar(
                    totemName = vm.totemName,
                    subtitleText = subtitleText,
                    darkTheme = vm.darkTheme,
                    canControl = canControl,
                    onRenameTotem = { showRenameTotemDialog = true },
                    onToggleTheme = { vm.toggleTheme() },
                    onOpenSettings = { showSettingsDialog = true },
                    onOpenPairing = { vm.openPairingModal() }
                )
            },
            bottomBar = {
                val tokenText = if (vm.isConnected && vm.status.tokenExpiresAt.isNotBlank()) {
                    val d = if (vm.status.tokenRemainingDays > 0) vm.status.tokenRemainingDays else AppInfo.TOKEN_VALIDITY_DAYS
                    "Token válido até: ${vm.status.tokenExpiresAt} ($d dias)"
                } else if (vm.isPaired) {
                    "Token válido por ${AppInfo.TOKEN_VALIDITY_DAYS} dias"
                } else {
                    ""
                }
                FooterBar(
                    operatorName = vm.operatorName,
                    deviceHostname = vm.deviceHostname,
                    tokenValidityText = tokenText,
                    onChangeOperatorName = { showRenameOpDialog = true }
                )
            }
        ) { innerPadding ->
            BoxWithConstraints(
                modifier = Modifier
                    .fillMaxSize()
                    .background(colors.background)
                    .padding(innerPadding)
            ) {
                val isWide = maxWidth >= 720.dp

                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .verticalScroll(rememberScrollState())
                        .padding(horizontal = 14.dp, vertical = 12.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    ConnectionStatusBar(
                        isConnected = vm.isConnected,
                        isPaired = vm.isPaired,
                        isObserverMode = vm.isObserverMode,
                        connectionLabel = vm.connectionLabel,
                        onRequestDisconnect = { showDisconnectConfirm = true },
                        onRequestUnpair = { showUnpairConfirm = true }
                    )

                    vm.offlineBanner?.let { msg ->
                        OfflineBanner(
                            message = msg,
                            onReconnect = { vm.tryReconnectNow() },
                            onSearch = { vm.searchTotemOnLan() },
                            onNewPin = {
                                val hostArg = if (vm.currentHost.isNotBlank()) {
                                    "${vm.currentHost}:${vm.currentPort}"
                                } else null
                                vm.openPairingModal(prefillHost = hostArg, promptNewPin = true)
                            }
                        )
                    }

                    vm.observerBanner?.let { msg ->
                        ObserverBanner(
                            message = msg,
                            onAssumeControl = { vm.assumeControl() },
                            onForceUnlock = { showForceUnlockConfirm = true }
                        )
                    }

                    if (isWide) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            verticalAlignment = Alignment.Top
                        ) {
                            Column(
                                modifier = Modifier.weight(0.42f),
                                verticalArrangement = Arrangement.spacedBy(12.dp)
                            ) {
                                RemoteConfigCard(
                                    vm = vm,
                                    canControl = canControl,
                                    onShowStartupInfo = { showStartupInfo = true }
                                )
                                UploadCard(
                                    vm = vm,
                                    canControl = canControl,
                                    playImmediately = playImmediately,
                                    onPlayImmediatelyChange = { playImmediately = it },
                                    overwriteExisting = overwriteExisting,
                                    onOverwriteExistingChange = { overwriteExisting = it },
                                    onPickFile = {
                                        filePicker.launch(
                                            arrayOf(
                                                "video/*",
                                                "image/*",
                                                "video/x-matroska",
                                                "video/x-msvideo",
                                                "video/x-ms-wmv"
                                            )
                                        )
                                    },
                                    onUpload = {
                                        vm.uploadSelectedFiles(playImmediately, overwriteExisting)
                                    },
                                    onPreview = { showPreviewDialog = true }
                                )
                                if (!vm.showPairingSheet) {
                                    SavedPlayersCard(vm = vm)
                                }
                            }
                            Column(
                                modifier = Modifier.weight(0.58f),
                                verticalArrangement = Arrangement.spacedBy(12.dp)
                            ) {
                                NowPlayingCard(vm = vm, canControl = canControl)
                                MediaListCard(
                                    vm = vm,
                                    canControl = canControl,
                                    onOpenFolder = { showFolderDialog = true },
                                    onRequestDelete = { file -> pendingDeleteFile = file }
                                )
                            }
                        }
                    } else {
                        NowPlayingCard(vm = vm, canControl = canControl)
                        MediaListCard(
                            vm = vm,
                            canControl = canControl,
                            onOpenFolder = { showFolderDialog = true },
                            onRequestDelete = { file -> pendingDeleteFile = file }
                        )
                        UploadCard(
                            vm = vm,
                            canControl = canControl,
                            playImmediately = playImmediately,
                            onPlayImmediatelyChange = { playImmediately = it },
                            overwriteExisting = overwriteExisting,
                            onOverwriteExistingChange = { overwriteExisting = it },
                            onPickFile = {
                                filePicker.launch(
                                    arrayOf(
                                        "video/*",
                                        "image/*",
                                        "video/x-matroska",
                                        "video/x-msvideo",
                                        "video/x-ms-wmv"
                                    )
                                )
                            },
                            onUpload = {
                                vm.uploadSelectedFiles(playImmediately, overwriteExisting)
                            },
                            onPreview = { showPreviewDialog = true }
                        )
                        RemoteConfigCard(
                            vm = vm,
                            canControl = canControl,
                            onShowStartupInfo = { showStartupInfo = true }
                        )
                        if (!vm.showPairingSheet) {
                            SavedPlayersCard(vm = vm)
                        }
                    }
                }
            }
        }

        if (vm.showPairingSheet) {
            PairingDialog(vm)
        }

        if (showFolderDialog) {
            FolderDialog(
                vm = vm,
                onDismiss = { showFolderDialog = false }
            )
        }

        if (showDisconnectConfirm) {
            ConfirmActionDialog(
                title = "Liberar Controle",
                message = "Deseja liberar o controle deste Totem?\nOutro operador na rede poderá assumir o controle.",
                onConfirm = {
                    showDisconnectConfirm = false
                    vm.disconnectSessionOnly()
                },
                onDismiss = { showDisconnectConfirm = false }
            )
        }

        if (showForceUnlockConfirm) {
            ConfirmActionDialog(
                title = "Forçar Desbloqueio",
                message = "Deseja forçar o desbloqueio da sessão no Totem?\nIsso desconectará o operador atual.",
                isDanger = true,
                onConfirm = {
                    showForceUnlockConfirm = false
                    vm.forceUnlock()
                },
                onDismiss = { showForceUnlockConfirm = false }
            )
        }

        if (showUnpairConfirm) {
            ConfirmActionDialog(
                title = "Desparear Totem",
                message = "Deseja desparear este Totem?\nIsso forçará a desconexão e removerá a confiança salva tanto no Player quanto neste Client.",
                isDanger = true,
                onConfirm = {
                    showUnpairConfirm = false
                    vm.unpairCurrent()
                },
                onDismiss = { showUnpairConfirm = false }
            )
        }

        pendingDeleteFile?.let { fileName ->
            ConfirmActionDialog(
                title = "Confirmar Exclusão Remota",
                message = "Tem certeza que deseja apagar o arquivo '$fileName' do Totem?",
                isDanger = true,
                onConfirm = {
                    pendingDeleteFile = null
                    vm.deleteMedia(fileName)
                },
                onDismiss = { pendingDeleteFile = null }
            )
        }

        if (showRenameTotemDialog) {
            PromptTextDialog(
                title = "Identificação do VKS Player",
                prompt = "Identificação do VKS Player (Ex: Localização da Tela (11° - Recepção)):",
                label = "Ex: Localização da Tela (11° - Recepção)",
                initialValue = vm.totemName,
                onConfirm = { newName ->
                    showRenameTotemDialog = false
                    vm.renameTotem(newName)
                },
                onDismiss = { showRenameTotemDialog = false }
            )
        }

        if (showRenameOpDialog) {
            PromptTextDialog(
                title = "Identificação do Operador",
                prompt = "Digite sua identificação exibida no VKS Player:",
                label = "Seu nome no Player",
                initialValue = vm.operatorName,
                onConfirm = { newName ->
                    showRenameOpDialog = false
                    vm.updateOperatorName(newName)
                },
                onDismiss = { showRenameOpDialog = false }
            )
        }

        if (showStartupInfo) {
            StartupInfoDialog(onDismiss = { showStartupInfo = false })
        }

        if (showSettingsDialog) {
            SettingsDialog(
                vm = vm,
                onRequestUnpair = { showUnpairConfirm = true },
                onDismiss = { showSettingsDialog = false }
            )
        }

        if (showPreviewDialog) {
            val previewUris = if (vm.selectedUploadUris.isNotEmpty()) {
                vm.selectedUploadUris
            } else {
                listOfNotNull(vm.selectedUploadUri)
            }
            MediaPreviewDialog(
                uris = previewUris,
                onDismiss = { showPreviewDialog = false }
            )
        }

        vm.toastMessage?.let { msg ->
            ToastAlertDialog(
                message = msg,
                onDismiss = { vm.toastMessage = null }
            )
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun HeaderBar(
    totemName: String,
    subtitleText: String,
    darkTheme: Boolean,
    canControl: Boolean,
    onRenameTotem: () -> Unit,
    onToggleTheme: () -> Unit,
    onOpenSettings: () -> Unit,
    onOpenPairing: () -> Unit
) {
    val colors = VksTheme.colors
    Surface(
        color = colors.panel,
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .statusBarsPadding()
                .padding(horizontal = 14.dp, vertical = 10.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = totemName,
                        color = colors.text,
                        fontSize = 17.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    Text(
                        text = subtitleText,
                        color = colors.textSecondary,
                        fontSize = 11.5.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }

                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconButton(onClick = onToggleTheme) {
                        Icon(
                            imageVector = if (darkTheme) Icons.Default.LightMode else Icons.Default.DarkMode,
                            contentDescription = if (darkTheme) {
                                "Alternar para Tema Claro"
                            } else {
                                "Alternar para Tema Escuro"
                            },
                            tint = colors.text
                        )
                    }
                    IconButton(onClick = onOpenSettings) {
                        Icon(
                            imageVector = Icons.Default.Settings,
                            contentDescription = "Configurações",
                            tint = colors.text
                        )
                    }
                }
            }

            FlowRow(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                OutlinedButton(
                    onClick = onRenameTotem,
                    enabled = canControl,
                    border = BorderStroke(1.dp, colors.neutralBorder),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = colors.neutral,
                        contentColor = colors.text,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Default.Edit,
                        contentDescription = null,
                        modifier = Modifier.size(14.dp)
                    )
                    Spacer(Modifier.width(6.dp))
                    Text("Identificação", fontSize = 12.sp, fontWeight = FontWeight.Medium)
                }

                Button(
                    onClick = onOpenPairing,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.accent,
                        contentColor = colors.accentText
                    ),
                    contentPadding = PaddingValues(horizontal = 14.dp, vertical = 6.dp)
                ) {
                    Text("Conectar / Parear", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

@Composable
private fun NowPlayingCard(
    vm: VksViewModel,
    canControl: Boolean
) {
    val colors = VksTheme.colors
    val hasLoadedMedia = vm.status.currentFileName.isNotBlank() || vm.status.currentFile.isNotBlank()
    val badgeText = when {
        vm.status.isPlaying -> "REPRODUZINDO"
        hasLoadedMedia -> "PAUSADO"
        else -> "PARADO"
    }
    val badgeBg = when {
        vm.status.isPlaying -> colors.successTint
        hasLoadedMedia -> colors.warningTint
        else -> colors.neutral
    }
    val badgeFg = when {
        vm.status.isPlaying -> colors.success
        hasLoadedMedia -> colors.warning
        else -> colors.textMuted
    }
    val displayTitle = vm.status.currentFileName
        .ifBlank { vm.status.currentFile }
        .ifBlank { "Nenhuma mídia em reprodução" }

    val progress = if (vm.status.durationSeconds > 0.0) {
        (vm.status.positionSeconds / vm.status.durationSeconds).toFloat().coerceIn(0f, 1f)
    } else {
        0f
    }
    val timeText = if (vm.status.durationSeconds > 0.0) {
        val pos = vm.status.positionText.ifBlank { "00:00" }
        val dur = vm.status.durationText.ifBlank { "00:00" }
        "$pos / $dur"
    } else {
        "00:00 / 00:00"
    }

    Surface(
        color = colors.heroPanel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.heroBorder),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "EM REPRODUÇÃO NO TOTEM",
                    color = colors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
                Surface(
                    color = badgeBg,
                    shape = RoundedCornerShape(12.dp),
                    border = BorderStroke(1.dp, badgeFg.copy(alpha = 0.35f))
                ) {
                    Text(
                        text = badgeText,
                        color = badgeFg,
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 3.dp)
                    )
                }
            }

            Text(
                text = displayTitle,
                color = colors.text,
                fontSize = 15.sp,
                fontWeight = FontWeight.SemiBold,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis
            )

            LinearProgressIndicator(
                progress = { progress },
                color = colors.accent,
                trackColor = colors.divider,
                modifier = Modifier
                    .fillMaxWidth()
                    .height(6.dp)
                    .clip(RoundedCornerShape(3.dp))
            )

            Text(
                text = timeText,
                color = colors.textSecondary,
                fontSize = 11.5.sp,
                fontWeight = FontWeight.Medium
            )

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceEvenly,
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconButton(
                    onClick = { vm.sendControl("prev") },
                    enabled = canControl
                ) {
                    Icon(
                        imageVector = Icons.Default.SkipPrevious,
                        contentDescription = "Anterior",
                        tint = if (canControl) colors.text else colors.textMuted
                    )
                }

                FilledIconButton(
                    onClick = { vm.sendControl(if (vm.status.isPlaying) "pause" else "play") },
                    enabled = canControl,
                    colors = IconButtonDefaults.filledIconButtonColors(
                        containerColor = colors.accent,
                        contentColor = colors.accentText,
                        disabledContainerColor = colors.neutral,
                        disabledContentColor = colors.textMuted
                    )
                ) {
                    Icon(
                        imageVector = if (vm.status.isPlaying) Icons.Default.Pause else Icons.Default.PlayArrow,
                        contentDescription = "Reproduzir / Pausar"
                    )
                }

                IconButton(
                    onClick = { vm.sendControl("stop") },
                    enabled = canControl
                ) {
                    Icon(
                        imageVector = Icons.Default.Stop,
                        contentDescription = "Parar",
                        tint = if (canControl) colors.text else colors.textMuted
                    )
                }

                IconButton(
                    onClick = { vm.sendControl("next") },
                    enabled = canControl
                ) {
                    Icon(
                        imageVector = Icons.Default.SkipNext,
                        contentDescription = "Próximo",
                        tint = if (canControl) colors.text else colors.textMuted
                    )
                }

                IconButton(
                    onClick = { vm.toggleMute() },
                    enabled = canControl
                ) {
                    Icon(
                        imageVector = if (vm.status.isMuted) Icons.AutoMirrored.Filled.VolumeOff else Icons.AutoMirrored.Filled.VolumeUp,
                        contentDescription = if (vm.status.isMuted) "Ativar Som" else "Silenciar (Mudo)",
                        tint = when {
                            !canControl -> colors.textMuted
                            vm.status.isMuted -> colors.danger
                            else -> colors.text
                        }
                    )
                }

                IconButton(
                    onClick = { vm.closeKiosk() },
                    enabled = canControl
                ) {
                    Icon(
                        imageVector = Icons.Default.Close,
                        contentDescription = "Fechar Tela Cheia",
                        tint = if (canControl) colors.danger else colors.textMuted
                    )
                }
            }
        }
    }
}

@OptIn(ExperimentalFoundationApi::class, ExperimentalLayoutApi::class)
@Composable
private fun MediaListCard(
    vm: VksViewModel,
    canControl: Boolean,
    onOpenFolder: () -> Unit,
    onRequestDelete: (String) -> Unit
) {
    val colors = VksTheme.colors

    Surface(
        color = colors.panel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "ARQUIVOS NA PASTA DO TOTEM",
                    color = colors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
                IconButton(
                    onClick = { vm.refreshFiles() },
                    enabled = vm.isConnected,
                    modifier = Modifier.size(30.dp)
                ) {
                    Icon(
                        imageVector = Icons.Default.Refresh,
                        contentDescription = "Recarregar Lista de Mídias",
                        tint = if (vm.isConnected) colors.accent else colors.textMuted,
                        modifier = Modifier.size(18.dp)
                    )
                }
            }

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = vm.currentFolder,
                    color = colors.textSecondary,
                    fontSize = 11.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Spacer(Modifier.width(8.dp))
                OutlinedButton(
                    onClick = onOpenFolder,
                    enabled = canControl,
                    border = BorderStroke(1.dp, colors.neutralBorder),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = colors.neutral,
                        contentColor = colors.text,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                ) {
                    Text("Alterar Pasta...", fontSize = 11.5.sp)
                }
            }

            Surface(
                color = colors.panelAlt,
                shape = RoundedCornerShape(8.dp),
                border = BorderStroke(1.dp, colors.border),
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(min = 96.dp)
            ) {
                if (vm.mediaFiles.isEmpty()) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(16.dp),
                        contentAlignment = Alignment.CenterStart
                    ) {
                        Text(
                            text = "Nenhum arquivo listado.",
                            color = colors.textMuted,
                            fontSize = 12.sp
                        )
                    }
                } else {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 4.dp)
                    ) {
                        vm.mediaFiles.forEachIndexed { idx, item ->
                            val isSelected = vm.selectedMediaName == item.fileName
                            val isPlayingNow = vm.status.currentFileName.equals(item.fileName, ignoreCase = true)
                            Surface(
                                color = if (isSelected) colors.rowSelected else Color.Transparent,
                                border = if (isSelected) BorderStroke(1.dp, colors.accent.copy(alpha = 0.6f)) else null,
                                shape = RoundedCornerShape(6.dp),
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(horizontal = 4.dp, vertical = 2.dp)
                                    .combinedClickable(
                                        onClick = { vm.selectedMediaName = item.fileName },
                                        onDoubleClick = {
                                            if (canControl) vm.selectMedia(item.fileName)
                                        }
                                    )
                            ) {
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .padding(horizontal = 8.dp, vertical = 6.dp),
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                                ) {
                                    Surface(
                                        color = if (isPlayingNow) colors.accent else colors.neutral,
                                        shape = RoundedCornerShape(6.dp)
                                    ) {
                                        Text(
                                            text = String.format(Locale.US, "%02d", idx + 1),
                                            color = if (isPlayingNow) colors.accentText else colors.textSecondary,
                                            fontSize = 10.5.sp,
                                            fontWeight = FontWeight.Bold,
                                            modifier = Modifier.padding(horizontal = 6.dp, vertical = 2.dp)
                                        )
                                    }

                                    Icon(
                                        imageVector = if (item.isImage) Icons.Default.Image else Icons.Default.Movie,
                                        contentDescription = null,
                                        tint = if (item.isImage) colors.success else colors.accent,
                                        modifier = Modifier.size(17.dp)
                                    )

                                    Text(
                                        text = item.fileName,
                                        color = colors.text,
                                        fontSize = 12.5.sp,
                                        fontWeight = if (isSelected || isPlayingNow) FontWeight.SemiBold else FontWeight.Normal,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.weight(1f)
                                    )

                                    if (item.sizeFormatted.isNotBlank()) {
                                        Surface(
                                            color = colors.neutral,
                                            shape = RoundedCornerShape(6.dp)
                                        ) {
                                            Text(
                                                text = item.sizeFormatted,
                                                color = colors.textSecondary,
                                                fontSize = 10.5.sp,
                                                modifier = Modifier.padding(horizontal = 6.dp, vertical = 2.dp)
                                            )
                                        }
                                    }

                                    IconButton(
                                        onClick = { onRequestDelete(item.fileName) },
                                        enabled = canControl,
                                        modifier = Modifier.size(26.dp)
                                    ) {
                                        Icon(
                                            imageVector = Icons.Default.Delete,
                                            contentDescription = "Apagar ${item.fileName}",
                                            tint = if (canControl) colors.danger else colors.textMuted,
                                            modifier = Modifier.size(16.dp)
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
            }

            FlowRow(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Button(
                    onClick = { vm.selectedMediaName?.let { vm.selectMedia(it) } },
                    enabled = canControl && vm.selectedMediaName != null,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.accent,
                        contentColor = colors.accentText,
                        disabledContainerColor = colors.neutral,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(Icons.Default.PlayArrow, contentDescription = null, modifier = Modifier.size(15.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("Tocar Agora", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }

                Button(
                    onClick = { vm.selectedMediaName?.let { onRequestDelete(it) } },
                    enabled = canControl && vm.selectedMediaName != null,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = colors.dangerButton,
                        contentColor = Color.White,
                        disabledContainerColor = colors.neutral,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(Icons.Default.Delete, contentDescription = null, modifier = Modifier.size(15.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("Apagar Arquivo", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

@Composable
private fun UploadCard(
    vm: VksViewModel,
    canControl: Boolean,
    playImmediately: Boolean,
    onPlayImmediatelyChange: (Boolean) -> Unit,
    overwriteExisting: Boolean,
    onOverwriteExistingChange: (Boolean) -> Unit,
    onPickFile: () -> Unit,
    onUpload: () -> Unit,
    onPreview: () -> Unit
) {
    val colors = VksTheme.colors
    val controlsEnabled = canControl && !vm.isUploading

    Surface(
        color = colors.panel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text(
                text = "ENVIAR NOVA MÍDIA",
                color = colors.textMuted,
                fontSize = 11.sp,
                fontWeight = FontWeight.Bold
            )

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                OutlinedButton(
                    onClick = onPickFile,
                    enabled = controlsEnabled,
                    border = BorderStroke(1.dp, colors.neutralBorder),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = colors.neutral,
                        contentColor = colors.text,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(Icons.Default.FolderOpen, contentDescription = null, modifier = Modifier.size(15.dp))
                    Spacer(Modifier.width(6.dp))
                    Text("Arquivo...", fontSize = 12.sp)
                }

                Surface(
                    color = colors.panelAlt,
                    shape = RoundedCornerShape(6.dp),
                    border = BorderStroke(1.dp, colors.border),
                    modifier = Modifier.weight(1f)
                ) {
                    Text(
                        text = vm.selectedUploadFileLabel,
                        color = colors.textSecondary,
                        fontSize = 11.5.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.padding(horizontal = 10.dp, vertical = 7.dp)
                    )
                }
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .toggleable(
                        value = playImmediately,
                        enabled = controlsEnabled,
                        role = Role.Checkbox,
                        onValueChange = onPlayImmediatelyChange
                    )
                    .padding(vertical = 2.dp)
            ) {
                Checkbox(
                    checked = playImmediately,
                    onCheckedChange = null,
                    enabled = controlsEnabled,
                    colors = CheckboxDefaults.colors(checkedColor = colors.accent)
                )
                Spacer(Modifier.width(6.dp))
                Text(
                    text = "Reproduzir imediatamente",
                    color = if (controlsEnabled) colors.text else colors.textMuted,
                    fontSize = 12.sp
                )
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .toggleable(
                        value = overwriteExisting,
                        enabled = controlsEnabled,
                        role = Role.Checkbox,
                        onValueChange = onOverwriteExistingChange
                    )
                    .padding(vertical = 2.dp)
            ) {
                Checkbox(
                    checked = overwriteExisting,
                    onCheckedChange = null,
                    enabled = controlsEnabled,
                    colors = CheckboxDefaults.colors(checkedColor = colors.accent)
                )
                Spacer(Modifier.width(6.dp))
                Text(
                    text = "Substituir se existir",
                    color = if (controlsEnabled) colors.text else colors.textMuted,
                    fontSize = 12.sp
                )
            }

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                OutlinedButton(
                    onClick = onPreview,
                    enabled = !vm.isUploading && (vm.selectedUploadUri != null || vm.selectedUploadUris.isNotEmpty()),
                    border = BorderStroke(1.dp, colors.neutralBorder),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = colors.neutral,
                        contentColor = colors.text,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(Icons.Default.Visibility, contentDescription = null, modifier = Modifier.size(15.dp))
                    Spacer(Modifier.width(6.dp))
                    Text("Pré-visualizar", fontSize = 12.sp)
                }

                if (vm.isUploading) {
                    Button(
                        onClick = { vm.cancelUpload() },
                        colors = ButtonDefaults.buttonColors(
                            containerColor = colors.dangerButton,
                            contentColor = Color.White
                        ),
                        modifier = Modifier.weight(1f)
                    ) {
                        Icon(Icons.Default.Close, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Cancelar Envio", fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                    }
                } else {
                    val hasTargets = vm.checkedTargetKeys.isNotEmpty() || canControl
                    Button(
                        onClick = onUpload,
                        enabled = hasTargets && (vm.selectedUploadUri != null || vm.selectedUploadUris.isNotEmpty()),
                        colors = ButtonDefaults.buttonColors(
                            containerColor = colors.accent,
                            contentColor = colors.accentText,
                            disabledContainerColor = colors.neutral,
                            disabledContentColor = colors.textMuted
                        ),
                        modifier = Modifier.weight(1f)
                    ) {
                        Icon(Icons.Default.Upload, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Enviar para Player", fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                    }
                }
            }

            if (vm.isUploading) {
                LinearProgressIndicator(
                    progress = { (vm.uploadProgress / 100f).coerceIn(0f, 1f) },
                    color = colors.accent,
                    trackColor = colors.divider,
                    modifier = Modifier.fillMaxWidth()
                )
            }

            if (vm.uploadStatusText.isNotBlank()) {
                val statusColor = when {
                    vm.uploadStatusText.startsWith("Falha:", ignoreCase = true) -> colors.danger
                    vm.uploadStatusText.startsWith("Enviada", ignoreCase = true) -> colors.success
                    else -> colors.textSecondary
                }
                Text(
                    text = vm.uploadStatusText,
                    color = statusColor,
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Medium
                )
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RemoteConfigCard(
    vm: VksViewModel,
    canControl: Boolean,
    onShowStartupInfo: () -> Unit
) {
    val colors = VksTheme.colors
    val startupMode = vm.status.startupMode
    val startupBadgeText = when {
        startupMode.equals("Kiosk", ignoreCase = true) -> "Kiosk Ativo"
        startupMode.equals("Task", ignoreCase = true) -> "Área de Trabalho Ativa"
        else -> "Inicialização Desativada"
    }
    val startupBadgeColor = when {
        startupMode.equals("Kiosk", ignoreCase = true) -> colors.success
        startupMode.equals("Task", ignoreCase = true) -> colors.accent
        else -> colors.textMuted
    }
    val startupBadgeBg = when {
        startupMode.equals("Kiosk", ignoreCase = true) -> colors.successTint
        startupMode.equals("Task", ignoreCase = true) -> colors.rowSelected
        else -> colors.neutral
    }

    val isPlaylist = vm.status.playlistMode && !vm.status.loopSingle

    Surface(
        color = colors.panel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Text(
                text = "CONFIGURAÇÕES DO TOTEM",
                color = colors.textMuted,
                fontSize = 11.sp,
                fontWeight = FontWeight.Bold
            )

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = "INICIALIZAÇÃO",
                        color = colors.textSecondary,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold
                    )
                    OutlinedButton(
                        onClick = onShowStartupInfo,
                        border = BorderStroke(1.dp, colors.neutralBorder),
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
                        modifier = Modifier
                            .height(26.dp)
                            .semantics { contentDescription = "Informações de inicialização" }
                    ) {
                        Text("i", fontSize = 11.5.sp, fontWeight = FontWeight.Bold, color = colors.text)
                    }
                }

                Surface(
                    color = startupBadgeBg,
                    shape = RoundedCornerShape(12.dp),
                    border = BorderStroke(1.dp, startupBadgeColor.copy(alpha = 0.35f))
                ) {
                    Text(
                        text = startupBadgeText,
                        color = startupBadgeColor,
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 3.dp)
                    )
                }
            }

            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                FilterChip(
                    selected = startupMode.equals("Normal", ignoreCase = true) ||
                        (!startupMode.equals("Kiosk", true) && !startupMode.equals("Task", true)),
                    onClick = { vm.setStartupMode("Normal") },
                    enabled = canControl,
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = colors.accent,
                        selectedLabelColor = colors.accentText,
                        labelColor = colors.text,
                        disabledLabelColor = colors.textMuted
                    ),
                    label = { Text("Desligado", fontSize = 11.5.sp) }
                )
                FilterChip(
                    selected = startupMode.equals("Kiosk", ignoreCase = true),
                    onClick = { vm.setStartupMode("Kiosk") },
                    enabled = canControl,
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = colors.accent,
                        selectedLabelColor = colors.accentText,
                        labelColor = colors.text,
                        disabledLabelColor = colors.textMuted
                    ),
                    label = { Text("Kiosk", fontSize = 11.5.sp) }
                )
                FilterChip(
                    selected = startupMode.equals("Task", ignoreCase = true),
                    onClick = { vm.setStartupMode("Task") },
                    enabled = canControl,
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = colors.accent,
                        selectedLabelColor = colors.accentText,
                        labelColor = colors.text,
                        disabledLabelColor = colors.textMuted
                    ),
                    label = { Text("Área de Trabalho", fontSize = 11.5.sp) }
                )
            }

            HorizontalDivider(color = colors.divider)

            Text(
                text = "REPETIÇÃO",
                color = colors.textSecondary,
                fontSize = 11.5.sp,
                fontWeight = FontWeight.Bold
            )

            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .selectable(
                            selected = !isPlaylist,
                            enabled = canControl,
                            role = Role.RadioButton,
                            onClick = { vm.setLoopMode(false) }
                        )
                        .padding(vertical = 4.dp)
                ) {
                    RadioButton(
                        selected = !isPlaylist,
                        onClick = null,
                        enabled = canControl,
                        colors = RadioButtonDefaults.colors(
                            selectedColor = colors.accent,
                            unselectedColor = colors.textSecondary,
                            disabledSelectedColor = colors.textMuted,
                            disabledUnselectedColor = colors.textMuted
                        )
                    )
                    Spacer(Modifier.width(6.dp))
                    Text(
                        text = "Repetir o Arquivo Selecionado",
                        color = if (canControl) colors.text else colors.textMuted,
                        fontSize = 12.sp
                    )
                }

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .selectable(
                            selected = isPlaylist,
                            enabled = canControl,
                            role = Role.RadioButton,
                            onClick = { vm.setLoopMode(true) }
                        )
                        .padding(vertical = 4.dp)
                ) {
                    RadioButton(
                        selected = isPlaylist,
                        onClick = null,
                        enabled = canControl,
                        colors = RadioButtonDefaults.colors(
                            selectedColor = colors.accent,
                            unselectedColor = colors.textSecondary,
                            disabledSelectedColor = colors.textMuted,
                            disabledUnselectedColor = colors.textMuted
                        )
                    )
                    Spacer(Modifier.width(6.dp))
                    Text(
                        text = "Repetir Conteúdo da Pasta",
                        color = if (canControl) colors.text else colors.textMuted,
                        fontSize = 12.sp
                    )
                }
            }

            HorizontalDivider(color = colors.divider)

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "ÁUDIO",
                    color = colors.textSecondary,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold
                )

                val audioTint = if (vm.status.isMuted) colors.danger else colors.success
                val audioBg = if (vm.status.isMuted) colors.dangerTint else colors.successTint
                OutlinedButton(
                    onClick = { vm.toggleMute() },
                    enabled = canControl,
                    border = BorderStroke(1.dp, audioTint.copy(alpha = 0.45f)),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = audioBg,
                        contentColor = audioTint,
                        disabledContainerColor = colors.neutral,
                        disabledContentColor = colors.textMuted
                    ),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Icon(
                        imageVector = if (vm.status.isMuted) Icons.AutoMirrored.Filled.VolumeOff else Icons.AutoMirrored.Filled.VolumeUp,
                        contentDescription = null,
                        modifier = Modifier.size(16.dp)
                    )
                    Spacer(Modifier.width(6.dp))
                    Text(
                        text = if (vm.status.isMuted) "Mute" else "Som Ligado",
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SavedPlayersCard(vm: VksViewModel) {
    if (vm.savedTotems.isEmpty()) return
    val colors = VksTheme.colors
    val allChecked = vm.savedTotems.isNotEmpty() &&
        vm.savedTotems.all { vm.checkedTargetKeys.contains(vm.totemKey(it)) }

    Surface(
        color = colors.panel,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(
            modifier = Modifier.padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "VKS PLAYERS (${vm.savedTotems.size})",
                    color = colors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    TextButton(
                        onClick = { vm.toggleAllTargets() },
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp)
                    ) {
                        Text(
                            text = if (allChecked) "Desmarcar" else "Marcar todos",
                            color = colors.accent,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.SemiBold
                        )
                    }
                    IconButton(
                        onClick = { vm.refreshTotemsAvailability() },
                        modifier = Modifier.size(28.dp)
                    ) {
                        Icon(Icons.Default.Refresh, contentDescription = "Verificar disponibilidade", tint = colors.textSecondary, modifier = Modifier.size(16.dp))
                    }
                }
            }

            vm.savedTotems.forEach { entry ->
                val key = vm.totemKey(entry)
                val isCurrentConnected = vm.isConnected && entry.totemId.equals(vm.currentTotemId, ignoreCase = true)
                val isOnline = if (isCurrentConnected) true else vm.totemAvailability[key]
                val borderColor = when {
                    isCurrentConnected -> colors.success
                    isOnline == false -> colors.danger
                    else -> colors.border
                }

                Surface(
                    color = colors.panelAlt,
                    shape = RoundedCornerShape(8.dp),
                    border = BorderStroke(1.dp, borderColor),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 8.dp, vertical = 6.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Checkbox(
                            checked = vm.checkedTargetKeys.contains(key),
                            onCheckedChange = { vm.toggleTargetChecked(entry) },
                            colors = CheckboxDefaults.colors(checkedColor = colors.accent)
                        )
                        Column(modifier = Modifier.weight(1f).padding(horizontal = 4.dp)) {
                            Text(
                                text = entry.totemName.ifBlank { entry.lastKnownIp },
                                color = colors.text,
                                fontSize = 12.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = "${entry.lastKnownIp}:${entry.httpPort}",
                                color = colors.textSecondary,
                                fontSize = 11.sp
                            )
                        }
                        if (isCurrentConnected) {
                            Text(
                                text = "Conectado",
                                color = colors.success,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                modifier = Modifier.padding(end = 6.dp)
                            )
                        } else {
                            OutlinedButton(
                                onClick = { vm.connectSaved(entry) },
                                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 2.dp)
                            ) {
                                Text("Conectar", fontSize = 11.sp)
                            }
                        }
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FooterBar(
    operatorName: String,
    deviceHostname: String,
    tokenValidityText: String,
    onChangeOperatorName: () -> Unit
) {
    val colors = VksTheme.colors
    Surface(
        color = colors.panel,
        border = BorderStroke(1.dp, colors.border),
        modifier = Modifier.fillMaxWidth()
    ) {
        FlowRow(
            modifier = Modifier
                .fillMaxWidth()
                .navigationBarsPadding()
                .padding(horizontal = 14.dp, vertical = 8.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalArrangement = Arrangement.spacedBy(4.dp)
        ) {
            Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(
                    text = "Versão ${AppInfo.APP_VERSION} | ${AppInfo.FOOTER_COPYRIGHT}",
                    color = colors.textMuted,
                    fontSize = 11.sp
                )
                if (tokenValidityText.isNotBlank()) {
                    Text(
                        text = tokenValidityText,
                        color = colors.textSecondary,
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Medium
                    )
                }
            }
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    text = "Operador: $operatorName ($deviceHostname)",
                    color = colors.textSecondary,
                    fontSize = 11.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                TextButton(
                    onClick = onChangeOperatorName,
                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = "Alterar Nome",
                        color = colors.accent,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                }
            }
        }
    }
}
