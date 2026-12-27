# VKS Player Android TV — Stage 1 Parity Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Trazer o módulo `Android/player-tv` para paridade funcional e de protocolo com o VKS Player Windows (`v1.1.5.271226`), mantendo a experiência híbrida (Android TV D-Pad + tablet/celular touch) e "abrir e deixar rodar" sem digitação na TV.

**Architecture:** Evolução incremental dentro do módulo Gradle `:player-tv` já existente (Kotlin + Compose + Media3 ExoPlayer + Coil + servidor HTTPS embutido). Cada subsistema novo (`AuditLogger`, `PlaylistRulesStore`, `ScheduledAlertStore`, `AlertQueueManager`, `QrCodeGenerator`) vive em `core/` com testes unitários JVM independentes, conectado ao `ApiRouter` e à `MainActivity` na reta final.

**Tech Stack:** Kotlin 2.0, Jetpack Compose BOM 2024.10.01, `androidx.tv:tv-material:1.0.0`, Media3 ExoPlayer 1.4.1, Coil 2.7.0, JUnit 4 + Coroutines Test + `org.json`.

**Spec:** [2026-12-27-vks-player-tv-parity-design.md](../specs/2026-12-27-vks-player-tv-parity-design.md)

## Global Constraints

- Módulo alvo: `Android/player-tv` (`minSdk = 26`, `compileSdk = 35`, `targetSdk = 35`).
- Versão de contrato: `AppInfo.VERSION = "1.1.5.271226"`, `AppInfo.DISPLAY_VERSION = "v1.1.5.1226"`.
- Zero dependências externas novas (QR Code em Kotlin puro, ISO 18004 versões 1–10 ECC M, modo Byte UTF-8).
- Escrita atômica (`.tmp` + rename/replace) em `player_settings.json`, `paired_clients.json`, `playlist_rules.json` e `scheduled_alerts.json`.
- Não adicionar `CATEGORY_HOME` nem Central de Permissões nesta Etapa 1 (reservados à Etapa 2).
- Não alterar `Remote/` (Windows) nem `Android/app` (Cliente móvel).
- Não exibir popups de erro bloqueantes sobre vídeo em reprodução.

## Review Focus

- **Lockout de pareamento (`HTTP 429`):** após 5 falhas do mesmo IP, `/api/pair` deve retornar `429` com header `Retry-After: 120` (e não `401`).
- **Agendamento de mídia cruzando meia-noite:** faixa `22:00`–`06:00` deve retornar ativa às `23:30` e `04:00`, e inativa às `12:00`.
- **Upload sem espaço em disco (`HTTP 507`):** quando `contentLength + 256 MB` exceder espaço livre, `/api/media/upload` deve rejeitar antes de criar arquivo `.part`.
- **Alerta `fullscreen` durante reprodução:** deve pausar o vídeo/slide de imagem e retomar automaticamente ao expirar ou ser limpo por `DELETE /api/control/alert`.
- **CSV Injection na auditoria:** campos iniciados por `=`, `+`, `-`, `@` ou `\t` devem receber prefixo `'` no arquivo `.csv`.

## File Structure

- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/AppInfo.kt` — versão `1.1.5.271226`, constantes de imagem/alerta/upload e `isValidFixedPassword` (6–12 chars + símbolos).
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/model/Models.kt` — `PairedClientInfo` (`clientId`, `lastSeenAt`, `lastIp`), `MediaScheduleRule`, `MediaItem` expandido, `EmergencyAlertRequest`, `AuditLogEntry`, `StatusResponse` completo.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/data/PlayerConfig.kt` — `discoveryProofKey`, `imageDisplaySeconds`, `imageDurations`, `folderHistory`, `rotationDegrees`, flags de update, escrita atômica.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PairingService.kt` — `listPairedClients`, `revokeClientById`, `touchClient`, `computeProofHmac`, exposição de erro de lockout.
- **Create:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AuditLogger.kt` — log diário JSONL/CSV (UTF-8, `;`, proteção CSV injection, retenção 15 dias).
- **Create:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistRulesStore.kt` — persistência atômica de `Order`, `Disabled`, `Schedules` e `isScheduleActiveAt`.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistManager.kt` — aplicação de ordem, filtro de desabilitados/agendamentos na navegação automática e `reloadRules`.
- **Create:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/ScheduledAlertStore.kt` — persistência atômica de alertas agendados (máx. 14 dias, UTC, `popDueAlerts`).
- **Create:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AlertQueueManager.kt` — fila FIFO com prioridade `critical`, expiração por `durationSeconds`.
- **Create:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/QrCodeGenerator.kt` — gerador QR Code ISO 18004 puro (versões 1–10 ECC M) + bitmap Android com quiet zone 4.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlayerController.kt` — callbacks para alertas, reload de regras, `openKiosk`, `openStandby`, `restartApp`.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/EmbeddedHttpServer.kt` — suporte a headers extras na resposta (`Retry-After`, `Accept-Ranges`, `Content-Range`, `206 Partial Content`) e helper `writeRangeFileResponse`.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/ApiRouter.kt` — todos os novos endpoints, `429`, `507`, `Range` em `/api/media/file`, `ProofHmac`, `StatusResponse` completo e logs de auditoria.
- **Modify:** `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/MainActivity.kt` — overlays `ticker`/`fullscreen` com relógio/data e QR offline, pausa/retomada de vídeo em alerta fullscreen, QR Code híbrido no Standby, `rotationDegrees` persistida, `FileObserver`, polling de alertas agendados, erro de mídia logado na auditoria e reinício limpo via `/api/control/restart`.
- **Tests:** `PairingServiceTest.kt` (modify), `AuditLoggerTest.kt` (create), `PlaylistRulesStoreTest.kt` (create), `ScheduledAlertStoreTest.kt` (create), `AlertQueueManagerTest.kt` (create), `QrCodeGeneratorTest.kt` (create), `ApiRouterIntegrationTest.kt` (modify).

---

### Task 1: Versão, Modelos, Config Atômica e Segurança `v1.1.5`

**Files:**
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/AppInfo.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/model/Models.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/data/PlayerConfig.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PairingService.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/PairingServiceTest.kt`

**Interfaces:**
- Produces:
  - `AppInfo.VERSION = "1.1.5.271226"`, `AppInfo.DISPLAY_VERSION = "v1.1.5.1226"`
  - `AppInfo.MIN_IMAGE_DURATION_SECONDS = 5`, `AppInfo.MAX_IMAGE_DURATION_SECONDS = 45`
  - `AppInfo.UPLOAD_MIN_FREE_BYTES = 256L * 1024L * 1024L`
  - `AppInfo.isValidFixedPassword(password: String?): Pair<Boolean, String?>` (6–12 chars: ASCII letters, digits, `@#$%_-=!.*+?&`; blocks all-same, 3+ seq, repeated blocks, repeated pairs)
  - `PlayerConfig`: `discoveryProofKey`, `imageDisplaySeconds`, `imageDurations`, `folderHistory`, `rotationDegrees`, `autoCheckUpdates`, `autoInstallOffHours`, `autoInstallTime`, `getImageDurationSeconds(fileName: String): Int`, `updateImageDurations(map: Map<String, Int>)`, `addFolderToHistory(path: String)`
  - `PairingService.listPairedClients(currentToken: String?): List<TrustedClientSummary>`
  - `PairingService.revokeClientById(clientId: String): Pair<Boolean, String?>`
  - `PairingService.computeProofHmac(totemId: String, nonce: String): String`
  - `PairingService.isLockoutError(error: String?): Boolean`
  - `MediaScheduleRule`, `EmergencyAlertRequest`, `AuditLogEntry`, `TrustedClientSummary`

- [ ] **Step 1: Atualizar `PairingServiceTest.kt` com testes para a nova política de senha fixa (6–12 chars + símbolos), `clientId`, `listPairedClients`, `revokeClientById`, `computeProofHmac` e lockout após 5 falhas**

