# Análise Comparativa — VideoKioskSync Android vs Client Windows (Baseline R1)

**Data de referência:** 2026-11-26 / 2026-11-27  
**Repositório principal:** `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKioskSync`  
**Alvo analisado:** `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKioskSync\Android` (código-fonte, APK compilado e APK pré-existente)  
**Referência principal:** `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKioskSync\Client` + `Shared` (com contratos do servidor validados em `Player`)

---

## 1. Resumo Executivo e Escopo da Auditoria

### 1.1 Síntese Quantitativa (Baseline)

A auditoria linha a linha do projeto Android (`Android/`) e a inspeção binária/DEX/manifesto dos APKs revelaram que o aplicativo Android implementa o esqueleto funcional básico de descoberta, pareamento, telemetria e controle de mídia, porém apresenta **lacunas relevantes de paridade, divergências de protocolo HTTP e ausência completa de testes automatizados e ícone de launcher**.

**Resumo por recursos (`F01`–`F31` + `F32`):**

| Classificação | Quantidade (`F01`–`F31`) | Quantidade (`F01`–`F32`) | Identificadores |
| --- | ---: | ---: | --- |
| `presente` | 2 | 2 | `F14`, `F17` |
| `parcial` | 22 | 22 | `F01`, `F02`, `F03`, `F05`, `F06`, `F07`, `F08`, `F09`, `F10`, `F11`, `F12`, `F15`, `F18`, `F19`, `F20`, `F21`, `F22`, `F24`, `F25`, `F26`, `F27`, `F29` |
| `divergente` | 5 | 5 | `F04`, `F13`, `F16`, `F23`, `F28` |
| `ausente` | 2 | 3 | `F30`, `F31` *(ícone/manifesto `mipmap` e relatório; build presente)*, `F32` *(testes automatizados)* |
| **Total** | **31** | **32** | — |

**Resumo por protocolo e endpoints (24 itens = `UDP 8898` + 23 rotas HTTP REST):**

| Classificação | Quantidade | Itens |
| --- | ---: | --- |
| `presente` | 17 | `GET /api/info`, `POST /api/pair`, `POST /api/session/release`, `POST /api/session/force-unlock`, `GET /api/status`, `GET /api/media`, `POST /api/folder`, `POST /api/totem/rename`, `DELETE /api/media/{filename}`, `POST /api/control/select`, `POST /api/control/play`, `POST /api/control/pause`, `POST /api/control/stop`, `POST /api/control/next`, `POST /api/control/prev`, `POST /api/control/mute`, `POST /api/config/startup` |
| `parcial` | 4 | `UDP 8898` (`DISCOVER_VIDEOKIOSK`), `POST /api/session/acquire`, `POST /api/pair/unpair`, `POST /api/config/loop` |
| `divergente` | 1 | `POST /api/media/upload` *(além do tratamento transversal HTTP `423`/`401`)* |
| `ausente` | 2 | `GET /api/config`, `GET /api/folder` |
| **Total** | **24** | — |

> **Nota sobre os APKs:** O APK recém-compilado (`Android\app\build\outputs\apk\debug\app-debug.apk`) e o APK pré-existente no repositório (`Android\VideoKioskSync-Client-debug.apk`) são **idênticos byte a byte** (`15.737.911` bytes, SHA-256 `78C982CC724E9A3EA86C3D29C4344E827D6FC4E59C53F3930E7CF848A416B9CB`). Portanto, todos os status abaixo se aplicam igualmente ao código-fonte `Android/`, ao APK compilado e ao APK pré-existente.

### 1.2 Verificação do Diretório de Contexto Adicional (`VideoKiosk\VideoKioskSync\Client`)

Foi verificada diretamente em disco a existência do caminho secundário mencionado no escopo:

- `Test-Path -LiteralPath 'C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKiosk\VideoKioskSync\Client'` → **`False`**
- `Test-Path -LiteralPath 'C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKiosk\VideoKioskSync'` → **`False`**

Listagem real das entradas existentes em `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKiosk` (`Get-ChildItem -Name`):
`.agents`, `.git`, `.superpowers`, `.vs`, `docs`, `Relatorio Homologação`, `src`, `tests`, `tools`, `.gitignore`, `AGENTS.md`, `build.cmd`, `build.rsp`, `icone.ico`, `README.md`, `VideoKiosk v1.2.5.exe`, `VideoKiosk v1.2.6.exe`.

