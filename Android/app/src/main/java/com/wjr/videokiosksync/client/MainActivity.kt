package com.wjr.videokiosksync.client

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.viewmodel.compose.viewModel
import com.wjr.videokiosksync.client.ui.VksViewModel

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

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun VksClientApp(vm: VksViewModel) {
    val colorScheme = if (vm.darkTheme) {
        darkColorScheme(
            primary = Color(0xFF38BDF8),
            background = Color(0xFF191919),
            surface = Color(0xFF202020),
            surfaceVariant = Color(0xFF262626)
        )
    } else {
        lightColorScheme(
            primary = Color(0xFF0284C7),
            background = Color(0xFFF7F7F5),
            surface = Color(0xFFFFFFFF),
            surfaceVariant = Color(0xFFF0F0EC)
        )
    }

    var showRenameTotemDialog by remember { mutableStateOf(false) }
    var showRenameOpDialog by remember { mutableStateOf(false) }
    var showFolderDialog by remember { mutableStateOf(false) }
    var playImmediately by remember { mutableStateOf(true) }
    var overwriteExisting by remember { mutableStateOf(true) }

    val filePicker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) {
            vm.uploadFile(uri, playImmediately, overwriteExisting)
        }
    }

    MaterialTheme(colorScheme = colorScheme) {
        Scaffold(
            topBar = {
                TopAppBar(
                    title = {
                        Column {
                            Text(vm.totemName, fontSize = 16.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            Text("Controle de forma remota o VKS Player", fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    },
                    actions = {
                        if (vm.isConnected && !vm.isObserverMode) {
                            IconButton(onClick = { showRenameTotemDialog = true }) {
                                Icon(Icons.Default.Edit, contentDescription = "Identificação do VKS Player")
                            }
                        }
                        IconButton(onClick = { vm.toggleTheme() }) {
                            Icon(if (vm.darkTheme) Icons.Default.LightMode else Icons.Default.DarkMode, contentDescription = "Tema")
                        }
                        TextButton(onClick = {
                            vm.showPairingSheet = true
                            vm.scanNetwork()
                        }) {
                            Text("Conectar / Parear", fontWeight = FontWeight.SemiBold)
                        }
                    }
                )
            },
            bottomBar = {
                Surface(tonalElevation = 2.dp) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .navigationBarsPadding()
                            .padding(horizontal = 16.dp, vertical = 8.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(
                            text = "Versão 1.0 | WJR 2026",
                            fontSize = 10.5.sp,
                            modifier = Modifier.alpha(0.55f)
                        )
                        TextButton(
                            onClick = { showRenameOpDialog = true },
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 0.dp)
                        ) {
                            Text("Operador: ${vm.operatorName}", fontSize = 11.sp)
                        }
                    }
                }
            }
        ) { innerPadding ->
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(innerPadding)
                    .verticalScroll(rememberScrollState())
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                // Status & Session Actions
                Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceVariant)) {
                    Row(
                        modifier = Modifier.fillMaxWidth().padding(12.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(vm.connectionLabel, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                        if (vm.isConnected) {
                            Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                if (!vm.isObserverMode) {
                                    OutlinedButton(onClick = { vm.disconnectSessionOnly() }, contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)) {
                                        Text("Desconectar", fontSize = 11.sp)
                                    }
                                }
                                Button(
                                    onClick = { vm.unpairCurrent() },
                                    colors = ButtonDefaults.buttonColors(containerColor = MaterialTheme.colorScheme.error),
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) {
                                    Text("Desparear", fontSize = 11.sp)
                                }
                            }
                        }
                    }
                }

                vm.offlineBanner?.let { msg ->
                    Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.errorContainer)) {
                        Text(msg, modifier = Modifier.padding(12.dp), fontSize = 12.sp)
                    }
                }

                vm.observerBanner?.let { msg ->
                    Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.tertiaryContainer)) {
                        Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                            Text(msg, fontSize = 12.sp)
                            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                Button(onClick = { vm.assumeControl() }) { Text("Assumir Controle", fontSize = 11.sp) }
                                OutlinedButton(onClick = { vm.forceUnlock() }) { Text("Forçar Liberação", fontSize = 11.sp) }
                            }
                        }
                    }
                }

                val canControl = vm.isConnected && !vm.isObserverMode

                // Media Player & Playlist Card (mesmo contexto)
                Card {
                    Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                            Text("EM REPRODUÇÃO NO TOTEM", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                            Text(if (vm.status.isPlaying) "REPRODUZINDO" else "PAUSADO", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                        }
                        Text(
                            text = vm.status.currentFileName.ifBlank { "Nenhuma mídia em reprodução" },
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val prog = if (vm.status.durationSeconds > 0) {
                            (vm.status.positionSeconds / vm.status.durationSeconds).toFloat().coerceIn(0f, 1f)
                        } else 0f
                        LinearProgressIndicator(progress = { prog }, modifier = Modifier.fillMaxWidth())
                        Text("${vm.status.positionText} / ${vm.status.durationText}", fontSize = 11.sp)

                        // Universal Icon-Only Controls
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceEvenly
                        ) {
                            IconButton(onClick = { vm.sendControl("prev") }, enabled = canControl) {
                                Icon(Icons.Default.SkipPrevious, contentDescription = "Anterior")
                            }
                            FilledIconButton(
                                onClick = { vm.sendControl(if (vm.status.isPlaying) "pause" else "play") },
                                enabled = canControl
                            ) {
                                Icon(if (vm.status.isPlaying) Icons.Default.Pause else Icons.Default.PlayArrow, contentDescription = "Reproduzir / Pausar")
                            }
                            IconButton(onClick = { vm.sendControl("stop") }, enabled = canControl) {
                                Icon(Icons.Default.Stop, contentDescription = "Parar")
                            }
                            IconButton(onClick = { vm.sendControl("next") }, enabled = canControl) {
                                Icon(Icons.Default.SkipNext, contentDescription = "Próximo")
                            }
                            IconButton(onClick = { vm.toggleMute() }, enabled = canControl) {
                                Icon(if (vm.status.isMuted) Icons.Default.VolumeOff else Icons.Default.VolumeUp, contentDescription = "Som")
                            }
                        }

                        HorizontalDivider()

                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                            Text(vm.currentFolder, fontSize = 11.sp, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                            TextButton(onClick = { showFolderDialog = true }, enabled = canControl) { Text("Alterar Pasta", fontSize = 11.sp) }
                            IconButton(onClick = { vm.refreshFiles() }, enabled = vm.isConnected) {
                                Icon(Icons.Default.Refresh, contentDescription = "Atualizar")
                            }
                        }

                        // Playlist dinâmica (até 10 linhas com scroll)
                        Box(modifier = Modifier.fillMaxWidth().heightIn(min = 110.dp, max = 280.dp)) {
                            if (vm.mediaFiles.isEmpty()) {
                                Text("Nenhum arquivo listado.", fontSize = 12.sp, modifier = Modifier.padding(8.dp))
                            } else {
                                LazyColumn {
                                    items(vm.mediaFiles) { item ->
                                        Row(
                                            modifier = Modifier
                                                .fillMaxWidth()
                                                .clickable(enabled = canControl) { vm.selectMedia(item.fileName) }
                                                .padding(vertical = 6.dp, horizontal = 4.dp),
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Icon(
                                                if (item.isImage) Icons.Default.Image else Icons.Default.Movie,
                                                contentDescription = null,
                                                modifier = Modifier.size(18.dp)
                                            )
                                            Spacer(Modifier.width(8.dp))
                                            Text(item.fileName, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis, fontSize = 13.sp)
                                            Text(item.sizeFormatted, fontSize = 11.sp, modifier = Modifier.padding(horizontal = 6.dp))
                                            IconButton(onClick = { vm.deleteMedia(item.fileName) }, enabled = canControl, modifier = Modifier.size(28.dp)) {
                                                Icon(Icons.Default.Delete, contentDescription = "Apagar", modifier = Modifier.size(16.dp))
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // Upload Card
                Card {
                    Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text("ENVIAR NOVA MÍDIA PARA O TOTEM", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = playImmediately, onCheckedChange = { playImmediately = it })
                            Text("Reproduzir imediatamente", fontSize = 12.sp)
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = overwriteExisting, onCheckedChange = { overwriteExisting = it })
                            Text("Substituir se existir", fontSize = 12.sp)
                        }
                        Button(
                            onClick = { filePicker.launch(arrayOf("video/*", "image/*")) },
                            enabled = canControl && !vm.isUploading,
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Icon(Icons.Default.Upload, contentDescription = null)
                            Spacer(Modifier.width(8.dp))
                            Text("Selecionar Vídeo/Imagem e Enviar")
                        }
                        if (vm.isUploading) {
                            LinearProgressIndicator(progress = { vm.uploadProgress / 100f }, modifier = Modifier.fillMaxWidth())
                        }
                        if (vm.uploadStatusText.isNotBlank()) {
                            Text(vm.uploadStatusText, fontSize = 12.sp)
                        }
                    }
                }

                // Remote Config Card
                Card {
                    Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text("CONFIGURAÇÕES DO TOTEM", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                        Text("Inicialização:", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            FilterChip(selected = vm.status.startupMode.equals("Normal", true), onClick = { vm.setStartupMode("Normal") }, enabled = canControl, label = { Text("Desligado", fontSize = 11.sp) })
                            FilterChip(selected = vm.status.startupMode.equals("Kiosk", true), onClick = { vm.setStartupMode("Kiosk") }, enabled = canControl, label = { Text("Kiosk", fontSize = 11.sp) })
                            FilterChip(selected = vm.status.startupMode.equals("Task", true), onClick = { vm.setStartupMode("Task") }, enabled = canControl, label = { Text("Área Trab.", fontSize = 11.sp) })
                        }
                        Text("Repetição:", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            FilterChip(selected = !vm.status.playlistMode, onClick = { vm.setLoopMode(false) }, enabled = canControl, label = { Text("Arquivo Atual", fontSize = 11.sp) })
                            FilterChip(selected = vm.status.playlistMode, onClick = { vm.setLoopMode(true) }, enabled = canControl, label = { Text("Toda a Pasta", fontSize = 11.sp) })
                        }
                    }
                }
            }
        }
    }

    if (vm.showPairingSheet) {
        PairingDialogModal(vm)
    }

    if (showRenameTotemDialog) {
        var text by remember { mutableStateOf(vm.totemName) }
        AlertDialog(
            onDismissRequest = { showRenameTotemDialog = false },
            title = { Text("Identificação do VKS Player") },
            text = {
                OutlinedTextField(
                    value = text,
                    onValueChange = { text = it },
                    label = { Text("Ex: Localização da Tela (11° - Recepção)") },
                    singleLine = true
                )
            },
            confirmButton = {
                Button(onClick = { vm.renameTotem(text); showRenameTotemDialog = false }) { Text("Salvar") }
            },
            dismissButton = {
                TextButton(onClick = { showRenameTotemDialog = false }) { Text("Cancelar") }
            }
        )
    }

    if (showRenameOpDialog) {
        var text by remember { mutableStateOf(vm.operatorName) }
        AlertDialog(
            onDismissRequest = { showRenameOpDialog = false },
            title = { Text("Identificação do Operador") },
            text = {
                OutlinedTextField(value = text, onValueChange = { text = it }, label = { Text("Seu nome no Player") }, singleLine = true)
            },
            confirmButton = {
                Button(onClick = { vm.updateOperatorName(text); showRenameOpDialog = false }) { Text("Salvar") }
            },
            dismissButton = {
                TextButton(onClick = { showRenameOpDialog = false }) { Text("Cancelar") }
            }
        )
    }

    if (showFolderDialog) {
        var path by remember { mutableStateOf(vm.currentFolder.removePrefix("Pasta: ")) }
        AlertDialog(
            onDismissRequest = { showFolderDialog = false },
            title = { Text("Pasta de Mídias no Totem") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(value = path, onValueChange = { path = it }, label = { Text("Caminho no Totem") }, singleLine = true)
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        OutlinedButton(onClick = { path = "%USERPROFILE%\\Desktop" }) { Text("Desktop", fontSize = 11.sp) }
                        OutlinedButton(onClick = { path = "%USERPROFILE%\\Videos" }) { Text("Videos", fontSize = 11.sp) }
                        OutlinedButton(onClick = { path = "C:\\" }) { Text("C:\\", fontSize = 11.sp) }
                    }
                }
            },
            confirmButton = {
                Button(onClick = { vm.changeRemoteFolder(path); showFolderDialog = false }) { Text("Aplicar") }
            },
            dismissButton = {
                TextButton(onClick = { showFolderDialog = false }) { Text("Cancelar") }
            }
        )
    }

    vm.toastMessage?.let { msg ->
        AlertDialog(
            onDismissRequest = { vm.toastMessage = null },
            title = { Text("Aviso") },
            text = { Text(msg) },
            confirmButton = { Button(onClick = { vm.toastMessage = null }) { Text("OK") } }
        )
    }
}

