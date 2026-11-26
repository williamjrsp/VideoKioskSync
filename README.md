# VideoKioskSync — Gerenciamento Remoto Cliente-Servidor na Rede Local

O **VideoKioskSync** é a solução cliente-servidor para o Video Kiosk, permitindo que operadores na mesma rede local (LAN / Wi-Fi) gerenciem arquivos, enviem novas mídias e controlem a reprodução do Totem em tempo real com segurança, controle de sessão exclusivo e modo observador.

---

## 🚀 Aplicativos e Nomenclatura Oficial

Os aplicativos e seus executáveis contêm a versão **v1.0** e informam `v1.0` de forma padrão na extremidade esquerda inferior:

1. **`VideoKioskSync Player.exe` (Totem / Servidor)**:
   - Player de vídeo e imagens em tela cheia com watchdog de pasta (`FileSystemWatcher`) e transição imediata.
   - Servidor HTTP REST integrado (Porta padrão **8899**, com fallback determinístico **8900–8909** em tempo de execução sem sobrescrever a preferência salva) e Descoberta UDP Broadcast fixa (Porta **8898**, anunciando a porta HTTP ativa).
   - **Apelido do Servidor**: permite dar um nome amigável e fixo ao totem (ex: "Totem Recepção", "Totem Sala 1") exibido no painel e anunciado na rede.
   - Painel local com PIN de pareamento, status de conexão em tempo real e desbloqueio de emergência.
   - Atalho `Ctrl+P` no player em tela cheia para exibir o PIN de pareamento por 60 segundos.
   - Alternância de Tela Cheia / Janela via `F11`.

2. **`VideoKioskSync Client v1.0.exe` (Operador / Cliente Remoto)**:
   - Interface Fluent Slate moderna com tema Claro/Escuro.
   - Descoberta automática de totens por UDP e seleção rápida por apelido/IP.
   - **Alteração Remota de Apelido**: o operador conectado pode renomear o apelido do totem remotamente com persistência fixa no servidor.
   - **Modo Observador (Somente Leitura)**: se outro cliente conectar enquanto um operador estiver ativo, ele pode visualizar toda a reprodução e arquivos em tempo real, mas não consegue alterar nada até o operador sair ou liberar o controle.
   - Botão `[🔓 Liberar Controle]` para ceder a vez a outros operadores voluntariamente.
   - Botão `[🎯 Assumir Controle]` quando a sessão estiver livre.
   - Controle de reprodução: Play, Pause, Anterior, Próximo, Mudo, seleção e envio de mídias.

---

## 💾 Pasta de Configurações (`%LOCALAPPDATA%\VideoKioskSync\`)