```kotlin
@Test
fun fixedPasswordPolicyAllowsSymbolsAndRejectsWeakPatterns() {
    assertTrue(AppInfo.isValidFixedPassword("Vks@2026").first)
    assertTrue(AppInfo.isValidFixedPassword("48291057").first)
    assertFalse(AppInfo.isValidFixedPassword("12345").first)
    assertFalse(AppInfo.isValidFixedPassword("abc123").first)
    assertFalse(AppInfo.isValidFixedPassword("12121212").first)
    assertFalse(AppInfo.isValidFixedPassword("11223344").first)
    assertFalse(AppInfo.isValidFixedPassword("aaaaaa").first)
    assertFalse(AppInfo.isValidFixedPassword("Vks 2026").first)
}

@Test
fun lockoutAfterFiveInvalidPinsAndTrustedClientManagement() {
    val tempDir = Files.createTempDirectory("vks_tv_lock_test").toFile()
    try {
        val cfg = PlayerConfig(tempDir, tempDir.resolve("media"))
        val pairing = PairingService(cfg)
        repeat(5) {
            val (ok, _, err) = pairing.validatePinAndPair("0000", "Bad", "10.0.0.9")
            assertFalse(ok)
            if (it == 4) assertNotNull(err)
        }
        val (lockedOk, _, lockedErr) = pairing.validatePinAndPair(pairing.getCurrentPin(), "Bad", "10.0.0.9")
        assertFalse(lockedOk)
        assertTrue(pairing.isLockoutError(lockedErr))

        val (ok1, tok1, _) = pairing.validatePinAndPair(pairing.getCurrentPin(), "Op1", "10.0.0.10")
        assertTrue(ok1)
        val clients = pairing.listPairedClients(tok1)
        assertEquals(1, clients.size)
        assertTrue(clients[0].isCurrent)
        assertTrue(pairing.revokeClientById(clients[0].clientId).first)
        assertTrue(pairing.listPairedClients(tok1).isEmpty())

        val hmac = pairing.computeProofHmac(cfg.totemId, "abc123")
        assertEquals(64, hmac.length)
    } finally {
        tempDir.deleteRecursively()
    }
}
```

- [ ] **Step 2: Rodar o teste para confirmar que falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.PairingServiceTest" --console=plain`
Expected: FAIL (novos símbolos/métodos ainda não existem).

- [ ] **Step 3: Implementar as atualizações em `AppInfo.kt`, `Models.kt`, `PlayerConfig.kt` (escrita atômica via `.tmp` + rename) e `PairingService.kt`**

Portar a validação de `isValidFixedPassword` de `Shared/AppInfo.cs`, `computeProofHmac` usando `javax.crypto.Mac` (`HmacSHA256`), e atualizar `lastSeenAt`/`lastIp` ao validar token.

- [ ] **Step 4: Rodar `PairingServiceTest` e confirmar que passa**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.PairingServiceTest" --console=plain`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/AppInfo.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/model/Models.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/data/PlayerConfig.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PairingService.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/PairingServiceTest.kt
git commit -m "feat(player-tv): align v1.1.5 security, config and pairing models"
```

---

### Task 2: `AuditLogger` (JSONL/CSV + retenção 15 dias)

**Files:**
- Create: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AuditLogger.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/AuditLoggerTest.kt`

**Interfaces:**
- Produces:
  - `class AuditLogger(private val logsDir: File, private val retentionDays: Int = 15)`
  - `fun log(eventType: String, actor: String?, ip: String?, detail: String, result: String = "OK", target: String? = null, sizeBytes: Long = 0L, clientVersion: String? = null, authMethod: String? = null)`
  - `fun log(entry: AuditLogEntry)`
  - `fun readRecent(limit: Int = 100): List<AuditLogEntry>`
  - `fun cleanupOldLogs(referenceDate: LocalDate = LocalDate.now()): Int`

- [ ] **Step 1: Escrever `AuditLoggerTest.kt` (gravação JSONL/CSV, ordem mais recente primeiro, limite clampado `1..500`, escape contra CSV injection `=`, `+`, `-`, `@`, `\t`, limpeza > 15 dias)**

