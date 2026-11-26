# VideoKioskSync Client — Android (Kotlin Nativo)

Projeto Android nativo em **Kotlin + Jetpack Compose (Material 3)** para controlar remotamente o **VideoKioskSync Player** na rede local (Wi-Fi / LAN).

## Requisitos para compilar o APK
1. **JDK 17** (Microsoft Build of OpenJDK 17 ou Eclipse Temurin 17).
2. **Android Studio** (com Android SDK Platform 35, Build-Tools e Platform-Tools/`adb`).

## Como abrir e gerar o APK
1. Abra a pasta `Android/` no **Android Studio** (`File -> Open`).
2. Aguarde a sincronização automática do Gradle.
3. Conecte um celular Android com **Depuração USB** ativada e clique em **Run** (`Shift+F10`), ou gere o APK em `Build -> Build Bundle(s) / APK(s) -> Build APK(s)`.

## Notas de rede no Android
- `android:usesCleartextTraffic="true"` habilitado no `AndroidManifest.xml` para comunicação HTTP na rede local (porta `8899`).
- `WifiManager.MulticastLock` utilizado em `DiscoveryClient.kt` para receber o broadcast UDP (`8898`) do Player no Wi-Fi.