Todas as configurações são salvas de forma isolada e persistente na pasta do aplicativo em AppData:
`%LOCALAPPDATA%\VideoKioskSync\`

- **`player_settings.json`**: Configurações do Player/Servidor (Apelido fixo `TotemName`, `TotemId`, portas, pasta de mídias, mudo, tema).
- **`paired_clients.json`**: Lista de operadores/clientes pareados autorizados.
- **`client_settings.json`**: Configurações do Cliente (Nome do operador `ClientName`, apelido do totem pareado `PairedTotemName`, último IP, token de autenticação, tema).

---

## 🔒 Segurança, Sessão e Modo Observador

### 1. Pareamento por PIN
- Na primeira conexão, o operador clica em `[🔗 Parear]` ou `[🔍 Buscar na Rede]`.
- Os totens descobertos na rede são listados com seus respectivos apelidos (ex: `🏷️ Totem Recepção • 10.19.78.42`).
- Digite o PIN de 6 dígitos exibido no Totem para autorizar a conexão e emitir o token criptográfico permanente.

### 2. Controle Exclusivo vs. Modo Observador
- **Operador Ativo**: adquire a sessão exclusiva e tem controle total (reproduzir, pausar, trocar mídias, enviar arquivos, renomear apelido).
- **Clientes Secundários (Modo Observador)**:
  - Conseguem visualizar todas as informações remotamente em tempo real (telemetria ao vivo, mídia em reprodução, tempo/progresso, pasta e lista de arquivos).
  - Comandos de alteração ficam desabilitados e são protegidos no servidor (HTTP 423).
  - Assim que o operador ativo desconectar, fechar o app ou clicar em `[🔓 Liberar Controle]`, o cliente observador é notificado e pode assumir o controle exclusivo.

### 3. IP Dinâmico do Totem (DHCP)
- O Totem possui um identificador imutável `TotemId` (GUID único).
- Se o IP do Totem mudar por DHCP, o Client o reencontra automaticamente via UDP e atualiza o IP sem necessidade de intervenção do usuário.

---

## 📡 Endpoints da API REST (Porta 8899)

| Método | Endpoint | Acesso | Descrição |
| --- | --- | --- | --- |
| `GET` | `/api/info` | Aberto | Informações do totem, versão, UUID e estado da sessão |
| `POST` | `/api/pair` | Aberto | Validação de PIN de 6 dígitos e emissão de `AuthToken` |
| `POST` | `/api/session/acquire` | Token | Adquire controle exclusivo ou entra em Modo Observador |
| `POST` | `/api/session/release` | Sessão | Encerra a sessão e libera o totem para outros operadores |
| `POST` | `/api/session/force-unlock` | Token | Força a liberação imediata de uma sessão travada |
| `GET` | `/api/status` | Token (Observador/Operador) | Telemetria ao vivo em tempo real |
| `GET` | `/api/folder` | Token (Observador/Operador) | Pasta de mídias configurada no totem |
| `GET` | `/api/media` | Token (Observador/Operador) | Lista detalhada de arquivos de mídia |
| `POST` | `/api/totem/rename` | Sessão Exclusiva | Altera o apelido do totem de forma fixa e permanente |
| `POST` | `/api/folder` | Sessão Exclusiva | Altera a pasta de mídias remota no totem |
| `POST` | `/api/media/upload` | Sessão Exclusiva | Upload de novas mídias para o totem |
| `DELETE` | `/api/media/{filename}` | Sessão Exclusiva | Exclui arquivo de mídia da pasta do totem |
| `POST` | `/api/control/select` | Sessão Exclusiva | Seleciona e toca uma mídia específica |
| `POST` | `/api/control/play` | Sessão Exclusiva | Inicia reprodução |
| `POST` | `/api/control/pause` | Sessão Exclusiva | Pausa reprodução |
| `POST` | `/api/control/next` | Sessão Exclusiva | Próxima mídia da lista |
| `POST` | `/api/control/prev` | Sessão Exclusiva | Mídia anterior da lista |
| `POST` | `/api/control/mute` | Sessão Exclusiva | Ativa / desativa mudo |

---

## 🛠️ Como Compilar

```cmd
cd VideoKioskSync
build.cmd --nopause
```

Saídas geradas:
- `VideoKioskSync Player v1.0.exe` e `VideoKioskPlayer v1.0.exe`
- `VideoKioskSync Client v1.0.exe` e `VideoKioskClient v1.0.exe`

Ambos são compilados nativamente em **C# 5 / .NET Framework 4.8** utilizando o compilador `csc.exe` padrão do Windows, sem necessidade de dependências externas ou pacotes NuGet pesados.

---

## 🧪 Suíte de Testes

Para compilar e validar pareamento, sessões, API HTTP REST, renderização/orientação de vídeo, segurança entre threads e estratégia de portas:

```cmd
powershell -ExecutionPolicy Bypass -File tests\test_run.ps1
```

Ou compilando manualmente a suíte em `%TEMP%`:

```cmd
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /out:%TEMP%\TestVideoKioskSync.exe @tests\build-test.rsp && %TEMP%\TestVideoKioskSync.exe
```

Resultado esperado:
```
TODOS OS TESTES PASSARAM
```

---

## 📂 Diretórios de Dados

- **Configurações do Totem**: `%LOCALAPPDATA%\VideoKioskSync\player_settings.json` e `paired_clients.json`
- **Configurações do Cliente**: `%LOCALAPPDATA%\VideoKioskSync\client_settings.json`
- **Pasta de Mídias Padrão**: `%USERPROFILE%\Videos\VideoKiosk` (ou configurável pelo Client)
