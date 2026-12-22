# Changelog

Todas as mudanças notáveis do **VideoKioskSync** (Player Windows, Remote Windows e Android) são documentadas neste arquivo.

O projeto utiliza o formato de versão `MAJOR.MINOR.PATCH.DDMMYY` (exibição: `vMAJOR.MINOR.PATCH.MMYY`).

## [1.1.4.211226] - 2026-12-21

### Adicionado
- **Central de Avisos completa no Player (`LocalAlertCenterWindow.cs`):** paridade com o Remote em 6 abas (`Enviar Agora`, `Ativos & Fila`, `Agendados`, `Modelos`, `Tags` e `Padrão`).
- **Biblioteca compartilhada (`Shared/AlertLibraryStore.cs`):** modelos salvos com carregamento em 1 clique, gerenciamento de tags (adicionar/renomear/excluir), valores padrão de preenchimento automático e histórico `ENVIADOS RECENTEMENTE` (usar, excluir individual e limpar tudo).
- **Agendamentos aprimorados no Player:** filtro por tags (`Todas` / `#tag`), suporte a QR Code e tags no editor, e modal de antecipação (`Enviar Agora`) com opção de remover ou manter o agendamento original.
- **Suporte a pré-release (`-PreRelease`) no `version_bump.ps1`** para gerar pacotes `vMAJOR.MINOR.PATCH-rc.1` publicados como *Pre-release* no GitHub sem afetar a versão estável (`Latest`).

### Corrigido
- **Nome do executável no self-update (`SelfUpdater.cs`):** ao atualizar um executável com nome antigo (ex.: `VKSPlayer_v1.1.1.exe`), o atualizador agora grava e inicia com o nome oficial (`VideoKioskSyncPlayer.exe` / `VideoKioskSyncRemote.exe`) e remove o arquivo antigo após confirmar inicialização estável (com rollback seguro).

## [1.1.3.211226] - 2026-12-21

### Alterado
- **Texto de atualização simplificado no rodapé** no **VKS Player** e no **VKS Remote**: exibe apenas a nova versão curta sem data (`Atualização v1.1.3 pronta`, `Baixando v1.1.3...`, `Atualizar Player: v1.1.3`, `Atualizar Remote: v1.1.3`), mantendo a versão completa com data à esquerda.
- **Assets padronizados nas releases** como `VideoKioskSyncPlayer.exe` e `VideoKioskSyncRemote.exe` (compatível com a execução configurada no app, mantendo fallback para nomes antigos).

## [1.1.2.211226] - 2026-12-21

### Alterado
- **Notificações unificadas no rodapé** no **VKS Remote** e no **VKS Player**: todos os avisos e banners (`Offline`, `Modo Observador`, `Avisos rápidos`, `Atualizações` e `Recebimento de mídia`) passaram a aparecer no espaço ao lado direito da versão no rodapé, sem sobrepor o layout principal.
- **Fila de prioridade no rodapé:** `Offline` → `Modo Observador` (botões compactos **Assumir** / **Forçar**) → `Aviso rápido / Erro` (4 s ou `×`) → `Atualização via rede` → `Atualização pela internet`.
- Texto em linha única com reticências (`...`) e tooltip com a mensagem completa.

### Corrigido
- Contraste do badge **`• Atualizado`** no card **ATUALIZAÇÕES** em ambos os apps (tema escuro/claro).

## [1.1.1.211226] - 2026-12-21

### Adicionado
- **Atualização automática pela internet (sem token)** no **VKS Player** e no **VKS Remote** via GitHub Releases públicas (`williamjrsp/VideoKioskSync`).
- **Download em segundo plano** com verificação obrigatória de **SHA-256** e assinatura digital **RSA-SHA256** (`UpdateManager.cs`).
- **Aviso no rodapé ao lado da versão** (`• Atualização vX.Y.Z pronta`) com os botões **Reiniciar e atualizar** e **O que há de novo**.
- **Janela de novidades da versão** (`ReleaseNotesWindow.cs`) renderizando o Markdown da Release do GitHub (títulos, listas, negrito e código inline).
- **Instalação automática fora do horário** opcional no Player (padrão desativado, horário `03:00` configurável localmente ou pelo Remote via `/api/config/updates`).
- **Distribuição pela rede local:** o Remote também baixa o executável assinado do Player e exibe o botão **Atualizar** nos Players desatualizados da lista.
- **Pacote de Release padronizado** em `releases/vX.Y.Z/` (`VKSPlayer_vX.Y.Z.exe`, `VKSRemote_vX.Y.Z.exe`, `manifest.json` e `RELEASE_NOTES.md`).