```kotlin
@Test
fun logsJsonlAndCsvEscapesFormulasAndCleansExpiredFiles() {
    val dir = Files.createTempDirectory("vks_tv_audit").toFile()
    try {
        val logger = AuditLogger(dir, retentionDays = 15)
        logger.log("UPLOAD", "Op1", "10.0.0.2", "=cmd|' /C calc'!A0", target = "demo.mp4", sizeBytes = 42)
        val entries = logger.readRecent(10)
        assertEquals(1, entries.size)
        assertEquals("UPLOAD", entries[0].eventType)

        val csvFile = dir.listFiles()!!.first { it.name.endsWith(".csv") }
        val csvText = csvFile.readText(Charsets.UTF_8)
        assertTrue(csvText.contains("'=cmd"))

        val oldFile = File(dir, "vks-audit-2020-01-01.jsonl").apply { writeText("{}\n") }
        val removed = logger.cleanupOldLogs()
        assertEquals(1, removed)
        assertFalse(oldFile.exists())
    } finally {
        dir.deleteRecursively()
    }
}
```

- [ ] **Step 2: Rodar o teste e confirmar falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.AuditLoggerTest" --console=plain`
Expected: FAIL.

- [ ] **Step 3: Implementar `AuditLogger.kt` espelhando `Player/AuditLogger.cs` (separador `;`, UTF-8, `CsvEscape`)**

- [ ] **Step 4: Rodar `AuditLoggerTest` e confirmar sucesso**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.AuditLoggerTest" --console=plain`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AuditLogger.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/AuditLoggerTest.kt
git commit -m "feat(player-tv): add daily JSONL/CSV audit logger with 15-day retention"
```

---

### Task 3: `PlaylistRulesStore` e Evolução do `PlaylistManager`

**Files:**
- Create: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistRulesStore.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistManager.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/PlaylistRulesStoreTest.kt`

**Interfaces:**
- Consumes: `MediaScheduleRule`, `MediaItem` (Task 1)
- Produces:
  - `class PlaylistRulesStore(private val rulesFile: File)`
  - `fun setOrder(folderPath: String, orderedFileNames: List<String>)`, `fun getOrder(folderPath: String): List<String>`
  - `fun setDisabled(folderPath: String, fileName: String, disabled: Boolean)`, `fun isDisabled(folderPath: String, fileName: String): Boolean`
  - `fun setSchedule(folderPath: String, fileName: String, rule: MediaScheduleRule?)`, `fun getSchedule(folderPath: String, fileName: String): MediaScheduleRule?`
  - `fun isScheduleActiveAt(rule: MediaScheduleRule?, localNow: LocalDateTime): Boolean`
  - `fun isMediaActiveAt(folderPath: String, fileName: String, localNow: LocalDateTime): Boolean`
  - `fun applyOrder(folderPath: String, files: List<File>): List<File>`
  - `PlaylistManager(initialFolderPath: String, private val rulesStore: PlaylistRulesStore? = null)` com `reloadRules()`, `nextPlayable()`, `previousPlayable()`, e `getMediaItems()` preenchendo `isDisabled`, `orderIndex`, `schedule`, `isCurrentlyScheduled`.

- [ ] **Step 1: Escrever `PlaylistRulesStoreTest.kt` cobrindo ordem customizada, toggle `disabled`, data início/fim, dias da semana e janela cruzando meia-noite (`22:00`–`06:00`)**

```kotlin
@Test
fun midnightWrapScheduleAndOrderWork() {
    val dir = Files.createTempDirectory("vks_tv_rules").toFile()
    try {
        val store = PlaylistRulesStore(File(dir, "playlist_rules.json"))
        val rule = MediaScheduleRule(enabled = true, startTime = "22:00", endTime = "06:00", daysOfWeek = listOf(0, 1, 2, 3, 4, 5, 6))
        assertTrue(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 23, 30)))
        assertTrue(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 4, 0)))
        assertFalse(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 12, 0)))

        val f1 = File(dir, "a.mp4").apply { writeText("1") }
        val f2 = File(dir, "b.mp4").apply { writeText("2") }
        store.setOrder(dir.absolutePath, listOf("b.mp4", "a.mp4"))
        store.setDisabled(dir.absolutePath, "a.mp4", true)

        val pm = PlaylistManager(dir.absolutePath, store)
        val items = pm.getMediaItems()
        assertEquals("b.mp4", items[0].fileName)
        assertTrue(items[1].isDisabled)
        assertEquals("b.mp4", pm.nextPlayable()?.name)
    } finally {
        dir.deleteRecursively()
    }
}
```

