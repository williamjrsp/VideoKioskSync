# VideoKioskSync v1.1.1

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

---
- **Versao completa:** `1.1.1.211226`
- **Player:** `VKSPlayer_v1.1.1.exe` (SHA-256: `39be3fbea3095106c9b3cadcb0ccd29b6a0e8e12a51f2f7ade2acb78e9ea92a6`)
- **Remote:** `VKSRemote_v1.1.1.exe` (SHA-256: `4721b36e3de7eb5e55a93799171d72e38f5194949a3a971af220022c6d25afd0`)