### Alterado
- Removidos os campos de **Token** e **Repositório** das telas de Configuração do Player e do Remote.
- Reconhecimento automático de assets versionados (`VKSPlayer_v*.exe`, `VKSRemote_v*.exe`) e nomes com ponto (`VideoKioskSync.Player.exe`, `VideoKioskSync.Remote.exe`).

## [1.1.0.211226] - 2026-12-21

### Adicionado
- **Central de Avisos unificada em abas** (`AlertCenterWindow.cs`): `Enviar Agora`, `Ativos & Fila`, `Agendados`, `Modelos`, `Tags` e `Padrão` acessíveis por um único botão **Central de Avisos** no Remote.
- **Antecipar agendamento (`Enviar Agora`)** na aba `Agendados`, com opção no modal de revisão para remover ou manter o agendamento original.
- **Seletor dinâmico de Data e Hora** (`ThemedDateTimePicker.cs`) 100% integrado ao tema Dark/Light do app, substituindo o `DatePicker` branco padrão do WPF.
- **Varredura de sub-redes extras** (`DiscoveryClient.cs`, `PairingDialog.cs`, `ClientConfig.cs`): campo persistido `ExtraScanSubnets` com suporte a CIDR (`/22`–`/32`), faixa de último octeto (`10.10.20.1-50`), IP único e porta customizada (`:48902`).
- **Gerenciamento de histórico recente** (`AlertCenterWindow.cs`): botões de apagar item individual e **Limpar** todos em `Enviados Recentemente`.
- **QR Code offline** (`QrCodeGenerator.cs`) com quiet zone ISO 18004 (`quiet = 4`).
- **Fila de avisos com prioridade** no Player (informativos em fila FIFO; crítico fura a fila imediatamente).

### Alterado
- **Cache de preview de vídeos** no Remote direcionado diretamente para `%TEMP%` (`Path.GetTempPath()`), onde o Windows e a rotina de limpeza automática (+24h) cuidam da remoção.
- **Firewall do Player** (`FirewallHelper.cs`): mantido em `profile=any` para compatibilidade com redes públicas e VPNs (ex.: Radmin VPN), com validação de existência e extensão `.exe`.
- **Modelos salvos**: simplificados para textos prontos carregados com 1 clique (variáveis `{...}` removidas da UI neste ciclo).

### Segurança & UX (Auditoria)
- Self-update OTA (Player e Remote) movido de `%TEMP%` para `%LocalAppData%\VideoKioskSync\updates\` com nome aleatório (`Guid`).
- Validação de origem/tamanho em `--deploy-system` e rejeição de `"` em argumentos de firewall.
- Lockout de pareamento com resposta HTTP `429` + `Retry-After: 120` e proteção contra DoS global por IP único.
- Checagem de espaço em disco (`tamanho + 256 MB`, HTTP `507`) antes de uploads e limites em `HandlePostAlert` (`Title <= 200`, `Message <= 2000`, `Tags <= 20`).
- TLS 1.2 estrito no `SyncApiClient`, limite de `20 MB` em `GetScreenshotBytes`, `CertFingerprint` preservado no `Unpair`, limpeza de `ServerProofKey`/`CertFingerprint` em `ClearPairing()` e backup `.corrupt` em `AlertLibraryStore`.
- Neutralização de prefixo `-` em `AuditLogger.CsvEscape` e remoção de resposta `503` em HTTP plano antes do handshake TLS.
- Polimento WPF: `ScrollViewer` no overlay fullscreen, `AutomationProperties.Name` no OSD, `UiStyles.ShowThemedMessage` no lugar de `MessageBox.Show`, estilos em `CheckBox`/`PasswordBox`, atalhos `Esc`/`Enter` e redimensionamento na janela de captura de tela.

## [1.0.9.201226] - 2026-12-20
- Versão intermediária consolidada na release `1.1.0.211226`.

## [1.0.7.101226] - 2026-12-10
- Base anterior com regras de playlist, agendamentos de alertas, auditoria JSONL, clientes confiáveis, grupos de players, captura remota e OTA assinado.

## [1.0.0.091226] - 2026-12-09
- Primeira release arquivada em `releases/v1.0.0.091226`.