- [ ] **Step 2: Rodar o teste e confirmar falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.PlaylistRulesStoreTest" --console=plain`
Expected: FAIL.

- [ ] **Step 3: Implementar `PlaylistRulesStore.kt` (escrita atômica) e atualizar `PlaylistManager.kt` mantendo retrocompatibilidade quando `rulesStore == null`**

- [ ] **Step 4: Rodar `PlaylistRulesStoreTest` e confirmar sucesso**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.PlaylistRulesStoreTest" --console=plain`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistRulesStore.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlaylistManager.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/PlaylistRulesStoreTest.kt
git commit -m "feat(player-tv): add playlist rules store and schedule filtering"
```

---

### Task 4: `ScheduledAlertStore` e `AlertQueueManager`

**Files:**
- Create: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/ScheduledAlertStore.kt`
- Create: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AlertQueueManager.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/ScheduledAlertStoreTest.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/AlertQueueManagerTest.kt`

**Interfaces:**
- Consumes: `EmergencyAlertRequest` (Task 1)
- Produces:
  - `class ScheduledAlertStore(private val storeFile: File)` com `addOrUpdate(alert: EmergencyAlertRequest): Pair<Boolean, String?>`, `remove(alertId: String): Boolean`, `listAll(): List<EmergencyAlertRequest>`, `popDueAlerts(utcNow: Instant = Instant.now()): List<EmergencyAlertRequest>` (limite `MAX_SCHEDULE_DAYS = 14`).
  - `class AlertQueueManager()` com `enqueue(alert: EmergencyAlertRequest): EmergencyAlertRequest` (FIFO para `info`/`warning`; `critical`/`priority > 0` fura fila e ativa imediatamente), `clearActive(): EmergencyAlertRequest?`, `tick(nowMs: Long): EmergencyAlertRequest?`, `activeAlert: EmergencyAlertRequest?`, `queuedAlerts(): List<EmergencyAlertRequest>`.

- [ ] **Step 1: Escrever `ScheduledAlertStoreTest.kt` e `AlertQueueManagerTest.kt`**

Validar: limite de 14 dias rejeitando data futura > 14d; `popDueAlerts` retorna apenas vencidos e remove do arquivo; FIFO normal; `critical` interrompe `info` ativo; expiração por `durationSeconds`.

- [ ] **Step 2: Rodar os testes e confirmar falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*Alert*Test" --console=plain`
Expected: FAIL.

- [ ] **Step 3: Implementar `ScheduledAlertStore.kt` e `AlertQueueManager.kt`**

- [ ] **Step 4: Rodar os testes e confirmar sucesso**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*Alert*Test" --console=plain`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/ScheduledAlertStore.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/AlertQueueManager.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/ScheduledAlertStoreTest.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/AlertQueueManagerTest.kt
git commit -m "feat(player-tv): add scheduled alerts store and priority queue manager"
```

---

### Task 5: `QrCodeGenerator` (Kotlin puro ISO 18004)

**Files:**
- Create: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/QrCodeGenerator.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/QrCodeGeneratorTest.kt`

**Interfaces:**
- Produces:
  - `object QrCodeGenerator`:
    - `fun isSupportedUrl(text: String?): Pair<Boolean, String?>`
    - `fun encodeMatrix(text: String): Array<BooleanArray>?` (versões 1–10, ECC M, modo Byte UTF-8)
    - `fun buildStandbyQrUrl(ip: String, port: Int, totemId: String, totemName: String, certFingerprint: String): String`
    - `fun createBitmap(text: String, targetSizePx: Int): android.graphics.Bitmap?` (quiet zone = 4 módulos)

- [ ] **Step 1: Escrever `QrCodeGeneratorTest.kt` (matriz válida para URL curta, rejeição > 213 bytes, formato da URL híbrida do Standby com query params codificados)**