Conclusão: `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKiosk\VideoKioskSync\Client` **não existe em disco**, sendo `C:\Users\WJR\OneDrive\Projetos\Rumo\VideoKioskSync\Client` (em conjunto com `Shared\`) a **única referência oficial** do Client para Windows.

### 1.3 Discrepâncias entre `README.md` e Código-Fonte Real do Windows (`ApiRouter.cs` / `SyncApiClient.cs` / `MainWindow.cs`)

A comparação direta entre `VideoKioskSync\README.md` e os fontes reais (`Player\ApiRouter.cs`, `Client\SyncApiClient.cs`, `Client\MainWindow.cs`, `Client\ClientConfig.cs`, `Client\PairingDialog.cs`, `Client\App.cs`) identificou os seguintes pontos:

1. **`GET /api/media` vs `GET /api/folder` (`README.md:71-72` vs `ApiRouter.cs:107-115,352-355,380-404` e `SyncApiClient.cs:202-213`):**
   O `README.md` descreve `GET /api/folder` como "Pasta de mídias configurada no totem" e `GET /api/media` como "Lista detalhada de arquivos de mídia". Na prática, `Client\SyncApiClient.GetFolder()` (`SyncApiClient.cs:202-213`) chama **`GET /api/media`**, que retorna `FolderResponse` completo (`FolderPath` + `Files`); já `GET /api/folder` (`ApiRouter.cs:107,352-355`) retorna `FolderResponse` com `Files` vazio (`[]`) e não é chamado pelo Client Windows.
2. **Cinco endpoints omitidos na tabela do `README.md:63-83`:**
   Embora ativos no servidor (`Player\ApiRouter.cs`) e consumidos pelo Client (`Client\SyncApiClient.cs`), não constam da tabela do `README.md`:
   - `POST /api/pair/unpair` (`ApiRouter.cs:87-94`, `SyncApiClient.cs:159-173`)
   - `GET /api/config` (`ApiRouter.cs:102,284-296`, `SyncApiClient.cs:325-336`)
   - `POST /api/config/startup` (`ApiRouter.cs:128,317-350`, `SyncApiClient.cs:293-307`)
   - `POST /api/config/loop` (`ApiRouter.cs:130,298-315`, `SyncApiClient.cs:309-323`)
   - `POST /api/control/stop` (`ApiRouter.cs:145-147`, `SyncApiClient.cs:247-260`)
3. **Botão `(i)` de inicialização (`_btnRemoteInfo` — `Client\MainWindow.cs:637-657`):**
   No Client Windows, `_btnRemoteInfo` possui **apenas `ToolTip`** (hover do mouse), sem manipulador `Click` e sem caixa de diálogo modal. No Android (interface touch sem hover), a adaptação para um **diálogo informativo ao tocar** é a abordagem recomendada para preservar a paridade funcional.
4. **Esquema JSON de `ClientConfig.cs` (`ClientConfig.cs:17-103`):**
   No Windows, a persistência em `%LOCALAPPDATA%\VideoKioskSync\client_settings.json` usa serialização **PascalCase** (`PairedTotemId`, `PairedTotemName`, `LastKnownIp`, `HttpPort`, `AuthToken`, `ClientName`, `Theme` como enum `0`/`1`, `SavedTotems`) com fallback de migração para `sync_client_settings.json`. No Android, `ClientStorage.kt` usa `SharedPreferences("vks_client_prefs")` com chaves snake_case/camelCase e ainda não persiste o pareamento ativo isolado.
5. **Pequenas inconsistências internas do Windows:**
   - `Client\App.cs:15-16` exibe `"Video Kiosk Sync Client"` (com espaços) no handler global de exceção, enquanto `Shared\AppInfo.cs:12` e `Client\MainWindow.cs` usam `"VideoKioskSync Client"`.
   - `Client\MainWindow.cs:1818` redefine nome de operador em branco para `"Usuario1"`, enquanto `Client\PairingDialog.cs:454,739` usa `Environment.MachineName` quando `_txtClientName` está em branco.
   - `Client\SyncApiClient.cs:356-359` (`UploadMedia`) envia apenas `Authorization` e `X-Session-Id` (opcional), omitindo `X-Client-Name` e `X-Client-Hostname` (que o servidor também não exige nessa rota).
   - `Client\MainWindow.cs:1048,1823` exibe no rodapé `Operador: {ClientName} ({Environment.MachineName})`; no Android, o equivalente idiomático é `Build.MODEL` / `deviceHostname`.

---

## 2. Inventário de Referência (`Client/` + `Shared/`) vs Projeto Android (`Android/`)

### 2.1 Referência Windows (`VideoKioskSync\`)

O executável `VideoKioskSync Client.exe` é compilado a partir da lista explícita definida em `build-client.rsp` (`13` fontes `.cs` + ícone + manifesto):

| Grupo | Arquivo | Linhas | Responsabilidade |
| --- | --- | --- | --- |
| Build / Manifesto | `build-client.rsp` | 1–33 | Resposta do compilador `csc.exe`: `/target:winexe`, `/win32icon:icone.ico`, `/win32manifest:app.manifest`, `/out:"VideoKioskSync Client.exe"`, lista dos 13 arquivos `.cs`. |
| Build / Manifesto | `app.manifest` | 1–23 | `VideoKioskSync.app`, `asInvoker`, suporte Win10/11, `dpiAwareness=PerMonitorV2`. |
| Build / Manifesto | `icone.ico` | binário | Ícone embutido no `.exe` e carregado por `UiStyles.GetAppIcon()`. |
| Docs | `README.md` | 1–126 | Documentação oficial de arquitetura, pareamento, modos, API REST e build. |
| `Client\` (8) | `Client\AssemblyInfo.cs` | 1–12 | Metadados (`VideoKioskSync Client v1.0`, `WJR - HITSS`, `WJR - William Jr \| 2026`). |
| `Client\` (8) | `Client\App.cs` | 1–26 | Ponto de entrada WPF (`STAThread Main`), `DispatcherUnhandledException` global. |
| `Client\` (8) | `Client\ClientConfig.cs` | 1–237 | Persistência JSON, migração legada, histórico até 15 totens, favoritos no topo. |
| `Client\` (8) | `Client\DiscoveryClient.cs` | 1–105 | `DiscoverTotems` (UDP 8898 dual-burst) e `TryFindTotemByUuid`. |
| `Client\` (8) | `Client\SyncApiClient.cs` | 1–489 | Cliente HTTP REST, cabeçalhos, upload raw stream `ContentLength`, callback `SessionLost` (HTTP 423). |
| `Client\` (8) | `Client\PairingDialog.cs` | 1–849 | Modal de pareamento: histórico, scan UDP, `[Pareado]`/`[Novo]`, parser IP/IPv6/porta, PIN 6 dígitos, `Desparear Atual`. |
| `Client\` (8) | `Client\FolderDialog.cs` | 1–371 | Modal de pasta remota: atalhos (`Desktop`, `Videos`, `C:\`), validação e preview local. |
| `Client\` (8) | `Client\MainWindow.cs` | 1–2114 | UI completa WPF + `PromptDialog` (`2046–2113`), máquina de estados, telemetria 2s, reconexão 10s, confirmações. |
| `Shared\` (5) | `Shared\AppInfo.cs` | 1–78 | Constantes (`8899`, `8898`, `15s`, `2s`, `"v1.0"`) e cálculo de endereços broadcast IPv4. |
| `Shared\` (5) | `Shared\Models.cs` | 1–140 | DTOs de descoberta, info, pareamento, sessão, status, mídia, config e `ApiResponse`. |
| `Shared\` (5) | `Shared\Theme.cs` | 1–268 | Paleta oficial Notion Document Dark & Light (tokens hex exatos). |
| `Shared\` (5) | `Shared\UiStyles.cs` | 1–725 | Estilos compartilhados, ícones SVG 24x24 e `GetAppIcon()`. |
| `Shared\` (5) | `Shared\FolderBrowser.cs` | 1–194 | Diálogo nativo Win32 `SHBrowseForFolder` (não conectado a botão em `FolderDialog`). |

*(Contrapartes do servidor verificadas para validação de protocolo: `Player\ApiRouter.cs` 1–573, `Player\HttpServer.cs` 1–485, `Player\DiscoveryService.cs` 1–139, `Player\SessionManager.cs` 1–245, `Player\PairingService.cs` 1–122.)*

### 2.2 Projeto Android (`VideoKioskSync\Android\`)

Foram inspecionados todos os **15 arquivos** não pertencentes a `build/` nem binários `.apk`:

| # | Arquivo | Linhas | Papel Atual |
| --- | --- | --- | --- |
| 1 | `Android/settings.gradle.kts` | 1–16 | `rootProject.name = "VideoKioskSyncClient"`, `:app`, repositórios `google()` e `mavenCentral()`. |
| 2 | `Android/build.gradle.kts` | 1–5 | AGP `8.7.2`, Kotlin Android `2.0.21`, Kotlin Compose `2.0.21`. |
| 3 | `Android/gradle.properties` | 1–4 | `-Xmx2048m -Dfile.encoding=UTF-8`, `android.useAndroidX=true`, `nonTransitiveRClass=true`. |
| 4 | `Android/local.properties` | 1 | `sdk.dir=C:\Users\WJR\AppData\Local\Android\Sdk`. |
| 5 | `Android/README.md` | 1–16 | Documenta JDK 17, SDK 35, `usesCleartextTraffic="true"` (8899) e `MulticastLock` (8898). |
| 6 | `Android/app/build.gradle.kts` | 1–53 | `namespace = "com.wjr.videokiosksync.client"`, `compileSdk = 35`, `minSdk = 26`, `targetSdk = 35`, `versionCode = 1`, `versionName = "1.0"`, Java/Kotlin 17, Compose BOM `2024.10.01`, `material3`, `material-icons-extended`. **Zero** dependências `testImplementation` ou `androidTestImplementation`. |
| 7 | `Android/app/src/main/AndroidManifest.xml` | 1–26 | Permissões `INTERNET`, `ACCESS_NETWORK_STATE`, `ACCESS_WIFI_STATE`, `CHANGE_WIFI_MULTICAST_STATE`; `<application usesCleartextTraffic="true">` **sem `android:icon` nem `android:roundIcon`**; `MainActivity` `MAIN`/`LAUNCHER` (`adjustResize`). |
| 8 | `Android/app/src/main/res/values/strings.xml` | 1–3 | `app_name = "VideoKioskSync Client"`. |
| 9 | `Android/app/src/main/res/values/themes.xml` | 1–3 | `Theme.VideoKioskSyncClient` (`android:Theme.Material.NoActionBar`). |
| 10 | `Android/.../model/Models.kt` | 1–87 | 8 data classes (`SavedTotemEntry`, `DiscoveredTotem`, `InfoResponse`, `PairResponse`, `SessionResponse`, `StatusResponse`, `MediaItem`, `FolderResponse`). Faltam `TotemConfigResponse`, `ApiResponse`, além de `activeClientHostname`/`activeClientIp` em `SessionResponse`. |
| 11 | `Android/.../data/ClientStorage.kt` | 1–122 | `SharedPreferences("vks_client_prefs")`: `clientName`, `darkTheme`, `getSavedTotems`, `upsertTotem` (limite 15), `toggleFavorite`, `removeTotem`. Faltam chaves de pareamento ativo e métodos `clearPairing`, `setActivePairing`, `findSavedTotem`. |
| 12 | `Android/.../network/DiscoveryClient.kt` | 1–123 | UDP 8898 com `MulticastLock`, payload `DISCOVER_VIDEOKIOSK`, reenvio em 700ms (2500ms total). Faltam alvo `127.0.0.1`, chave case-insensitive, `findTotemByUuid` e parser puro testável. |
| 13 | `Android/.../network/SyncApiClient.kt` | 1–369 | Cliente REST via `HttpURLConnection`. Faltam `getConfig`, `getFolder`, `onSessionLost`, `isReadOnly`, e `uploadMedia` usa `setChunkedStreamingMode` quando `fileSize <= 0` além de `readTimeout=60000`. |
| 14 | `Android/.../ui/VksViewModel.kt` | 1–484 | `AndroidViewModel` com estados Compose, scan UDP, conexão, telemetria 2s, controles e upload. Faltam reconexão automática 10s, recuperação UDP na telemetria, verificação de `TotemId` e `/api/config`, `userReleasedControl`, atualização ao vivo do observador, progresso de upload na MainThread e liberação de sessão ao sair. |
| 15 | `Android/.../MainActivity.kt` | 1–472 | `MainActivity` + `VksClientApp` + `PairingDialogModal`. Paleta hardcoded fora dos tokens Notion, diálogos de confirmação ausentes e lacunas em cards/badges/ações. |

**Diretórios ausentes no projeto Android baseline:** `Android/app/src/test`, `Android/app/src/androidTest`, `Android/app/src/main/res/mipmap-*` e `Android/app/src/main/res/drawable/`.

---

## 3. Análise dos APKs (Compilado vs Pré-existente) e Build/Testes Baseline

### 3.1 Resultados de Build e Testes Gradle (Baseline)

Executado com `JAVA_HOME=C:\Users\WJR\AppData\Local\Android\jdk-17` e `ANDROID_HOME=C:\Users\WJR\AppData\Local\Android\Sdk`:

- **Compilação (`gradle.bat assembleDebug --console=plain`):**
  - Código de saída: **`0`** (`BUILD SUCCESSFUL in 16s`, `35 actionable tasks: 35 up-to-date`).
  - Artefato gerado: `Android\app\build\outputs\apk\debug\app-debug.apk`.
- **Testes unitários (`gradle.bat testDebugUnitTest --console=plain`):**
  - Código de saída: **`0`** (`BUILD SUCCESSFUL in 2s`, `19 actionable tasks: 19 up-to-date`).
  - Saída das tasks: `:app:compileDebugUnitTestKotlin NO-SOURCE`, `:app:compileDebugUnitTestJavaWithJavac NO-SOURCE`, `:app:testDebugUnitTest NO-SOURCE`.
  - **Resultado real:** **0 testes unitários** e **0 testes instrumentados**.

### 3.2 Comparativo Binário, Manifesto e DEX dos APKs

| Propriedade | APK Compilado (`Android\app\build\outputs\apk\debug\app-debug.apk`) | APK Pré-existente (`Android\VideoKioskSync-Client-debug.apk`) | Observação |
| --- | --- | --- | --- |
| Tamanho exato | `15.737.911` bytes | `15.737.911` bytes | Idênticos |
| Timestamp | `26/11/2026 21:05:42` | `26/11/2026 21:05:42` | Idênticos |
| Hash SHA-256 | `78C982CC724E9A3EA86C3D29C4344E827D6FC4E59C53F3930E7CF848A416B9CB` | `78C982CC724E9A3EA86C3D29C4344E827D6FC4E59C53F3930E7CF848A416B9CB` | **Idênticos byte a byte** |
| `package` (`aapt2 dump badging`) | `com.wjr.videokiosksync.client` | `com.wjr.videokiosksync.client` | Conforme esperado |
| `versionCode` / `versionName` | `1` / `'1.0'` | `1` / `'1.0'` | Conforme esperado |
| `minSdk` / `targetSdk` / `compileSdk` | `26` / `35` / `35` (`platformBuildVersionName='15'`) | `26` / `35` / `35` (`platformBuildVersionName='15'`) | Conforme esperado |
| `application` `label` / `icon` | `label='VideoKioskSync Client'` / **`icon=''`** | `label='VideoKioskSync Client'` / **`icon=''`** | **Sem ícone de launcher (`mipmap`)** |
| Flags de manifesto (`xmltree`) | `application-debuggable`, `allowBackup=true`, `supportsRtl=true`, **`usesCleartextTraffic=true`**, `extractNativeLibs=false`, `CoreComponentFactory` | Idêntico | `usesCleartextTraffic=true` OK para HTTP LAN |
| Permissões (5) | `INTERNET`, `ACCESS_NETWORK_STATE`, `ACCESS_WIFI_STATE`, `CHANGE_WIFI_MULTICAST_STATE`, `com.wjr.videokiosksync.client.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION` | Idêntico | Todas presentes |
| Features implícitas | `android.hardware.faketouch`, `android.hardware.wifi` | Idêntico | OK |
| Atividades / Providers / Receivers / Services | `MainActivity` (`exported=true`, `MAIN`/`LAUNCHER`, `adjustResize`, `icon=''`); `InitializationProvider` (`exported=false`, EmojiCompat/ProcessLifecycle/ProfileInstaller); `ProfileInstallReceiver` (`exported=true`, `DUMP`); **0 Services** | Idêntico | OK (sem services requeridos) |
| Arquivos DEX (`ZipFile`) | 7 DEX (`classes.dex` `44.294.836` B; `classes2..7.dex` `33.360` / `217.996` / `60.456` / `61.200` / `30.748` / `9.338.088` B) | Idênticos | Multi-DEX Compose/Material3 |
| Pacote app no DEX (`apkanalyzer`) | `com.wjr.videokiosksync.client`: `1.156` métodos definidos, `1.157` referenciados, `154.564` bytes (`.model` 8 classes, `.ui` `VksViewModel`+19, `.network` `DiscoveryClient`+`SyncApiClient`+33, `.data` `ClientStorage`+1, raiz `MainActivity`+helpers) | Idêntico | Reflete exatamente os 6 arquivos `.kt` atuais |
| Bibliotecas nativas (`lib/`) | 4 ABIs (`arm64-v8a`: `10.096` B, `armeabi-v7a`: `7.252` B, `x86`: `9.284` B, `x86_64`: `10.760` B) de `libandroidx.graphics.path.so` | Idênticas | Dependência Compose graphics |
| Recursos `res/mipmap*` e `assets/` | **Ausentes** (`0` arquivos) | **Ausentes** (`0` arquivos) | Falha de empacotamento (`F31`) |

---

## 4. Matriz Comparativa Completa de Recursos (`F01`–`F31` + `F32`)

Como `app-debug.apk` e `VideoKioskSync-Client-debug.apk` são compilações idênticas byte a byte do código atual de `Android/`, os status individuais das três colunas alvo são detalhados explicitamente abaixo por domínio funcional (`A`–`G` + Empacotamento/Testes).

### Domínio A — Descoberta na Rede e Pareamento (`F01`–`F08`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F01** | Descoberta UDP LAN Broadcast (`8898`) | `Client\DiscoveryClient.cs:9-84`, `Shared\AppInfo.cs:16-17,21-59`, `Shared\Models.cs:17-23` | `parcial` | `parcial` | `parcial` | `DiscoveryClient.kt:16-122` envia `"DISCOVER_VIDEOKIOSK"` na porta `8898` com `MulticastLock` em `0ms` e `>=700ms` por `2500ms`. **Lacunas:** (1) `getBroadcastAddresses()` (`102-122`) ignora loopback e não inclui `127.0.0.1` (`includeLoopback`); (2) mapa `results` (`25, 72-73`) usa chave sensível a maiúsculas/minúsculas em `totemId` (Windows usa `OrdinalIgnoreCase`); (3) `optString("TotemName", ip)` não trata string vazia `""`; (4) não há helper puro `parseDiscoveryResponse` para testes JVM. |
| **F02** | Re-descoberta por `TotemId` (DHCP) | `Client\DiscoveryClient.cs:86-103`, `Client\PairingDialog.cs:476-503`, `Client\MainWindow.cs:1139-1198` | `parcial` | `parcial` | `parcial` | `DiscoveryClient.kt` não possui `findTotemByUuid`. `VksViewModel.connectSaved` (`96-107`) faz fallback via `discoverTotems(..., 2000)` se `getInfo()` falhar, **porém** (`115`) não verifica divergência `info.totemId != entry.totemId` (caso outro totem tenha assumido o IP antigo) e `refreshStatusOnce` (`434-467`) nunca executa recuperação UDP em queda de telemetria. |
| **F03** | Scan automático ao abrir Pareamento e rótulos `[Pareado]` / `[Novo]` | `Client\PairingDialog.cs:63-67,594-654` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:93-96` dispara `vm.scanNetwork()` ao abrir `PairingDialogModal`. **Lacunas:** (1) itens descobertos (`MainActivity.kt:439`) exibem apenas `"${t.totemName} (${t.ipAddress})"` sem porta `:httpPort` nem sufixo `"  [Pareado]"` / `"  [Novo — requer PIN]"`; (2) o toque no item (`436`) apenas preenche `manualHost`, sem rastrear `totemId`/`totemName` selecionados nem destacar visualmente o item ativo. |
| **F04** | Entrada manual Host/IP:Porta e Parser | `Client\PairingDialog.cs:212-263,656-715` | `divergente` | `divergente` | `divergente` | Campo `manualHost` (`MainActivity.kt:443-449`) fica sempre expandido (no Windows é `Expander` retrátil). **Divergência crítica:** `VksViewModel.parseHostAndPort` (`469-478`) restringe porta a `1024..65535` (Windows aceita `1..65535`) e usa `lastIndexOf(':')` (`471`), corrompendo literais IPv6 como `[::1]:8899` ou `[::1]`; além disso, digitar em `manualHost` não limpa totem selecionado nem consulta `findSavedTotem`. |
| **F05** | Fluxo de pareamento com PIN numérico de 6 dígitos | `Client\PairingDialog.cs:160-189,717-816`, `Client\SyncApiClient.cs:56-92` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:450-457` filtra `<= 6` dígitos e `VksViewModel.pairAndConnect` (`132-180`) executa `getInfo` → `pair` → `acquireSession`. **Lacunas:** (1) atalho de PIN vazio para totem salvo (`140`) compara apenas `lastKnownIp` (falha se IP mudou no scan UDP e `totemId` é conhecido); (2) sem ação IME `Done` para enviar; (3) sem pré-checagem `GET /api/config` antes de adquirir sessão. |
| **F06** | Histórico de totens salvos, conexão em 1 clique e pré-checagem de token | `Client\ClientConfig.cs:7-15,130-180,204-207`, `Client\PairingDialog.cs:340-554,742-749`, `Client\SyncApiClient.cs:325-336` | `parcial` | `parcial` | `parcial` | `ClientStorage.kt:26-81` salva até 15 e exibe até 5 (`MainActivity.kt:409`). **Lacunas:** (1) `connectSaved` (`VksViewModel.kt:116`) pula `GET /api/config` e chama `acquireSession()` direto, nem foca/pré-seleciona o PIN em `401`; (2) não trata incompatibilidade de `TotemId` (`115`); (3) linha do histórico (`MainActivity.kt:418-421`) omite `httpPort`, `lastConnected` e botão explícito `"Conectar"`; (4) título usa `"ÚLTIMOS ACESSOS (FAVORITOS)"` em vez de `"ÚLTIMOS ACESSOS (PAREADOS)"`. |
| **F07** | Fixação de Favoritos (`★`) | `Client\ClientConfig.cs:182-202`, `Client\PairingDialog.cs:370-398` | `parcial` | `parcial` | `parcial` | `ClientStorage.toggleFavorite` (`83-92`), ordenação `sortedByDescending { it.isFavorite }` (`103-105`) e botão estrela `#EAB308` (`MainActivity.kt:411-417`) existem e persistem. **Lacuna:** `MainActivity.kt:419` não prefixa `"★ "` no nome dos totens favoritados. |
| **F08** | Despareamento (revogação remota e remoção local) | `Client\MainWindow.cs:304-309,1777-1808,1889-1910`, `Client\PairingDialog.cs:305-313,420-430,818-835`, `Client\SyncApiClient.cs:159-173`, `Client\ClientConfig.cs:120-128,209-235` | `parcial` | `parcial` | `parcial` | Existem `"Desparear"` principal (`MainActivity.kt:150-156`) e remoção por linha no histórico (`422-424`). **Lacunas:** (1) `"Desparear"` principal **não tem diálogo de confirmação** (`"Desparear Totem"`); (2) botão `"Desparear"` fica oculto quando `!vm.isConnected` (`143`) em vez de visível sempre que pareado; (3) **ausente botão `"Desparear Atual"`** no modal de pareamento; (4) `SyncApiClient.unpair()` (`117-122`) ignora `Success=false` no JSON; (5) `unpairCurrent()` não chama `clearPairing()` dedicado. |

### Domínio B — Controle de Sessão Exclusiva e Modo Observador (`F09`–`F13`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F09** | Sessão exclusiva vs Modo Observador (somente leitura) | `Client\SyncApiClient.cs:94-127`, `Client\MainWindow.cs:406-462,1223-1263,1917-1940`, `Player\SessionManager.cs:92-152` | `parcial` | `parcial` | `parcial` | `isObserverMode` desabilita a maioria dos controles (`MainActivity.kt:180`). **Lacunas:** (1) `SessionResponse` (`Models.kt:41-49`) e `acquireSession` (`SyncApiClient.kt:84-92`) omitem `activeClientHostname` e `activeClientIp`; (2) `refreshStatusOnce` (`VksViewModel.kt:458-466`) não atualiza dinamicamente o texto de `observerBanner` quando o usuário já está em Modo Observador (ex.: troca de operador ativo ou sessão liberada); (3) `Checkbox`es de upload (`MainActivity.kt:274, 278`) permanecem habilitados quando `!canControl`. |
| **F10** | Liberação voluntária de controle (`Desconectar`) | `Client\MainWindow.cs:297-302,1757-1775,1932`, `Client\SyncApiClient.cs:149-157` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:145-149` e `VksViewModel.disconnectSessionOnly` (`190-198`) chamam `releaseSession()`, ativam `isObserverMode = true` e preservam pareamento. **Lacunas:** (1) **ausente confirmação Sim/Não** (`"Liberar Controle"`); (2) **ausente flag `userReleasedControl`** para impedir reaquisição automática em `F13`. |
| **F11** | Assumir controle (`Assumir Controle`) | `Client\MainWindow.cs:445-449,1733-1755` | `parcial` | `parcial` | `parcial` | Botão em `MainActivity.kt:173` chama `VksViewModel.assumeControl()` (`221-234`). **Lacunas:** (1) condição `if (sess != null && !sess.isReadOnly)` (`226`) não verifica `sess.success` (uma resposta de erro pode vir com `isReadOnly=false`); (2) não limpa `userReleasedControl`; (3) não exibe confirmação informativa de sucesso nem dispara `refreshFiles()` imediato. |
| **F12** | Desbloqueio forçado (`Forçar Liberação`) | `Client\MainWindow.cs:451-455,1706-1731`, `Client\SyncApiClient.cs:175-187` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:174` + `VksViewModel.forceUnlock` (`236-246`) chamam `forceUnlock()` e `assumeControl()`. **Lacunas:** (1) **ausente diálogo de confirmação Sim/Não** (`"Forçar Desbloqueio"` — `"Isso desconectará o operador atual."`); (2) estilizado como `OutlinedButton` neutro em vez de botão de perigo (`Danger`); (3) não limpa `userReleasedControl`. |
| **F13** | Reaquisição automática de sessão e tratamento de HTTP `423` / `401` | `Client\SyncApiClient.cs:15-37,443-487`, `Client\MainWindow.cs:1112-1124,1307-1343` | `divergente` | `divergente` | `divergente` | **Divergência crítica:** (1) `SyncApiClient.kt` **não possui callback `onSessionLost`** nem propriedade `isReadOnly`; no `sendHttp` (`354-356`), HTTP `423`/`401` apenas zera `sessionId` silenciosamente sem transicionar o cliente imediatamente para Modo Observador (e `uploadMedia` em `297-302` sequer limpa `sessionId` em `423`/`401`); (2) `refreshStatusOnce` (`VksViewModel.kt:458-466`) **nunca tenta reaquisição automática** quando `!s.hasActiveSession && !userReleasedControl`; (3) não atualiza `observerBanner` em tempo real enquanto está em Modo Observador. |

### Domínio C — Telemetria, Reprodução e Reconexão (`F14`–`F16`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F14** | Polling de telemetria / heartbeat a cada 2 segundos | `Shared\AppInfo.cs:18-19`, `Client\MainWindow.cs:1070-1078,1261,1265-1365`, `Client\SyncApiClient.cs:189-200` | `presente` | `presente` | `presente` | `VksViewModel.startTelemetry` (`424-432`) executa `while (isActive) { refreshStatusOnce(); delay(2000) }` via `SyncApiClient.getStatus()` (`124-150`, timeout `4000ms`, com `Authorization`, `X-Client-Name`, `X-Client-Hostname` e `X-Session-Id`). *(Detalhe menor: usa literal `2000` em vez de constante `AppInfo.HEARTBEAT_INTERVAL_MS` e não pausa durante reconexão.)* |
| **F15** | Sincronização de mídia atual, progresso e badge de status | `Client\MainWindow.cs:473-535,1301-1305,1367-1459` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:184-200` e `VksViewModel.kt:454-457` exibem título, barra `0..1` e tempos. **Lacunas:** (1) badge (`187`) só alterna `"REPRODUZINDO"` / `"PAUSADO"`, faltando estado `"PARADO"` quando ocioso/desconectado; (2) nome da mídia (`190`) omite fallback para `status.currentFile` antes de `"Nenhuma mídia em reprodução"`; (3) renomeação remota recebida em `s.totemName` (`455-457`) atualiza apenas memória e não persiste em `ClientStorage`. |
| **F16** | Detecção offline (3 falhas) e auto-reconexão throttled (10s) | `Client\MainWindow.cs:345-404,1126-1221,1279-1299,1347-1360` | `divergente` | `divergente` | `divergente` | `VksViewModel.kt:438-443` marca offline após `consecutiveFailures >= 3` e exibe banner `"Tentando reconectar..."`. **Divergência crítica:** (1) **não existe lógica de reconexão automática** (nunca faz throttle de 10s, nunca chama `acquireSession()`, nunca valida `TotemId` nem aciona busca UDP `findTotemByUuid` por DHCP); (2) o banner offline (`MainActivity.kt:162-166`) exibe apenas texto, **sem os 3 botões de ação** (`"Reconectar"`, `"Buscar"`, `"Novo PIN"`). |

### Domínio D — Transporte e Áudio (`F17`–`F18`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F17** | Controles de transporte (`Anterior`, `Play/Pause`, `Stop`, `Próximo`) | `Client\MainWindow.cs:538-605`, `Client\SyncApiClient.cs:247-260`, `Player\ApiRouter.cs:139-153` | `presente` | `presente` | `presente` | `MainActivity.kt:202-220`, `VksViewModel.sendControl` (`248-258`) e `SyncApiClient.sendControl` (`176-181`) implementam as 4 ações (`prev`, `play`/`pause`, `stop`, `next`) com guarda `canControl`, timeout `3000ms`, feedback de erro e atualização imediata de status. |
| **F18** | Controle remoto de Mudo / Som | `Client\MainWindow.cs:606-619,745-780,1408-1417,1444-1453,1976-1991`, `Client\SyncApiClient.cs:262-276` | `parcial` | `parcial` | `parcial` | Botão de mudo no card Now Playing (`MainActivity.kt:221-223`, `VksViewModel.toggleMute` `278-285`) funciona via `POST /api/control/mute`. **Lacuna:** **ausente a linha sincronizada `ÁUDIO`** (`"Mute"` / `"Som Ligado"` com botão de alternância e status) dentro do card de Configurações do Totem (`MainWindow.cs:745-780`). |

### Domínio E — Gestão de Arquivos, Pasta e Upload (`F19`–`F23`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F19** | Lista de mídias remotas e atualização | `Client\MainWindow.cs:905-989,1461-1555`, `Client\SyncApiClient.cs:202-213` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:228-265`, `VksViewModel.refreshFiles` (`334-344`) e `SyncApiClient.getMediaList` (`152-174`) listam arquivos via `GET /api/media`. **Lacunas:** (1) linhas omitem a pílula de índice `01`, `02` com zero à esquerda; (2) sem destaque visual de item selecionado/em reprodução; (3) `SyncApiClient` não expõe método `getFolder()` (`GET /api/folder`). |
| **F20** | Selecionar e reproduzir mídia específica | `Client\MainWindow.cs:973-1000,1557-1583`, `Client\SyncApiClient.cs:231-245` | `parcial` | `parcial` | `parcial` | Clique na linha (`MainActivity.kt:246`) chama `selectMedia` (`POST /api/control/select`). **Lacunas:** (1) sem seleção prévia de item + botão explícito `"Tocar Agora"` (e duplo toque); (2) sem atualização otimista imediata do nome da mídia em reprodução. |
| **F21** | Exclusão remota de mídia | `Client\MainWindow.cs:1002-1007,1585-1619`, `Client\SyncApiClient.cs:278-291` | `parcial` | `parcial` | `parcial` | Ícone lixeira (`MainActivity.kt:258-260`) chama `DELETE /api/media/{encoded}` (`SyncApiClient.kt:234-240`) e atualiza a lista. **Lacuna:** **ausente diálogo de confirmação Sim/Não** (`"Confirmar Exclusão Remota"`) antes de apagar. |
| **F22** | Configuração remota da pasta de mídias (`FolderDialog`) | `Client\FolderDialog.cs:1-371`, `Client\MainWindow.cs:1621-1632`, `Client\SyncApiClient.cs:215-229`, `Shared\FolderBrowser.cs:1-194` | `parcial` | `parcial` | `parcial` | `MainActivity.kt:363-385` exibe modal com input e atalhos `Desktop`, `Videos`, `C:\` via `POST /api/folder`. **Lacunas:** (1) `MainActivity.kt:364` faz `vm.currentFolder.removePrefix("Pasta: ")`, **vazando mensagens placeholder** (`"Nenhum totem conectado"` / `"Totem despareado"`) para dentro do campo quando não há caminho real; (2) `changeRemoteFolder` (`VksViewModel.kt:323`) ignora caminho vazio silenciosamente sem mensagem de validação; (3) sem espera de `400ms` antes de `refreshFiles()`; (4) sem aviso explicativo de caminho remoto no Windows. *(Nota: no Windows, `Shared\FolderBrowser.cs` e `FolderDialog.OnBrowseFolderClick` existem no código, mas também não estão ligados a botão em `BuildUi`.)* |
| **F23** | Upload de mídia por stream binário com progresso | `Client\MainWindow.cs:797-903,1634-1704`, `Client\SyncApiClient.cs:338-400`, `Player\HttpServer.cs:424` | `divergente` | `divergente` | `divergente` | **Divergências críticas:** (1) `SyncApiClient.kt:262` usa `setChunkedStreamingMode(65536)` quando `fileSize <= 0`, **incompatível com `Player\HttpServer.cs:424`** (que lê apenas o cabeçalho `Content-Length` e grava arquivo de 0 bytes em `Transfer-Encoding: chunked`); (2) `VksViewModel.kt:380-383` altera `uploadProgress` e `uploadStatusText` (estados Compose) diretamente a partir de `Dispatchers.IO` em vez da MainThread; (3) `readTimeout = 60000` (`SyncApiClient.kt:257`) em vez de `300000` ms (`5 min` no Windows); (4) `uploadMedia` ignora tratamento HTTP `423`/`401` (`onSessionLost`); (5) `Checkbox`es (`MainActivity.kt:274, 278`) ignoram `canControl`, não há resumo prévio `Nome (MB)` antes de enviar e filtro `OpenDocument` (`282`) omite fallback de extensão para `.mkv`/`.avi`/`.wmv`. |

### Domínio F — Configurações Remotas do Totem (`F24`–`F26`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F24** | Configuração remota do modo de inicialização | `Client\MainWindow.cs:631-710,1419-1437,1942-1957`, `Client\SyncApiClient.cs:293-307` | `parcial` | `parcial` | `parcial` | 3 `FilterChip`s (`Normal`, `Kiosk`, `Task`) funcionam (`MainActivity.kt:303-308`). **Lacunas:** (1) rótulo abreviado `"Área Trab."` em vez de `"Área de Trabalho"`; (2) **ausente badge ao vivo** (`"Inicialização Desativada"`, `"Kiosk Ativo"`, `"Área de Trabalho Ativa"`); (3) **ausente botão `(i)` e diálogo informativo** explicando os 3 modos (adaptação touch equivalente ao `ToolTip` de `_btnRemoteInfo` no Windows). |
| **F25** | Configuração remota de repetição / loop | `Client\MainWindow.cs:714-742,1439-1442,1959-1974`, `Client\SyncApiClient.cs:309-323` | `parcial` | `parcial` | `parcial` | 2 `FilterChip`s em `MainActivity.kt:309-313`. **Lacunas:** (1) rótulos `"Arquivo Atual"` / `"Toda a Pasta"` divergem dos oficiais `"Repetir o Arquivo Selecionado"` / `"Repetir Conteúdo da Pasta"`; (2) estado selecionado ignora reconciliação `playlistMode && !loopSingle`; (3) `SyncApiClient.setLoopMode(playlistMode)` não expõe parâmetro explícito `loopMode` conforme contrato. |
| **F26** | Renomeação remota do Totem (`Identificação`) | `Client\MainWindow.cs:260-266,1828-1856,2046-2113`, `Client\SyncApiClient.cs:129-147` | `parcial` | `parcial` | `parcial` | Diálogo de renomeação funciona quando operador exclusivo (`MainActivity.kt:85-89, 324-344`). **Lacunas:** (1) botão fica oculto quando offline ou observador (`85`) em vez de visível e desabilitado; (2) sem confirmação visual de sucesso ao salvar. |

### Domínio G — Identificação do Operador, Tema, Persistência e Ciclo de Vida (`F27`–`F30`)

| ID | Recurso | Referência Windows (`Client/` + `Shared/`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F27** | Identificação do Operador (`Alterar Nome`) | `Client\ClientConfig.cs:33,88`, `Client\MainWindow.cs:1040-1064,1810-1826`, `Client\PairingDialog.cs:192-207,453-454,737-740` | `parcial` | `parcial` | `parcial` | Rodapé permite editar `operatorName` com fallback `"Usuario1"` (`MainActivity.kt:117-122, 346-361`, `VksViewModel.kt:65-70`). **Lacunas:** (1) rodapé omite o modelo do dispositivo `({DeviceModel})` ao lado do nome; (2) não permite editar o nome do operador dentro do modal de pareamento. |
| **F28** | Alternância de tema Claro/Escuro e Paleta Notion | `Shared\Theme.cs:6-268`, `Shared\UiStyles.cs:8-80`, `Client\MainWindow.cs:189-212,317-336` | `divergente` | `divergente` | `divergente` | Alternância e persistência funcionam (`VksViewModel.toggleTheme` `60-63`). **Divergências:** (1) `MainActivity.kt:46-60` define cores fora da paleta oficial Notion (`#38BDF8`, `#0284C7`, `#F7F7F5`, `#F0F0EC`) em vez dos tokens de `Shared\Theme.cs` (`#5CC4E8`, `#102833`, `#2EAADC`, `#F9F8F6`, `#F7F6F3`, `#37352F`, `#E6E5E1`, `#2DA48E`/`#0F7B6C`, `#F2994A`/`#B45309`, `#EB5757`/`#C93838`); (2) não há arquivo `ui/theme/Theme.kt`; (3) banners offline/observador usam `errorContainer`/`tertiaryContainer` genéricos do Material 3. |
| **F29** | Persistência local de configuração | `Client\ClientConfig.cs:7-236` | `parcial` | `parcial` | `parcial` | `ClientStorage.kt:11-122` persiste `client_name`, `dark_theme` e `saved_totems` (limite 15, favoritos primeiro). **Lacunas:** faltam chaves dedicadas do pareamento ativo (`pairedTotemId`, `pairedTotemName`, `lastKnownIp`, `httpPort`, `authToken`, `isPaired`), além dos métodos `clearPairing()`, `setActivePairing()`, `findSavedTotem()` e restauração do último totem ao iniciar. |
| **F30** | Liberação de sessão no ciclo de vida e resiliência a exceções | `Client\App.cs:12-20`, `Client\MainWindow.cs:1080-1097`, `Client\SyncApiClient.cs:149-157` | `ausente` | `ausente` | `ausente` | `VksViewModel.onCleared()` (`480-483`) cancela apenas `telemetryJob` e **não libera a sessão no Totem** (`POST /api/session/release`); `MainActivity` (`32-41`) não observa ciclo de vida (`DefaultLifecycleObserver`/`ProcessLifecycleOwner`) nem possui proteção adicional ao fechar/sair. O totem permanece bloqueado pelo TTL de `15s`. |

### Empacotamento e Verificação Automatizada (`F31`–`F32`)

| ID | Recurso | Referência Windows / Escopo | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente (`VideoKioskSync-Client-debug.apk`) | Evidências Android e Lacunas / Divergências Exatas |
| --- | --- | --- | --- | --- | --- | --- |
| **F31** | Empacotamento APK, ícone de launcher (`mipmap`) e relatório R1 | `build-client.rsp:1-7`, `app.manifest:1-23`, `Shared\UiStyles.cs:638-659`, Escopo R1/R2 | `ausente` *(ícone/relatório)* / `presente` *(build)* | `ausente` *(ícone)* / `presente` *(build)* | `ausente` *(ícone)* / `presente` *(build)* | `assembleDebug` gera APK válido (`com.wjr.videokiosksync.client`, SDK 26..35, 4 permissões de rede, `usesCleartextTraffic=true`), **porém** `AndroidManifest.xml:9-14` não declara `android:icon`/`android:roundIcon` (`aapt2` confirma **`icon=''`** e **zero** recursos `res/mipmap-*`). O relatório R1 é entregue nesta etapa M1. |
| **F32** | Suíte de testes automatizados e verificação E2E | `PROJECT.md` / Critérios de Aceitação R2 | `ausente` | `ausente` | `ausente` | `Android/app/build.gradle.kts:41-53` não possui nenhuma dependência de teste; `Android/app/src/test` e `androidTest` não existem; `gradle testDebugUnitTest` retorna `NO-SOURCE`. |

---

## 5. Matriz Comparativa de Protocolo, Endpoints REST/UDP, Armazenamento e Tema

### 5.1 Protocolo UDP (`8898`) e Todas as 23 Rotas HTTP REST (`8899`)

| Protocolo / Rota | Timeout Win | Timeout Android | Auth / Sessão Esperados (Server `ApiRouter.cs`) | Código Android (`Android/`) | APK Compilado (`app-debug.apk`) | APK Pré-existente | Diferenças de Implementação, Cabeçalhos, Status HTTP (`200/400/401/404/409/423/500`) e DTOs |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **UDP `8898`** (`DISCOVER_VIDEOKIOSK`) | `2500ms` (`2200` / `3000`) | `2500ms` (`2000` em `connectSaved`) | Aberto (`DISCOVER_RESPONSE` / `DISCOVER_BEACON`) | `parcial` | `parcial` | `parcial` | `DiscoveryClient.kt:20-122`: sem alvo `127.0.0.1`, chave `totemId` case-sensitive, sem guarda para `TotemName == ""`, sem `findTotemByUuid` e sem `parseDiscoveryResponse`. |
| `GET /api/info` | `2500ms` | `2500ms` | Aberto | `presente` | `presente` | `presente` | `SyncApiClient.kt:37-52`: analisa todos os 9 campos de `InfoResponse`. |
| `POST /api/pair` | `4000ms` | `4000ms` | Aberto (`PairRequest`) | `presente` | `presente` | `presente` | `SyncApiClient.kt:54-74`: envia `Pin`, `ClientName`, `Hostname` (Windows omite `Hostname`, aceito pelo servidor); atualiza `authToken`. |
| `POST /api/session/acquire` | `3000ms` | `3500ms` | Bearer (`SessionRequest`) | `parcial` | `parcial` | `parcial` | `SyncApiClient.kt:76-98`: timeout `3500ms` vs `3000ms`; **`SessionResponse` (`Models.kt:41-49`) omite `ActiveClientHostname` e `ActiveClientIp`**. |
| `POST /api/session/release` | `1500ms` | `1500ms` | Bearer + `X-Session-Id` | `presente` | `presente` | `presente` | `SyncApiClient.kt:100-108`: envia POST vazio (`Content-Length: 0`), limpa `sessionId` em `finally`. |
| `POST /api/session/force-unlock` | `3000ms` | `3000ms` | Bearer (sem `X-Session-Id`) | `presente` | `presente` | `presente` | `SyncApiClient.kt:110-115`: valida `Success`. |
| `POST /api/pair/unpair` | `3000ms` | `3000ms` | Bearer (`X-Session-Id` opcional) | `parcial` | `parcial` | `parcial` | `SyncApiClient.kt:117-122`: limpa `sessionId`, **mas ignora `Success: false`** retornado no JSON. |
| `GET /api/status` | `4000ms` | `4000ms` | Bearer + `X-Session-Id` (heartbeat se dono) | `presente` | `presente` | `presente` | `SyncApiClient.kt:124-150`: envia `Authorization`, `X-Client-Name`, `X-Client-Hostname`, `X-Session-Id` e analisa todos os campos de `StatusResponse`. |
| `GET /api/config` | `3000ms` | — | Bearer (`TotemConfigResponse`) | `ausente` | `ausente` | `ausente` | **Completamente ausente** em `SyncApiClient.kt` e `Models.kt` (`TotemConfigResponse`). Impede pré-checagem de token em `F06`. |
| `GET /api/media` | `4000ms` | `4000ms` | Bearer (`FolderResponse` com `Files`) | `presente` | `presente` | `presente` | `SyncApiClient.kt:152-174` (`getMediaList()`): analisa `FolderPath` e `Files`. |
| `GET /api/folder` | *(não usado no Win)* | — | Bearer (`FolderResponse` sem `Files`) | `ausente` | `ausente` | `ausente` | **Ausente** em `SyncApiClient.kt` (especificado no contrato de `PROJECT.md:88`). |
| `POST /api/folder` | `4000ms` | `4000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:226-232`: envia `FolderPath`, valida `Success`. |
| `POST /api/totem/rename` | `3000ms` | `3500ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:218-224`: envia `NewName`, valida `Success`. |
| `POST /api/media/upload` | `300000ms` (RW `60000ms`) | Connect `5000ms`, Read `60000ms` | Bearer + Sessão Exclusiva (stream binário + query) | `divergente` | `divergente` | `divergente` | `SyncApiClient.kt:242-307`: **(1) chama `setChunkedStreamingMode(65536)` se `fileSize <= 0`, incompatível com `Player\HttpServer.cs:424`**; (2) `readTimeout = 60000` vs `300000` ms; (3) ignora `423`/`401` (não limpa `sessionId` nem dispara `onSessionLost`). |
| `DELETE /api/media/{filename}` | `4000ms` | `4000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:234-240`: codifica segmento com `%20`, valida `Success`. |
| `POST /api/control/select` | `3000ms` | `3500ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:183-189`: envia `FileName`, valida `Success`. |
| `POST /api/control/play` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:176-181`: `sendControl("play")`. |
| `POST /api/control/pause` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:176-181`: `sendControl("pause")`. |
| `POST /api/control/stop` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:176-181`: `sendControl("stop")`. |
| `POST /api/control/next` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:176-181`: `sendControl("next")`. |
| `POST /api/control/prev` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:176-181`: `sendControl("prev")`. |
| `POST /api/control/mute` | `3000ms` | `3000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:191-197`: envia `Muted`, valida `Success`. |
| `POST /api/config/startup` | `4000ms` | `4000ms` | Bearer + Sessão Exclusiva | `presente` | `presente` | `presente` | `SyncApiClient.kt:210-216`: envia `StartupMode`, valida `Success`. |
| `POST /api/config/loop` | `4000ms` | `3500ms` | Bearer + Sessão Exclusiva | `parcial` | `parcial` | `parcial` | `SyncApiClient.kt:199-208`: `setLoopMode(playlistMode)` fixa `"playlist"`/`"single"` sem parâmetro explícito `loopMode` (`PROJECT.md:91`). |

**Regras Transversais HTTP (`200`, `400`, `401`, `404`, `409`, `423`, `500`):**
- No servidor (`Player\ApiRouter.cs`): `200` OK, `400` validação, `401` token inválido, `404` rota/arquivo ausente, `409` conflito de upload com `overwrite=false`, `423` sessão exclusiva ausente/expirada/roubada, `500` erro interno.
- No Windows (`Client\SyncApiClient.cs:443-487`): `HandleWebException` trata `423` limpando `_sessionId`, marcando `_isReadOnly = true` e disparando o evento `SessionLost(message)` (fallback `"Sessão bloqueada ou expirada no Totem. Assuma o controle para continuar."`), e `401` limpando `_sessionId`.
- No Android (`SyncApiClient.kt:297-302,348-358`): **`divergente`** — não existe `onSessionLost` nem `isReadOnly`, `sendHttp` apenas zera `sessionId` sem notificar o ViewModel, `uploadMedia` ignora `423`/`401` completamente, e o construtor usa `(host, port, ...)` em vez de `(baseUrl, ...)`.

### 5.2 Comparativo de Armazenamento (`ClientConfig.cs` vs `ClientStorage.kt`)

| Aspecto | Windows (`Client\ClientConfig.cs:7-236`) | Android (`ClientStorage.kt:11-122`) | Lacuna / Ação |
| --- | --- | --- | --- |
| Meio de persistência | JSON `%LOCALAPPDATA%\VideoKioskSync\client_settings.json` (`JavaScriptSerializer`) | `SharedPreferences("vks_client_prefs")` + JSONArray para `saved_totems` | Adequado ao ecossistema Android |
| Migração legada | Lê `sync_client_settings.json` (`VideoKioskSync\` ou `VideoKiosk\`) e migra pareamento único legado | Nenhuma | Não aplicável em instalação Android limpa |
| Pareamento ativo | `PairedTotemId`, `PairedTotemName`, `LastKnownIp`, `HttpPort` (`8899`), `AuthToken`, `IsPaired` | **Ausente** (existe apenas a lista `saved_totems`) | Adicionar chaves `paired_totem_id`, `paired_totem_name`, `last_known_ip`, `http_port`, `auth_token`, `isPaired`, `setActivePairing()`, `clearPairing()` |
| Operador e Tema | `ClientName` (`"Usuario1"`), `Theme` (`0`=Dark, `1`=Light) | `client_name` (`"Usuario1"`), `dark_theme` (`true`) | Equivalente (`clientName` vazio volta a `"Usuario1"`) |
| Histórico de Totens | `SavedTotems` (PascalCase), máx. `15`, favoritos primeiro, `FindSavedTotem`, `SelectSavedTotem`, `RemoveSavedTotem` | `saved_totems` (camelCase), máx. `15`, favoritos primeiro | Adicionar `findSavedTotem(totemId, ip)` e manter ordenação estável com favoritos no topo |

### 5.3 Comparativo de Tema (`Shared\Theme.cs` vs `MainActivity.kt`)

| Token (`Shared\Theme.cs`) | Windows Dark (`Theme.cs:203-248`) | Windows Light (`Theme.cs:156-202`) | Android Atual (`MainActivity.kt:46-60, 163-170, 415`) | Status |
| --- | --- | --- | --- | --- |
| `Background` / `BackgroundBottom` | `#191919` / `#191919` | `#F9F8F6` / `#F7F6F3` | Dark `#191919` / Light **`#F7F7F5`** | **Divergente** (Light) |
| `Panel` / `PanelAlt` | `#202020` / `#272725` | `#FFFFFF` / `#F7F6F3` | Dark `#202020` / `#262626`; Light `#FFFFFF` / **`#F0F0EC`** | **Divergente** (`PanelAlt` e Light) |
| `HeroPanel` / `HeroBorder` | `#222220` / `#4A4844` | `#FFFFFF` (`#FCFBF9`) / `#D4D1CB` | Ausente (usa `CardDefaults` padrão) | **Ausente** |
| `Border` / `Divider` | `#33322F` / `#2F2E2B` | `#E9E7E2` / `#E9E7E2` | Usa padrão Material 3 (`outlineVariant`) | **Divergente** |
| `Text` / `TextSecondary` / `TextMuted` | `#E6E5E1` / `#B3B1AA` / `#827F78` | `#37352F` / `#6B6760` / `#9B978E` | Usa padrão Material 3 | **Divergente** |
| `Accent` / `AccentText` | `#5CC4E8` / `#102833` | `#2EAADC` / `#FFFFFF` | Dark **`#38BDF8`** / Light **`#0284C7`** | **Divergente** |
| `Success` / `Danger` / `Warning` | `#2DA48E` / `#EB5757` / `#F2994A` | `#0F7B6C` / `#C93838` / `#B45309` | Usa `error`/`tertiary` padrão M3 | **Divergente** |
| Banner Offline (bg / fg / bd) | `#2A1818` / `#FCD2D2` / `#78EB5757` | `#FDF2F2` / `#991B1B` / `#78C93838` | `MaterialTheme.colorScheme.errorContainer` | **Divergente** |
| Banner Observador (bg / fg / bd) | `#2B2112` / `#FDE6B4` / `#78F2994A` | `#FFFBEB` / `#78350F` / `#78B45309` | `MaterialTheme.colorScheme.tertiaryContainer` | **Divergente** |
| Estrela Favorito | `#EAB308` | `#EAB308` | `#EAB308` (`MainActivity.kt:415`) | `presente` |

---

## 6. Plano de Remediação (Mapeamento M2 / M3 / M4 / E2E)

Todas as lacunas (`ausente`, `parcial` e `divergente`) identificadas nesta análise baseline estão rastreadas para os marcos definidos em `PROJECT.md`:

| Alvo (`PROJECT.md`) | Itens Cobertos (`F01`–`F32` e Protocolo) | Entregáveis e Correções Obrigatórias |
| --- | --- | --- |
| **M2 — Core, Storage, Discovery & REST + Testes Unitários JVM** | `F01`, `F02` (UDP UUID), `F04` (`HostPortParser`), `F05`/`F06` (`GET /api/config`, storage), `F07`/`F08` (`ClientStorage`, `unpair`), `F09` (`SessionResponse`), `F13` (`onSessionLost` + `423`/`401`), `F14` (`AppInfo`), `F19` (`getFolder`), `F23` (`Content-Length` fixo + `300s` + `423`/`401`), `F25` (`setLoopMode`), `F27`, `F29`, `F32` (testes JVM), e **todas as 24 rotas/protocolo** | 1. Adicionar dependências de teste (JUnit4, Coroutines Test, Robolectric/Compose UI Test, MockWebServer/OkHttp ou servidor HTTP/UDP local) em `Android/app/build.gradle.kts`.<br>2. Criar `AppInfo.kt` (`8898`, `8899`, `15s`, `2000ms`, `10000ms`, `3`, extensões de vídeo/imagem) e completar `Models.kt` (`TotemConfigResponse`, `ApiResponse`, `SessionResponse.activeClientHostname`/`Ip`).<br>3. Criar `HostPortParser.kt` suportando `http(s)://`, remoção de path, `[IPv6]:port`, `[IPv6]` e portas `1..65535`.<br>4. Estender `ClientStorage.kt` com chaves de pareamento ativo, `clearPairing()`, `setActivePairing()`, `findSavedTotem()` e testes de limite 15 / favoritos.<br>5. Atualizar `DiscoveryClient.kt` com alvo `127.0.0.1`, chave case-insensitive, guarda de `TotemName` vazio, `findTotemByUuid()` e `parseDiscoveryResponse()`.<br>6. Atualizar `SyncApiClient.kt` (construtor `baseUrl`, `getConfig()`, `getFolder()`, `setLoopMode(playlistMode, loopMode)`, `unpair()` validando `Success`, callback `onSessionLost` + `isReadOnly` em `423` e reset em `401`, e `uploadMedia` **sempre** com `Content-Length` fixo — nunca chunked — timeout `300000ms` e tratamento `423`/`401`).<br>7. Cobrir com testes unitários JVM (`HostPortParserTest`, `ClientStorageTest`, `DiscoveryClientTest`, `SyncApiClientTest`). |
| **M3 — ViewModel, Ciclo de Vida, Compose UI, Tema & Empacotamento + Testes VM/UI** | `F02`, `F03`, `F04`, `F05`, `F06`, `F07`, `F08`, `F09`, `F10`, `F11`, `F12`, `F13`, `F15`, `F16`, `F18`, `F19`, `F20`, `F21`, `F22`, `F23`, `F24`, `F25`, `F26`, `F27`, `F28`, `F29`, `F30`, `F31` (ícone/manifesto/build), `F32` (testes VM/UI) | 1. Refatorar `VksViewModel.kt`: checagem de `TotemId` e `GET /api/config` em `connectSaved`, auto-reconexão throttled `10s` + fallback UDP `findTotemByUuid`, `userReleasedControl` + reaquisição automática em `F13`, atualização dinâmica de `observerBanner`, transição imediata em `onSessionLost` (`423`), dispatch de progresso de upload na MainThread, persistência de renomeação remota, validação de pasta + delay `400ms`, seleção explícita de mídia + atualização otimista, e liberação limpa de sessão em `onCleared`/ciclo de vida (`F30`).<br>2. Criar `ui/theme/Theme.kt` com a paleta exata Notion Dark/Light de `Shared\Theme.cs` (incluindo cores dos banners offline/observador).<br>3. Modularizar `ui/components/*` e atualizar `MainActivity.kt`: diálogos de confirmação obrigatórios (`Desparear`, `Desconectar`, `Forçar Liberação`, `Apagar Arquivo`), botões no banner offline (`Reconectar`, `Buscar`, `Novo PIN`), modal `PairingDialog` completo (`[Pareado]`/`[Novo]`, `"★ "`, porta/data, `Desparear Atual`, edição do operador, expander manual, IME Done), `FolderDialog` sem vazamento de placeholder, card de Upload (resumo `Nome (MB)`, checkboxes respeitando `canControl`, filtro de extensões `.mkv`/`.avi`/`.wmv`), card Now Playing (`PARADO`/`REPRODUZINDO`/`PAUSADO`, fallback `currentFile`), card Playlist (`01` pílula de índice, destaque ativo, `"Tocar Agora"`), card Config (`ÁUDIO` linha sincronizada, `"Área de Trabalho"`, badge de inicialização, botão `(i)` com diálogo explicativo, rótulos oficiais de repetição), header (`Identificação` visível e desabilitada quando offline/observador) e rodapé (`Operador: {nome} ({DeviceModel})`).<br>4. Gerar recursos `res/mipmap-*` (ícone de launcher do VideoKioskSync) e configurar `android:icon` / `android:roundIcon` em `AndroidManifest.xml`.<br>5. Implementar `VksViewModelTest` e `MainActivityComposeTest` (Robolectric/Compose) e compilar `assembleDebug` com saída `0`. |
| **E2E (Trilha Paralela)** | `F32` | Definir `TEST_INFRA.md` e construir suíte E2E caixa-opaca (Tiers 1–4) orientada estritamente aos requisitos sob `app/src/test/java/com/wjr/videokiosksync/client/e2e/` + checagem de inspeção do APK; publicar `TEST_READY.md`. |
| **M4 — Validação Final, Inspeção APK e Hardening Tier 5** | `F31`, `F32` (100% paridade e entrega) | Fase 1: executar e aprovar 100% dos testes unitários, Compose UI e E2E Tiers 1–4; inspecionar o APK atualizado (`aapt2`, `apkanalyzer`, `SHA-256`) confirmando `icon` populado, manifesto, classes e recursos empacotados; atualizar `Android\VideoKioskSync-Client-debug.apk` e registrar seção de verificação final de paridade.<br>Fase 2: adicionar e aprovar suíte adversarial Tier 5 (limites, falhas concorrentes, DHCP, `423` durante upload, lifecycle). |
