# Design: Paridade do VKS Player para Android TV / Google TV (`player-tv`)

**Data:** 2026-12-27  
**Status:** Rascunho para aprovação  
**Escopo alvo:** `Android/player-tv` (compatível com o VKS Remote `v1.1.5.271226`)

---

## 1. Intenção e Porquê

Evoluir o módulo existente `Android/player-tv` (hoje em `v1.0.0`) para alcançar paridade funcional com o **VKS Player Windows (`v1.1.5.271226`)** em tudo que é viável sem configurações especiais do Android, mantendo a experiência **“abrir o app e deixar rodar”**: zero digitação na TV, toda a gestão feita remotamente pelo **VKS Remote** (PC/celular).

O app também permanece **híbrido**: otimizado para Android TV / Google TV (16:9, navegação D-Pad) e utilizável em tablets/celulares em modo player (touch).

---

## 2. Objetivos, Não-Objetivos e Anti-Objetivos

### Objetivos (Etapa 1 — Paridade com Remote `v1.1.5`)
- Compatibilidade total de API REST HTTPS (`48899`) e Discovery UDP (`48898`) com o **VKS Remote `v1.1.5.271226`** sem exigir alterações no Remote atual.
- Segurança atualizada: senha fixa de 6–12 caracteres alfanuméricos/símbolos, `ProofHmac` no `/api/info`, lockout HTTP `429` + `Retry-After: 120`, gestão/revogação de dispositivos confiáveis (`/api/pair/clients`) e auditoria local (`/api/audit`, JSONL/CSV com retenção de 15 dias).
- Playlist avançada: reordenação (`/api/media/order`), ativar/desativar item (`/api/media/toggle`), agendamento por mídia (datas, horários incluindo virada de meia-noite e dias da semana), duração global e por imagem (5–45s), histórico de pastas, `FileObserver` para alterações locais e suporte a HTTP `Range` em `/api/media/file`.
- Upload robusto: checagem prévia de espaço livre (`tamanho + 256 MB`, HTTP `507`) e cancelamento de upload em andamento.
- Alertas emergenciais e agendados: `/api/control/alert`, `DELETE /api/control/alert`, `GET /api/control/alerts`, `DELETE /api/control/alerts/{id}`, fila FIFO com prioridade `critical`, overlays `ticker` (faixa inferior com relógio/data) e `fullscreen` (pausa o vídeo de fundo e retoma ao final), QR Code offline e persistência local de agendamentos (até 14 dias).
- Telemetria e comandos completos: `open-kiosk`, `open-standby`, `/api/displays` (1 tela principal adaptada), campos completos de `/api/status` (disco, uptime, resolução, alertas, `FolderEmptyWarning`).
- Resiliência “abrir e deixar rodar”: retomar última mídia/playlist após boot, pular vídeo corrompido em 2 s registrando evento na auditoria (sem popup bloqueante), e endpoint `/api/control/restart` pronto para uso futuro pelo Remote.
- Tela de espera (standby) com **Nome do Player + IP:Porta + PIN de 4 dígitos + QR Code híbrido** (URL com query params legível pela câmera e parseável pelo Remote).
- Rotação híbrida: seguir orientação do aparelho + botão manual de rotação (0°/90°/180°/270°) **persistida** em `player_settings.json` para TVs na vertical.

### Não-Objetivos (Etapa 1) / Reservados para a Etapa 2
- **Kiosk como Launcher padrão (`CATEGORY_HOME` / `DEFAULT`):** na Etapa 1 mantém-se apenas o `BootReceiver`. Na Etapa 2, o modo `Kiosk` guiará o usuário para definir o VKS Player como Launcher padrão (sem exigir ADB):
  - **Saída do Kiosk:** pressionar `Voltar` 2x abre uma tela/atalho **"Sair do Kiosk"** (abrir outra Launcher, Configurações do Android ou voltar ao modo `Normal`).
  - **Reversão pelo Remote ou Player (`Kiosk` → `Normal`):** interrompe o boot automático e exibe o aviso **"Modo Kiosk desativado"** com botão **"Escolher outro Launcher"** (seletor oficial do Android).
- **Central de Permissões no app:** na Etapa 2, incluir detecção, notificação discreta no Standby/Painel (sem sobrepor vídeo) e botões de 1 clique para Acesso a arquivos (`Downloads`/USB), Otimização de bateria, Fontes desconhecidas (OTA), Sobreposição (*overlay* para boot em marcas restritivas) e status de Launcher padrão.
- **Screenshot remoto (`/api/control/screenshot`):** no Android TV o `SurfaceView` do ExoPlayer usa *hardware overlay* (sai preto em captura comum); requer `PixelCopy` ou fallback em `TextureView`.
- **Atualização OTA (GitHub Releases + LAN via Remote):** download + SHA-256 + RSA ficam para Etapa 2; instalação silenciosa em horário programado exige *Device Owner* via ADB (sem isso, apenas notificação para confirmação manual).
- **Central de Avisos local na TV (6 abas):** fora de escopo por decisão de produto (tudo é operado remotamente).
- **Alterações no VKS Remote Windows/Android:** o botão de “Reiniciar app” no Remote fica para uma entrega posterior; na Etapa 1 apenas o endpoint `/api/control/restart` é disponibilizado no `player-tv`.