@Composable
private fun PairingDialogModal(vm: VksViewModel) {
    var manualHost by remember { mutableStateOf("") }
    var pin by remember { mutableStateOf("") }

    AlertDialog(
        onDismissRequest = { vm.showPairingSheet = false },
        title = { Text("Conectar / Parear Totem") },
        text = {
            Column(modifier = Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                if (vm.savedTotems.isNotEmpty()) {
                    Text("ÚLTIMOS ACESSOS (FAVORITOS)", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                    vm.savedTotems.take(5).forEach { entry ->
                        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                            IconButton(onClick = { vm.toggleFavorite(entry) }, modifier = Modifier.size(28.dp)) {
                                Icon(
                                    if (entry.isFavorite) Icons.Default.Star else Icons.Default.StarBorder,
                                    contentDescription = "Favoritar",
                                    tint = if (entry.isFavorite) Color(0xFFEAB308) else LocalContentColor.current
                                )
                            }
                            Column(modifier = Modifier.weight(1f).clickable { vm.connectSaved(entry) }.padding(horizontal = 4.dp)) {
                                Text(entry.totemName, fontWeight = FontWeight.SemiBold, fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(entry.lastKnownIp, fontSize = 11.sp)
                            }
                            IconButton(onClick = { vm.removeSaved(entry) }, modifier = Modifier.size(28.dp)) {
                                Icon(Icons.Default.Delete, contentDescription = "Remover", modifier = Modifier.size(16.dp))
                            }
                        }
                    }
                }

                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                    Text("TOTENS NA REDE LOCAL", fontSize = 11.sp, fontWeight = FontWeight.Bold)
                    TextButton(onClick = { vm.scanNetwork() }, enabled = !vm.isScanning) { Text("Buscar") }
                }
                if (vm.scanMessage.isNotBlank()) Text(vm.scanMessage, fontSize = 11.sp)
                vm.discoveredTotems.forEach { t ->
                    OutlinedButton(
                        onClick = { manualHost = "${t.ipAddress}:${t.httpPort}" },
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Text("${t.totemName} (${t.ipAddress})", maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }

                OutlinedTextField(
                    value = manualHost,
                    onValueChange = { manualHost = it },
                    label = { Text("IP / Hostname (opcional)") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
                OutlinedTextField(
                    value = pin,
                    onValueChange = { if (it.length <= 6 && it.all { c -> c.isDigit() }) pin = it },
                    label = { Text("PIN de 6 dígitos") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
                vm.pairingError?.let { err ->
                    Text(err, color = MaterialTheme.colorScheme.error, fontSize = 12.sp)
                }
            }
        },
        confirmButton = {
            Button(onClick = { vm.pairAndConnect(manualHost, pin) }, enabled = !vm.isConnecting) {
                Text(if (vm.isConnecting) "Conectando..." else "Conectar / Parear")
            }
        },
        dismissButton = {
            TextButton(onClick = { vm.showPairingSheet = false }) { Text("Fechar") }
        }
    )
}
