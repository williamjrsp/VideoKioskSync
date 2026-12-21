# Changelog

Todas as mudanças notáveis do **VideoKioskSync** (Player Windows, Remote Windows e Android) são documentadas neste arquivo.

O projeto utiliza o formato de versão `MAJOR.MINOR.PATCH.DDMMYY` (exibição: `vMAJOR.MINOR.PATCH.MMYY`).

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
