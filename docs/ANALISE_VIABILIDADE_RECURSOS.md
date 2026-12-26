# Análise de Viabilidade de Recursos — VideoKioskSync

**Data de referência:** 2026-12-21  
**Versão analisada:** `1.1.3.211226`  
**Repositório:** `c:\Users\WJR\OneDrive\Projetos\Rumo\VideoKioskSync`

> **Nota:** O `README.md` ainda reflete a v1.0; esta análise foi baseada diretamente no código-fonte atual (`Player\`, `Remote\`, `Shared\` e `Android\`).

---

## 1. Contexto Arquitetural Atual

- **Player Windows (`Player\`):** C# 5 / .NET Framework 4.8 (WPF), compilado sem pacotes NuGet externos via `csc.exe`. Servidor HTTPS embutido (porta padrão `48899`, TLS 1.2 com pinning de certificado), discovery UDP (`48898`), `MediaElement` para vídeos, `Image` para imagens, `DisplayHelper` multi-monitor, `StartupEngine` (`Normal`/`Kiosk`/`Task`), `PairingService`, `SessionManager` (exclusiva + modo observador até 3 conexões), `AuditLogger` (JSONL/CSV com retenção de 15 dias), `PlaylistRulesStore`, `ScheduledAlertStore`, overlay de alertas (`ticker`/`fullscreen`) com relógio/data e QR Code offline (`QrCodeGenerator`), screenshot JPEG (`/api/control/screenshot`) e OTA assinado RSA-SHA256.
- **Remote Windows (`Remote\`):** C# 5 / .NET Framework 4.8 (WPF), comunicação direta ponto a ponto via LAN/VPN com cada Player. Possui `SavedTotemEntry` (`GroupName`, `IsFavorite`), `ExtraScanSubnets` (CIDR/faixa/IP:porta), `AlertCenterWindow`, `MediaScheduleDialog`, `ImageDurationDialog`, `RemoteScreenshotWindow`, `TrustedClientsAuditDialog` e `RemoteUpdateCoordinator`.
- **Android (`Android\`):**
  - `Android\app\`: Cliente remoto em Kotlin + Jetpack Compose (Material 3).
  - `Android\player-tv\`: Player Android TV em Kotlin + Jetpack Compose + Media3 ExoPlayer + Coil (`ForegroundService` + `BootReceiver`), ainda em paridade parcial com o Player Windows (sem alertas, agendamento de playlist, screenshot, auditoria ou OTA).

---

## 2. Matriz Resumo de Viabilidade

| # | Recurso | Situação atual | Viabilidade no app atual | Requer mudança estrutural? |
| --- | --- | --- | --- | --- |
| 1 | Gestão centralizada das telas | Parcial (`GroupName`, favoritos, subnets) | **Alta** em LAN (lote); **exige servidor** fora da LAN | Sim (para multiunidade via internet) |
| 2 | Biblioteca de mídia | Parcial (vídeos/imagens, validade) | **Alta** p/ pastas/tags/busca; **média/alta** p/ PDF/Web/Live | Sim (`WebView2` / `LibVLC` para Web/PDF/Live) |
| 3 | Playlists e layouts | Parcial (ordem, duração, on/off, ticker) | **Alta** p/ templates fixos; **baixa/média** p/ editor drag-and-drop | Opcional (editor visual pede UI dedicada) |
| 4 | Agendamento e segmentação | **Quase pronto** (mídia e alertas) | **Muito alta** (falta playlist inteira e paridade Android) | Não |
| 5 | Conteúdo dinâmico e widgets | Parcial (relógio/data no ticker, QR) | **Alta** (RSS/clima/JSON simples) | Apenas p/ widgets web complexos (`WebView2`) |
| 6 | Integrações externas | Ausente | **Baixa/Média** | Sim (backend OAuth2 + `WebView2` p/ BI/M365/Google) |
| 7 | Funcionamento offline | **Implementado** | **Muito alta** (falta auto-sync na reconexão) | Não |
| 8 | Monitoramento e controle remoto | **Maioria pronta** (status, print, OTA) | **Alta** (falta volume 0–100, reboot e energia/CEC) | Não (energia/brilho depende de hardware) |
| 9 | Usuários, permissões e aprovação | Parcial (PIN, senha fixa, sessão/observador) | **Baixa** p/ completo (SSO/MFA/aprovação) | Sim (servidor central / IAM) |
| 10 | Alertas e mensagens emergenciais | **Implementado no Windows** | **Muito alta** (falta paridade no `player-tv` Android) | Não |
| 11 | Relatórios e Proof of Play | Base pronta (`AuditLogger`) | **Muito alta** (falta logar início/fim de cada mídia) | Não (consolidação global pede servidor) |
| 12 | Compatibilidade e avançados | Windows + Android TV (básico) + QR | **Variável** | Sim (Tizen/webOS/Linux/video wall) |

---

## 3. Análise Detalhada por Recurso

### 1. Gestão centralizada das telas — **Parcial / Viável**
Permite cadastrar, agrupar e controlar todas as TVs por unidade, setor, cidade ou finalidade, publicando o mesmo conteúdo para várias telas ou mensagens específicas por local.
- **Já existe:** `SavedTotemEntry` em `Remote\ClientConfig.cs` já possui `GroupName` (padrão `"Geral"`) e `IsFavorite`; `DiscoveryClient` suporta UDP + `ExtraScanSubnets` (CIDR `/22`–`/32`, faixa, IP único e porta customizada); `AlertLibraryStore` já prevê `TargetSummary`.
- **Gap / Viabilidade:** Criar hierarquia (`Unidade / Setor / Cidade`) e executar ações/publicações em lote paralelo para um grupo **é viável na arquitetura atual**. Sem um servidor central (broker/nuvem), não há controle nativo de várias unidades fora da LAN/VPN.

### 2. Biblioteca de mídia — **Parcial / Viável com ressalvas**
Armazena e organiza imagens, vídeos, PDFs, apresentações, páginas da web e transmissões ao vivo, com pastas, busca, etiquetas, validade e reuso.
- **Já existe:** `Player\PlaylistManager.cs` suporta vídeos (`.mp4`, `.mkv`, `.avi`, `.webm`, `.mov`, `.wmv`, `.m4v`) e imagens (`.jpg`, `.jpeg`, `.png`, `.bmp`, `.gif`, `.tif`, `.tiff`), com upload, exclusão e controle de validade via agendamento (`StartDate`/`EndDate`).
- **Viável facilmente:** subpastas (`SearchOption.AllDirectories`), busca, etiquetas/metadados em JSON e biblioteca central local no `Remote` para reutilizar o mesmo arquivo em várias campanhas.
- **Requer dependências extras:** PDF, PPTX, páginas web e streams ao vivo não são suportados hoje. No Windows `.NET 4.8`, exigiria `WebView2` (web/PDF) ou `LibVLC`/`FFmpeg` (streams), abrindo mão da compilação atual sem dependências externas. No Android TV, `Media3 ExoPlayer` já suporta HLS/DASH/RTSP nativamente.

### 3. Playlists e layouts — **Parcial / Viável**
Sequência de exibição, duração por item, tela dividida em zonas, modelos prontos e editor visual arrastar e soltar.
- **Já existe:** reordenação, habilitar/desabilitar item (`Player\PlaylistRulesStore.cs`), duração individual por imagem (`ImageDurations` em `Player\SyncConfig.cs`), modo loop único vs playlist e overlay de ticker (`Player\KioskPlayerWindow.cs`).
- **Viabilidade:** múltiplas playlists nomeadas e **templates fixos de zonas** (ex.: tela cheia, vídeo + barra lateral + faixa inferior) são viáveis em WPF e Compose. Um **editor visual drag-and-drop** completo exige esforço alto e faria mais sentido em um painel web.

### 4. Agendamento e segmentação — **Quase pronto**
Programação por data, horário, dia da semana e período de campanha com expiração automática.
- **Já existe:** `MediaScheduleRule` (`Shared\Models.cs`) e `Player\PlaylistRulesStore.cs` já implementam `StartDate`, `EndDate`, `StartTime`, `EndTime` (inclusive faixa que cruza a meia-noite, ex.: `22:00–06:00`) e `DaysOfWeek`. Avisos agendados existem em `Player\ScheduledAlertStore.cs` (até 14 dias de antecedência).
- **Gap / Viabilidade:** Muito alta para evoluir — falta agendar **playlists inteiras/campanhas** (hoje é por arquivo), recorrência/prazo maior para alertas agendados e portar as regras para `Android\player-tv\...\network\ApiRouter.kt`.

### 5. Conteúdo dinâmico e widgets — **Viável**
Relógio, previsão do tempo, notícias, cotações, aniversariantes, indicadores, agenda de salas, filas e comunicados internos.
- **Já existe:** relógio/data ao vivo no overlay de ticker (`Player\KioskPlayerWindow.cs`) e geração de QR Code offline (`Shared\QrCodeGenerator.cs`).
- **Viabilidade:** widgets de **previsão do tempo, RSS/notícias, cotações, aniversariantes (JSON/CSV) e comunicados** são viáveis via polling HTTP no Player (ou geração de cards no `Remote`). Widgets web complexos (agenda de salas, filas, indicadores ricos) se beneficiam de `WebView2` / `WebView` e exigem acesso à internet no Player.

### 6. Integrações com outros sistemas — **Viável com ressalvas**
Google Workspace, Microsoft 365, Power BI, Tableau, calendários, redes sociais, RSS, APIs e sistemas internos.
- **Hoje:** apenas GitHub Releases públicas para OTA.
- **Viável direto:** RSS, webhooks e APIs internas REST (JSON).
- **Requer backend central:** Google Workspace, Microsoft 365, Power BI autenticado e Tableau exigem OAuth2, refresh seguro de tokens e renderização web autenticada (`WebView2`). Armazenar credenciais corporativas diretamente em cada Player não é seguro nem escalável.

### 7. Funcionamento offline — **Implementado**
Download prévio, continuidade sem internet e sincronização de alterações e registros ao reconectar.
- **Já existe:** toda a mídia, regras (`playlist_rules.json`), avisos agendados (`scheduled_alerts.json`), auditoria (`vks-audit-*.jsonl`/`.csv`) e QR Code funcionam localmente sem internet.
- **Gap / Viabilidade:** implementar uma **fila de sincronização automática** para enviar alterações pendentes e coletar logs acumulados assim que o Player voltar a ficar online.

### 8. Monitoramento e controle remoto — **Maioria pronta / Alta viabilidade**
Status online/offline/erro, reiniciar player, capturar tela, volume, brilho e liga/desliga programado da TV.
- **Já existe:** heartbeat online/offline, telemetria em `/api/status` (mídia atual, progresso, disco livre/total, uptime, monitores, resolução), captura JPEG (`/api/control/screenshot`), mudo, play/pause/stop/next/prev, standby, fechar/abrir kiosk e OTA remoto/LAN (`Player\ApiRouter.cs`).
- **Viável rapidamente:** **controle de volume (0–100%)** (`MediaElement.Volume` / `AudioManager`), **reiniciar app/PC** no Windows e agendar suspensão de monitor.
- **Dependente de hardware/SO:** **brilho e ligar/desligar real da TV** exigem DDC/CI, HDMI-CEC ou protocolos IP/RS-232. No Android TV sem root/MDM, reiniciar o dispositivo inteiro é restrito.

### 9. Usuários, permissões e aprovação — **Viável apenas no básico sem servidor**
Controle de quem cria/edita/aprova/publica, escopo por unidade/grupo, aprovação, histórico, MFA e SSO.
- **Já existe:** pareamento por PIN (30 dias), senha fixa (90 dias), limite de 3 conexões simultâneas, sessão exclusiva vs modo observador, revogação de dispositivos confiáveis, DPAPI/TLS 1.2 e auditoria local (`Player\AuditLogger.cs`).
- **Gap / Limite:** no modelo atual sem servidor central, é viável adicionar apenas **perfis simples** (ex.: PIN Operador vs PIN Somente Alertas/Leitura). Contas nominais, escopo por unidade/grupo, workflow de aprovação, MFA e SSO exigem um **servidor central de identidade (IAM)**.

### 10. Alertas e mensagens emergenciais — **Implementado (Windows)**
Interrupção imediata da programação para avisos urgentes, segurança ou comunicados.
- **Já existe:** endpoints `/api/control/alert` e `/api/control/alerts`, fila FIFO com prioridade (crítico fura fila), modos `ticker` e `fullscreen`, severidade (`info`, `warning`, `critical`), duração configurável, agendamento até 14 dias, QR Code offline, modelos salvos, tags e histórico (`Shared\AlertLibraryStore.cs`, `Player\ScheduledAlertStore.cs`, `Remote\AlertCenterWindow.cs`).
- **Gap / Viabilidade:** portar o módulo de alertas para o `Android\player-tv\` e adicionar confirmação (ACK) por tela em disparos em lote.

### 11. Relatórios e comprovação de exibição (Proof of Play) — **Muito viável**
Registro do que foi exibido, em qual tela, por quanto tempo e em quais horários.
- **Já existe:** `Player\AuditLogger.cs` grava arquivos diários `.jsonl` e `.csv` com retenção automática de 15 dias, porém focado em **ações administrativas/operacionais**.
- **Gap / Viabilidade:** reaproveitar o padrão do `AuditLogger` para registrar eventos de reprodução (`MEDIA_PLAY_START` / `MEDIA_PLAY_END`, arquivo, totem, início, fim, duração efetiva e interrupção por alerta), retenção configurável e exportação no `Remote`. Relatório consolidado global em tempo real requer servidor central (ou coleta sob demanda).

### 12. Compatibilidade e recursos avançados — **Misto**
Smart TVs, Android TV, Fire TV, Raspberry Pi, mini-PCs Windows/Linux, video wall, sync entre telas, toque, QR Code, sensores e 4K.
- **Já existe / Viável:**
  - Mini-PCs Windows (nativo);
  - Android TV / Fire TV via APK (`Android\player-tv\` já usa `LEANBACK_LAUNCHER` + `Media3 ExoPlayer`);
  - QR Code (offline);
  - 4K (dependente de codec/GPU do hardware);
  - Interatividade por toque (viável com esforço médio em WPF/Compose).
- **Baixa viabilidade no escopo atual:**
  - Smart TVs nativas (Tizen/webOS), Raspberry Pi e Linux exigiriam um terceiro Player (web/HTML5 ou multiplataforma);
  - Video wall / sincronização frame-a-frame exige sincronismo de relógio de rede (NTP/PTP ou protocolo master-slave);
  - Sensores exigem integração específica por hardware (USB/Serial/MQTT).

---

## 4. Roadmap Sugerido (Checklist de Implementação)

### Fase 1 — Vitórias rápidas (arquitetura atual, sem servidor central)
- [ ] **Proof of Play (item 11):** novo log diário JSONL/CSV de `PLAY_START`/`PLAY_END` + retenção configurável + visualização/exportação no `Remote`.
- [ ] **Controle de volume e energia básica (item 8):** endpoint e UI para volume (0–100%), reiniciar processo/PC (Windows) e agendamento de standby/monitor.
- [ ] **Ações em lote por grupo (itens 1 e 10):** envio paralelo de mídia, playlist, alertas e comandos para um `GroupName` com status/ACK por tela.
- [ ] **Sincronização automática offline (item 7):** fila de alterações/logs pendentes ao reconectar.
- [ ] **Evolução de agendamento (item 4):** agendamento por playlist/campanha e recorrência de avisos.

### Fase 2 — Paridade Android TV & evolução de mídia
- [ ] **Paridade `Android\player-tv\` (itens 4, 8, 10, 11):** alertas (`ticker`/`fullscreen`), agendamento de playlist, screenshot remoto, auditoria/Proof of Play e volume.
- [ ] **Biblioteca de mídia (item 2):** suporte a subpastas, busca, etiquetas/metadados JSON e biblioteca central local no `Remote`.
- [ ] **Templates de layout e widgets nativos (itens 3 e 5):** modelos fixos de zonas + widgets simples (RSS, clima, aniversariantes JSON/CSV, comunicados).
- [ ] **Streams no Android TV (item 2):** habilitar HLS/DASH/RTSP no `Media3 ExoPlayer`.

### Fase 3 — Evolução estrutural (quando houver demanda corporativa)
- [ ] **Motor web embutido (`WebView2` Windows / `WebView` Android) (itens 2, 5 e 6):** habilitar PDF, páginas web, dashboards e widgets HTML ricos.
- [ ] **Servidor central / Painel Web (itens 1, 6, 9 e 11):** gestão multiunidade via internet, usuários nominais, permissões por grupo, fluxo de aprovação, MFA/SSO, integrações OAuth2 (Google Workspace, M365, Power BI, Tableau) e Proof of Play consolidado.
- [ ] **Interatividade por toque / novo Player multiplataforma (item 12):** modo catálogo touch e, se necessário, Player web/HTML5 para Tizen, webOS, Linux e Raspberry Pi.