### Anti-Objetivos
- Não exibir popups de erro bloqueantes sobre a mídia em execução.
- Não exigir que o usuário digite texto longo via controle remoto (D-Pad).
- Não quebrar a compatibilidade com `Android/app` (cliente móvel) nem com `Remote/` (Windows).

---

## 3. Restrições

- **Plataforma:** Android API 26+ (`minSdk = 26`, `compileSdk = 35`, `targetSdk = 35`), Kotlin + Jetpack Compose + `androidx.tv:tv-material` + Media3 ExoPlayer + Coil.
- **Armazenamento:** `Downloads/VKS Player` (quando gravável / com `MANAGE_EXTERNAL_STORAGE` ou permissão legada), com fallback automático para `getExternalFilesDir("media")` / `filesDir/media` e suporte a pastas de pendrive USB em `/storage`.
- **Dependências:** manter zero dependências nativas pesadas; QR Code offline implementado em Kotlin puro (portado diretamente de `Shared/QrCodeGenerator.cs`, ISO 18004, versões 1–10, ECC M, modo Byte UTF-8).
- **Rede:** TLS 1.2+ embutido (`48899`) com certificado autoassinado + fingerprint SHA-256; UDP Discovery (`48898`).

---

## 4. Abordagens Consideradas

1. **Evolução incremental no `player-tv` atual em 2 etapas *(Escolhida)***
   - Aproveita toda a base já testada (`EmbeddedHttpServer`, `DiscoveryService`, `PairingService`, `SessionManager`, `Media3 ExoPlayer`, `BootReceiver`, `PlayerForegroundService`, UI híbrida D-Pad/touch e testes unitários).
   - Entrega paridade completa com o Remote `v1.1.5` rapidamente na Etapa 1 e isola recursos dependentes de hardware/ADB na Etapa 2.
2. **Paridade total em uma única etapa (incluindo Screenshot, OTA e Kiosk travado)**
   - Rejeitada: atrasa a primeira versão utilizável nas TVs e mistura melhorias de API com recursos dependentes de provisionamento *Device Owner*/ADB e comportamento de GPU por modelo de TV.
3. **Player minimalista (apenas vídeo/imagem e controles básicos)**
   - Rejeitada: não atende ao requisito de paridade com o PC (alertas, agendamentos e regras configuradas no Remote não funcionariam).

---

## 5. Arquitetura e Decisões da Etapa 1

### 5.1 Versão, Configuração e Persistência (`AppInfo.kt`, `PlayerConfig.kt`)
- Atualizar `VERSION` para `"1.1.5.271226"` e `DISPLAY_VERSION` para `"v1.1.5.1226"` (ou constante compartilhada de contrato).
- Adicionar em `PlayerConfig` (`player_settings.json`):
  - `discoveryProofKey: String` (32 bytes hex aleatórios gerados na primeira execução, persistidos).
  - `imageDisplaySeconds: Int` (padrão `8`, faixa `5..45`).
  - `imageDurations: Map<String, Int>` (chave = nome do arquivo, case-insensitive, faixa `5..45`).
  - `folderHistory: List<String>` (últimas 8 pastas).
  - `rotationDegrees: Int` (`0`, `90`, `180`, `270`, padrão `0`).
  - `autoCheckUpdates`, `autoInstallOffHours`, `autoInstallTime` (armazenados para compatibilidade com `/api/config/updates` mesmo com OTA na Etapa 2).
- Atualizar `PairedClientInfo`: adicionar `clientId`, `lastSeenAt`, `lastIp` (com geração automática de `clientId` para entradas antigas sem o campo).
- Escrita atômica (`.tmp` + rename/replace) para `player_settings.json`, `paired_clients.json`, `playlist_rules.json` e `scheduled_alerts.json`.

