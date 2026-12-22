# VideoKioskSync v1.1.4-rc.1

### Adicionado
- **Central de Avisos completa no Player (`LocalAlertCenterWindow.cs`):** paridade com o Remote em 6 abas (`Enviar Agora`, `Ativos & Fila`, `Agendados`, `Modelos`, `Tags` e `Padrão`).
- **Biblioteca compartilhada (`Shared/AlertLibraryStore.cs`):** modelos salvos com carregamento em 1 clique, gerenciamento de tags (adicionar/renomear/excluir), valores padrão de preenchimento automático e histórico `ENVIADOS RECENTEMENTE` (usar, excluir individual e limpar tudo).
- **Agendamentos aprimorados no Player:** filtro por tags (`Todas` / `#tag`), suporte a QR Code e tags no editor, e modal de antecipação (`Enviar Agora`) com opção de remover ou manter o agendamento original.
- **Suporte a pré-release (`-PreRelease`) no `version_bump.ps1`** para gerar pacotes `vMAJOR.MINOR.PATCH-rc.1` publicados como *Pre-release* no GitHub sem afetar a versão estável (`Latest`).

### Corrigido
- **Nome do executável no self-update (`SelfUpdater.cs`):** ao atualizar um executável com nome antigo (ex.: `VKSPlayer_v1.1.1.exe`), o atualizador agora grava e inicia com o nome oficial (`VideoKioskSyncPlayer.exe` / `VideoKioskSyncRemote.exe`) e remove o arquivo antigo após confirmar inicialização estável (com rollback seguro).

---
- **Versao completa:** `1.1.4.211226`
- **Player:** `VideoKioskSyncPlayer.exe` (SHA-256: `d863f727f2ca01d39e9acaf13008a276e9054d0785f777cccdd91ac998415834`)
- **Remote:** `VideoKioskSyncRemote.exe` (SHA-256: `809b1185ff2dbf6aa5ddf0dd85e1ba69decd38042632af1284db9c7e20bbed8d`)