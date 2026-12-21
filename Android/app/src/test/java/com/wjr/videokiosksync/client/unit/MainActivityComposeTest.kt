package com.wjr.videokiosksync.client.unit

import android.app.Application
import android.content.Context
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.performTextReplacement
import androidx.test.core.app.ApplicationProvider
import com.wjr.videokiosksync.client.VksClientApp
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.model.MediaItem
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.model.StatusResponse
import com.wjr.videokiosksync.client.ui.VksViewModel
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class MainActivityComposeTest {

    @get:Rule
    val composeRule = createComposeRule()

    private lateinit var app: Application

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE).edit().clear().commit()
    }

    @After
    fun tearDown() {
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE).edit().clear().commit()
    }

    @Test
    fun disconnectedShell_rendersExpectedHeaderPlaybackFooterAndDisabledControls() {
        val vm = VksViewModel(app)
        composeRule.setContent { VksClientApp(vm) }

        composeRule.onNodeWithText("VKS Remote").assertIsDisplayed()
        composeRule.onNodeWithText("Controle remoto e envio de mídia para VKS Players").assertIsDisplayed()
        composeRule.onNodeWithText("Desconectado").assertIsDisplayed()
        composeRule.onNodeWithText("PARADO").assertIsDisplayed()
        composeRule.onNodeWithText("Nenhuma mídia em reprodução").assertIsDisplayed()
        composeRule.onNodeWithText("00:00 / 00:00").assertIsDisplayed()
        composeRule.onNodeWithText("Identificação").assertIsDisplayed().assertIsNotEnabled()
        assertTrue(composeRule.onAllNodesWithText("Desconectar").fetchSemanticsNodes().isEmpty())
        composeRule.onNodeWithText("Versão 1.0 | WJR 2026").assertIsDisplayed()
        composeRule.onNodeWithText("Operador: Usuario1 (", substring = true).assertIsDisplayed()
        composeRule.onNodeWithText("Alterar Nome").assertIsDisplayed()
    }

    @Test
    fun themeToggle_switchesDarkToLightAndUpdatesSemantics() {
        val vm = VksViewModel(app)
        composeRule.setContent { VksClientApp(vm) }

        assertTrue(vm.darkTheme)
        composeRule.onNodeWithContentDescription("Alternar para Tema Claro").performClick()
        composeRule.waitForIdle()

        assertFalse(vm.darkTheme)
        composeRule.onNodeWithContentDescription("Alternar para Tema Escuro").assertIsDisplayed()
        assertFalse(ClientStorage(app).darkTheme)
    }

    @Test
    fun pairingDialog_capsHistoryAtFiveShowsFavoriteStarAndFiltersPin() {
        val storage = ClientStorage(app)
        for (i in 1..7) {
            storage.upsertTotem(SavedTotemEntry("id-$i", "TOTEM_$i", "10.0.0.$i", 48899, "tok-$i"))
        }
        storage.toggleFavorite("id-7", null)

        val vm = VksViewModel(app)
        composeRule.setContent { VksClientApp(vm) }

        composeRule.onNodeWithText("Conectar / Parear").performClick()
        composeRule.waitForIdle()

        composeRule.onNodeWithText("ÚLTIMOS ACESSOS (PAREADOS)").assertIsDisplayed()
        composeRule.onNodeWithText("★ TOTEM_7").assertIsDisplayed()
        assertTrue(composeRule.onAllNodesWithText("TOTEM_1", substring = true).fetchSemanticsNodes().isEmpty())

        val pinField = composeRule.onAllNodes(hasText("PIN", substring = true) and hasSetTextAction()).onFirst()
        pinField.performTextReplacement("")
        pinField.performTextInput("12a3b4!5678")
        composeRule.waitForIdle()

        composeRule.onAllNodesWithText("1234", substring = true).onFirst().assertIsDisplayed()
        assertTrue(
            composeRule.onAllNodes(hasSetTextAction() and hasText("12345", substring = true))
                .fetchSemanticsNodes().isEmpty()
        )
    }

    @Test
    fun observerAndOfflineBanners_renderButtonsAndDisableMutatingControls() {
        val vm = VksViewModel(app)
        vm.isConnected = true
        vm.isObserverMode = true
        vm.connectionLabel = "Observando (10.0.0.5)"
        vm.observerBanner = "Modo Observador — OperadorX está no controle."
        vm.offlineBanner = "Conexão perdida com 10.0.0.5."
        vm.mediaFiles = listOf(
            MediaItem("video_a.mp4", "C:\\Media\\video_a.mp4", 1024, "1.0 KB", "", false),
            MediaItem("foto_b.png", "C:\\Media\\foto_b.png", 2048, "2.0 KB", "", true)
        )

        composeRule.setContent { VksClientApp(vm) }

        composeRule.onNodeWithText("Reconectar").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("Buscar").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("Novo PIN").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("Assumir Controle").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("Forçar Liberação").performScrollTo().assertIsDisplayed()

        composeRule.onNodeWithText("Identificação").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Anterior").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Silenciar (Mudo)").assertIsNotEnabled()
        composeRule.onNodeWithText("Alterar Pasta...").assertIsNotEnabled()
        composeRule.onNodeWithText("Enviar para Player").assertIsNotEnabled()
        composeRule.onNodeWithText("Kiosk").assertIsNotEnabled()
        composeRule.onNodeWithText("Repetir Conteúdo da Pasta").assertIsNotEnabled()
        composeRule.onNodeWithText("Som Ligado").assertIsNotEnabled()

        // Confirm dialog opens on Forçar Liberação
        composeRule.onNodeWithText("Forçar Liberação").performScrollTo().performClick()
        composeRule.onNodeWithText("Forçar Desbloqueio").assertIsDisplayed()
        composeRule.onNodeWithText("Não").performClick()
        composeRule.waitForIdle()
    }

    @Test
    fun playbackBadgesPlaylistPillsAndFolderDialogValidation_workAsExpected() {
        val vm = VksViewModel(app)
        vm.isConnected = true
        vm.isObserverMode = false
        vm.connectionLabel = "Conectado (10.0.0.5)"
        vm.currentFolder = "Pasta: Clique em \"Conectar / Parear\" para iniciar"
        vm.status = StatusResponse(
            isPlaying = false,
            currentFile = "C:\\Media\\fallback.mp4",
            currentFileName = "",
            startupMode = "Task",
            playlistMode = true,
            loopSingle = false,
            isMuted = true
        )
        vm.mediaFiles = listOf(
            MediaItem("alpha.mp4", "C:\\alpha.mp4", 1024, "1.0 KB", "", false),
            MediaItem("beta.png", "C:\\beta.png", 1536, "1.5 KB", "", true)
        )

        composeRule.setContent { VksClientApp(vm) }

        composeRule.onNodeWithText("PAUSADO").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("C:\\Media\\fallback.mp4").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("01").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("02").performScrollTo().assertIsDisplayed()

        // Selecting row enables Tocar Agora and Apagar Arquivo -> opens confirm dialog
        composeRule.onNodeWithText("alpha.mp4").performScrollTo().performClick()
        composeRule.onNodeWithText("Tocar Agora").performScrollTo().assertIsEnabled()
        composeRule.onNodeWithText("Apagar Arquivo").performScrollTo().assertIsEnabled().performClick()
        composeRule.onNodeWithText("Confirmar Exclusão Remota").assertIsDisplayed()
        composeRule.onNodeWithText("Não").performClick()

        composeRule.onNodeWithText("Área de Trabalho Ativa").performScrollTo().assertIsDisplayed()
        composeRule.onNodeWithText("Mute").performScrollTo().assertIsDisplayed()

        // Startup info dialog
        composeRule.onNodeWithContentDescription("Informações de inicialização").performScrollTo().performClick()
        composeRule.onNodeWithText("Modos de Inicialização do Totem").assertIsDisplayed()
        composeRule.onNodeWithText("OK").performClick()

        // FolderDialog placeholder strip & blank validation
        val folderBtn = composeRule.onNodeWithText("Alterar Pasta...")
        folderBtn.performScrollTo()
        folderBtn.performClick()
        composeRule.onNodeWithText("Pasta de Mídias no Totem").assertIsDisplayed()

        val folderField = composeRule.onAllNodes(hasSetTextAction()).onLast()
        val initialText = folderField.fetchSemanticsNode().config.getOrNull(SemanticsProperties.EditableText)?.text ?: ""
        assertEquals("", initialText)

        composeRule.onNodeWithText("Desktop").performClick()
        composeRule.onNodeWithText("%USERPROFILE%\\Desktop", substring = true).assertIsDisplayed()

        folderField.performTextReplacement("   ")
        composeRule.onNodeWithText("Salvar e Carregar").performClick()
        composeRule.onNodeWithText("O caminho da pasta não pode ser vazio.").assertIsDisplayed()
        composeRule.onNodeWithText("Cancelar").performClick()

        // Toast dialog
        vm.toastMessage = "Mensagem de teste"
        composeRule.waitForIdle()
        composeRule.onNodeWithText("Aviso").assertIsDisplayed()
        composeRule.onNodeWithText("Mensagem de teste").assertIsDisplayed()
        composeRule.onNodeWithText("OK").performClick()
        assertEquals(null, vm.toastMessage)
    }
}