### 5.2 Segurança e Pareamento (`AppInfo.kt`, `PairingService.kt`)
- **Senha fixa:** alinhar `isValidFixedPassword` com `Shared/AppInfo.cs` (6 a 12 caracteres: letras ASCII, dígitos e `@#$%_-=!.*+?&`; bloquear todos iguais, 3+ sequenciais, blocos repetidos e pares repetidos).
- **Lockout HTTP `429`:** quando `PairingService` retornar erro de muitas tentativas, `ApiRouter` responde HTTP `429` com header `Retry-After: 120` (em vez de `401`).
- **`ProofHmac` no `/api/info`:** se query param `nonce` (`<= 64` chars) estiver presente, calcular `HMAC-SHA256(discoveryProofKey, "$totemId:$nonce")` em hex minúsculo. Retornar `ProofKey` em `/api/pair`.
- **Dispositivos confiáveis:**
  - `GET /api/pair/clients` → `{ Clients: [...] }` com `IsCurrent`.
  - `DELETE /api/pair/clients/{clientId}` → exige token pareado via PIN (`403` caso contrário), revoga o dispositivo e desconecta sua sessão.
  - Atualizar `lastSeenAt` e `lastIp` ao validar/renovar token.

### 5.3 Auditoria Local (`core/AuditLogger.kt`)
- Portar `Player/AuditLogger.cs`: arquivos diários `vks-audit-YYYY-MM-DD.jsonl` e `.csv` (UTF-8, separador `;`, proteção contra CSV injection `= + - @ \t`) em `filesDir/logs/`.
- Retenção automática de **15 dias**.
- Endpoint `GET /api/audit?limit=N` (clamp `1..500`, padrão `100`).
- Registrar eventos de pareamento (OK/falha), unpair, revogação de dispositivo, force-unlock, upload, exclusão, alerta, reinício remoto e **erro de reprodução de mídia (`MEDIA_PLAY_ERROR`)**.

### 5.4 Regras de Playlist, Agendamento e Upload (`core/PlaylistRulesStore.kt`, `core/PlaylistManager.kt`, `ApiRouter.kt`)
- Portar `Player/PlaylistRulesStore.cs` para `filesDir/playlist_rules.json`:
  - `Order: List<String>`
  - `Disabled: List<String>`
  - `Schedules: Map<String, MediaScheduleRule>` (`Enabled`, `StartDate`, `EndDate`, `StartTime`, `EndTime`, `DaysOfWeek` com suporte a faixa que cruza meia-noite).
- `PlaylistManager`:
  - Aplicar `Order` na listagem e navegação; pular itens desabilitados ou fora da janela de agendamento na reprodução automática.
  - Reavaliar agendamentos periodicamente (a cada 15s no loop de status) sem interromper bruscamente uma mídia se ainda for válida.
  - `FileObserver` (ou watcher compatível com API 26+) na pasta ativa para detectar arquivos copiados/removidos via pendrive ou ADB e atualizar a playlist automaticamente.
- Novos endpoints:
  - `POST /api/media/order` (`{ Order: [...] }`)
  - `POST /api/media/toggle` (`{ FileName, Disabled }`)
  - `POST /api/media/schedule` (`{ FileName, Schedule }`)
  - `POST /api/config/image-duration` (`{ ImageDisplaySeconds, ImageDurations }`)
  - `GET /api/config/updates` e `POST /api/config/updates` (compatibilidade de contrato; armazena preferências)
  - `GET /api/displays` (retorna 1 display principal com resolução real da tela)
- **HTTP `Range` em `GET /api/media/file`:** suportar `Range: bytes=start-end` retornando `206 Partial Content`, `Content-Range`, `Accept-Ranges: bytes` e `Content-Length` correto (essencial para preview de vídeo no Remote).
- **Upload em `POST /api/media/upload`:**
  - Validar espaço disponível com `StatFs`: exigir `contentLength + 256 MB` quando `contentLength > 0` (retornar HTTP `507 Insufficient Storage` caso falte espaço).
  - Suportar cancelamento limpo (fechando stream e removendo `.part`).
  - Limitar `FileName` e manter validação de extensão.

### 5.5 Alertas Emergenciais, Agendados e QR Code (`core/ScheduledAlertStore.kt`, `core/AlertQueueManager.kt`, `core/QrCodeGenerator.kt`)
- Portar `Player/ScheduledAlertStore.cs` para `filesDir/scheduled_alerts.json` (máx. 14 dias de antecedência, ordenação UTC, `popDueAlerts`).
- Fila em memória (`AlertQueueManager`):
  - FIFO para `info` / `warning`.
  - `critical` (`Priority > 0` ou `Severity == "critical"`) fura a fila imediatamente.
  - Respeitar `DurationSeconds` (se `0`, permanece até `DELETE /api/control/alert`).
- Limites de validação em `POST /api/control/alert`: `Title <= 200`, `Message <= 2000`, `Tags <= 20`.
- Endpoints:
  - `POST /api/control/alert` (dispara agora ou agenda se `ScheduledStartUtc` estiver no futuro)
  - `DELETE /api/control/alert` (limpa alerta ativo)
  - `GET /api/control/alerts` (`ActiveAlert`, `ScheduledAlerts`, `QueuedAlerts`)
  - `DELETE /api/control/alerts/{alertId}` (cancela agendamento)