```kotlin
@Test
fun encodesMatrixAndBuildsStandbyUrl() {
    val url = QrCodeGenerator.buildStandbyQrUrl("192.168.1.50", 48899, "id-1", "TV Recepção", "abcd")
    assertTrue(url.startsWith("https://192.168.1.50:48899/pair?"))
    assertTrue(url.contains("totemId=id-1"))
    assertTrue(url.contains("fp=abcd"))

    val matrix = QrCodeGenerator.encodeMatrix(url)
    assertNotNull(matrix)
    assertTrue(matrix!!.size in 21..57)
    assertEquals(matrix.size, matrix[0].size)

    assertFalse(QrCodeGenerator.isSupportedUrl("ftp://invalid").first)
    assertFalse(QrCodeGenerator.isSupportedUrl("https://a.com/" + "x".repeat(220)).first)
}
```

- [ ] **Step 2: Rodar o teste e confirmar falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.QrCodeGeneratorTest" --console=plain`
Expected: FAIL.

- [ ] **Step 3: Implementar `QrCodeGenerator.kt` portando `Shared/QrCodeGenerator.cs` fielmente**

- [ ] **Step 4: Rodar `QrCodeGeneratorTest` e confirmar sucesso**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.QrCodeGeneratorTest" --console=plain`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/QrCodeGenerator.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/QrCodeGeneratorTest.kt
git commit -m "feat(player-tv): port pure-Kotlin ISO 18004 QR code generator"
```

---

### Task 6: Paridade Completa do `EmbeddedHttpServer` e `ApiRouter`

**Files:**
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlayerController.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/EmbeddedHttpServer.kt`
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/ApiRouter.kt`
- Test: `Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/ApiRouterIntegrationTest.kt`

**Interfaces:**
- Consumes: `PairingService` (Task 1), `AuditLogger` (Task 2), `PlaylistRulesStore` / `PlaylistManager` (Task 3), `ScheduledAlertStore` / `AlertQueueManager` (Task 4).
- Produces:
  - `ApiRouter` aceita parâmetros opcionais `rulesStore`, `scheduledAlertStore`, `alertQueue`, `auditLogger` (retrocompatível) e `freeSpaceProvider: (File) -> Long` (para testar HTTP `507` no JVM).
  - Endpoints novos/atualizados:
    - `GET /api/info?nonce=...` (`ProofHmac`)
    - `POST /api/pair` (`ProofKey`, HTTP `429` + `Retry-After: 120` no lockout)
    - `GET /api/pair/clients`, `DELETE /api/pair/clients/{clientId}`
    - `GET /api/audit?limit=N`
    - `GET /api/config/updates`, `POST /api/config/updates`
    - `POST /api/config/image-duration`
    - `GET /api/displays`
    - `POST /api/media/order`, `POST /api/media/toggle`, `POST /api/media/schedule`
    - `GET /api/media/file?name=...` com suporte a HTTP `Range` (`206 Partial Content`, `Content-Range`, `Accept-Ranges: bytes`)
    - `POST /api/media/upload` com checagem `tamanho + 256 MB` (`HTTP 507 Insufficient Storage`)
    - `POST /api/control/alert` (validação `Title <= 200`, `Message <= 2000`, `Tags <= 20`), `DELETE /api/control/alert`, `GET /api/control/alerts`, `DELETE /api/control/alerts/{alertId}`
    - `POST /api/control/open-kiosk`, `POST /api/control/open-standby`, `POST /api/control/restart`
    - `GET /api/status` com todos os campos de `Shared/Models.cs` (`IsKioskOpen`, `ImageDisplaySeconds`, `HasFixedPassword`, `CanSetFixedPassword`, `DiskFreeBytes`, `DiskTotalBytes`, `UptimeSeconds`, `DisplayCount`, `SelectedDisplayIndex`, `DisplayResolution`, `FolderEmptyWarning`, `ActiveAlertTitle`, `ActiveAlertMode`, `ScheduledAlertCount`).
  - `PlayerController` ganha métodos com implementação padrão vazia/no-op para não quebrar fakes: `openStandby()`, `showEmergencyAlert(alert)`, `clearEmergencyAlert()`, `getActiveAlert()`, `getQueuedAlerts()`, `reloadPlaylistRules()`, `restartApp()`, `getDisplayResolution()`.

- [ ] **Step 1: Expandir `ApiRouterIntegrationTest.kt` com testes para `429` + `Retry-After`, `ProofHmac`, `/api/pair/clients`, `/api/audit`, `/api/media/order|toggle|schedule`, `Range` (`206`), `507` no upload, `/api/control/alert(s)`, `/api/control/restart` e `/api/status` completo**

- [ ] **Step 2: Rodar `ApiRouterIntegrationTest` e confirmar falha**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --tests "*.ApiRouterIntegrationTest" --console=plain`
Expected: FAIL.

- [ ] **Step 3: Atualizar `PlayerController.kt`, `EmbeddedHttpServer.kt` (headers extras + `206`/`429`/`507` + `writeRangeFileResponse`) e `ApiRouter.kt` (todos os endpoints + auditoria)**

- [ ] **Step 4: Rodar toda a suíte unitária do `:player-tv`**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest --console=plain`
Expected: PASS (todos os testes verdes).

- [ ] **Step 5: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/core/PlayerController.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/EmbeddedHttpServer.kt Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/network/ApiRouter.kt Android/player-tv/src/test/java/com/wjr/videokiosksync/playertv/ApiRouterIntegrationTest.kt
git commit -m "feat(player-tv): complete v1.1.5 API router parity, HTTP Range and 429/507 handling"
```

---

### Task 7: Integração na `MainActivity` (Alertas, QR Standby, Rotação Persistida, `FileObserver` e Reinício)

**Files:**
- Modify: `Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/MainActivity.kt`

**Interfaces:**
- Consumes: `AuditLogger`, `PlaylistRulesStore`, `ScheduledAlertStore`, `AlertQueueManager`, `QrCodeGenerator`, `ApiRouter`, `PlayerController`.

- [ ] **Step 1: Conectar `AuditLogger`, `PlaylistRulesStore`, `ScheduledAlertStore`, `AlertQueueManager` e `FileObserver` no `onCreate` da `MainActivity` (e registrar `MEDIA_PLAY_ERROR` ao pular vídeo corrompido em 2 s)**
- [ ] **Step 2: Implementar persistência de `rotationDegrees` no botão `Girar (...)` e duração por imagem (`config.getImageDurationSeconds(fileName)`) no slide de imagens**
- [ ] **Step 3: Implementar overlays `ticker` (faixa inferior com relógio/data ao vivo + QR opcional, sem pausar vídeo) e `fullscreen` (pausa vídeo/slide ao abrir e retoma automaticamente ao terminar ou limpar), além de botão local no painel admin para dispensar alerta ativo**
- [ ] **Step 4: Adicionar QR Code híbrido gerado via `QrCodeGenerator.buildStandbyQrUrl(...)` na tela de espera (Standby), mantendo layout híbrido D-Pad/touch e margens seguras TV (`40.dp`/`28.dp`)**
- [ ] **Step 5: Implementar `openStandby()`, `restartApp()` (encerra `discoveryService` e `httpServer` antes de relançar `MainActivity` com `FLAG_ACTIVITY_NEW_TASK | FLAG_ACTIVITY_CLEAR_TASK`) e polling de `ScheduledAlertStore.popDueAlerts` a cada 5 s**
- [ ] **Step 6: Compilar APK e rodar todos os testes do `:player-tv`**

Run: `cd Android; .\gradlew.bat :player-tv:testDebugUnitTest :player-tv:assembleDebug --console=plain`
Expected: `BUILD SUCCESSFUL` e APK gerado em `Android/player-tv/build/outputs/apk/debug/player-tv-debug.apk`.

- [ ] **Step 7: Commit**

```powershell
git add Android/player-tv/src/main/java/com/wjr/videokiosksync/playertv/MainActivity.kt
git commit -m "feat(player-tv): wire alerts overlay, standby QR, rotation persistence and FileObserver"
```