- Comportamento visual em `MainActivity`:
  - **`ticker`:** faixa inferior com severidade, título, mensagem (texto contínuo/legível), relógio/data ao vivo e QR Code opcional. **Não pausa** o vídeo de fundo.
  - **`fullscreen`:** overlay em tela cheia com severidade, título, mensagem, QR Code opcional e relógio. **Pausa o vídeo de fundo** enquanto ativo e retoma automaticamente ao terminar ou ser limpo (também pausa o timer de slide de imagem).
  - Polling de `ScheduledAlertStore.popDueAlerts` a cada 5 s no loop principal.

### 5.6 QR Code Híbrido no Standby e Endpoints de Ciclo de Vida
- Portar `Shared/QrCodeGenerator.cs` para Kotlin puro (gerando `android.graphics.Bitmap` / `ImageBitmap` sem libs externas, com *quiet zone* de 4 módulos).
- URL do QR Code no Standby (*decisão do usuário*):
  `https://<ip>:<porta>/pair?totemId=<urlenc>&name=<urlenc>&fp=<urlenc>`
  (legível como endereço ao apontar a câmera e parseável pelo VKS Remote em evolução futura).
- Endpoints de controle adicionais:
  - `POST /api/control/open-kiosk` (executa `play()`)
  - `POST /api/control/open-standby` (abre tela de espera com Nome + IP:Porta + PIN + QR Code)
  - `POST /api/control/restart` (novo endpoint para uso futuro pelo Remote: responde `200`, agenda reinício limpo da `MainActivity` via `AlarmManager`/`PendingIntent` ou `Intent` `FLAG_ACTIVITY_NEW_TASK | FLAG_ACTIVITY_CLEAR_TASK`).
- Completar `/api/status` com todos os campos de `Shared/Models.cs`: `IsKioskOpen`, `ImageDisplaySeconds`, `HasFixedPassword`, `CanSetFixedPassword`, `DiskFreeBytes`, `DiskTotalBytes`, `UptimeSeconds`, `DisplayCount`, `SelectedDisplayIndex`, `DisplayResolution`, `FolderEmptyWarning`, `ActiveAlertTitle`, `ActiveAlertMode`, `ScheduledAlertCount`.

### 5.7 UI Híbrida (Android TV + Tablet/Celular)
- Manter layout responsivo (`isCompact` para retrato/celular e widescreen para TV/tablet).
- Garantir margens seguras de *overscan* na TV (`horizontal = 40.dp`, `vertical = 28.dp`), foco inicial com `FocusRequester` e feedback visual claro no D-Pad.
- Persistir `rotationDegrees` ao clicar em `Girar (...)` no painel rápido.
- Mostrar estado de alerta ativo no painel admin (se aberto) com botão de 1 clique para dispensar localmente em emergência.
- Sem formulários de texto na TV.

---

## 6. Decisões Deixadas ao Implementador (Pequenos Detalhes)

- Estrutura de pacotes dentro de `com.wjr.videokiosksync.playertv` (seguir o padrão atual: `core/`, `data/`, `model/`, `network/`, `ui/`).
- Cores exatas dos banners de severidade (`info` azul, `warning` âmbar, `critical` vermelho) mantendo alto contraste a 10 pés de distância.
- Estratégia de animação do `ticker` (marquise suave horizontal quando o texto exceder a largura da tela).
- Implementação de `restart` garantindo que `EmbeddedHttpServer` e `DiscoveryService` sejam fechados antes de subir a nova instância para não conflitar nas portas `48899`/`48898`.

---

## 7. Estratégia de Verificação

- **Testes unitários JVM (`./gradlew :player-tv:testDebugUnitTest`):**
  - `PairingServiceTest`: nova regra de senha fixa (6–12 chars + símbolos), lockout HTTP `429`, `ProofHmac`, `listPairedClients` e `revokeClientById`.
  - `PlaylistRulesStoreTest`: ordem customizada, toggle disabled, agendamentos (data, hora, virada de meia-noite, dias da semana).
  - `ScheduledAlertStoreTest` e `AlertQueueManagerTest`: validação 14 dias, fila FIFO, prioridade `critical` furando fila, `popDueAlerts`.
  - `AuditLoggerTest`: gravação JSONL/CSV, escape CSV injection, leitura recente, retenção 15 dias.
  - `QrCodeGeneratorTest`: versão/dimensão válida, quiet zone, URL limite.
  - `ApiRouterIntegrationTest`: cobrir todos os novos endpoints, HTTP `Range` (`206`), HTTP `507` no upload, `429` + `Retry-After`, `/api/status` completo.
- **Build APK:** `./gradlew :player-tv:assembleDebug` sem erros.
