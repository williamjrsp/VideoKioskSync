using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace VideoKioskSync {
    /// <summary>
    /// Gerenciador de inicialização automática do VideoKioskSync Player (Windows 11).
    /// Suporta:
    /// - Normal (Desligado)
    /// - Kiosk (Custom Shell Winlogon - sem Explorer)
    /// - Task (Área de Trabalho - Agendador de Tarefas via COM Schedule.Service com fallback HKCU Run)
    /// Sempre implanta uma cópia segura em C:\Program Files\VideoKioskSync e gera o script de emergência.
    /// </summary>
    public static class StartupEngine {
        public const string WinlogonSubKey = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
        public const string ShellValueName = "Shell";
        public const string TaskName = "VideoKioskSync_OnLogon";
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunKeyName = "VideoKioskSync";
        public const string DeploymentFolderName = "VideoKioskSync";
        public const string DeployedExeName = "VideoKioskSync Player.exe";
        public const string EmergencyScriptName = "RESTAURAR_EXPLORER.cmd";

        private const int TASK_LOGON_INTERACTIVE_TOKEN = 3;
        private const int TASK_RUNLEVEL_LUA = 0;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetShellWindow();

        // -------------------------------------------------------------
        // Implantação Segura em C:\Program Files\VideoKioskSync
        // -------------------------------------------------------------

        public static string GetUserProfileFolder() {
            try {
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            } catch {
                return null;
            }
        }

        public static string GetProgramFilesFolder() {
            try {
                string pf64 = Environment.GetEnvironmentVariable("ProgramW6432");
                if (!string.IsNullOrEmpty(pf64)) return pf64;
                return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            } catch {
                return null;
            }
        }

        public static string GetDeploymentFolder() {
            // Per-user em %LocalAppData%\VideoKioskSync\app — gravável sem admin e permite OTA contínuo em contas restritas.
            try {
                string cfgDir = SyncConfig.GetConfigDirectory();
                if (!string.IsNullOrEmpty(cfgDir)) {
                    return Path.Combine(cfgDir, "app");
                }
            } catch { }
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(local, DeploymentFolderName), "app");
        }

        public static string GetDeploymentExePath() {
            string folder = GetDeploymentFolder();
            if (string.IsNullOrEmpty(folder)) return null;
            return Path.Combine(folder, DeployedExeName);
        }

        public static string GetCurrentExePath() {
            try {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc)) return loc;
            } catch { }
            try {
                using (var proc = Process.GetCurrentProcess()) {
                    return proc.MainModule != null ? proc.MainModule.FileName : null;
                }
            } catch {
                return null;
            }
        }

        public static string MaskUserProfile(string fullPath) {
            if (string.IsNullOrEmpty(fullPath)) return string.Empty;
            string profile = GetUserProfileFolder();
            if (!string.IsNullOrEmpty(profile) && fullPath.StartsWith(profile, StringComparison.OrdinalIgnoreCase)) {
                return "%USERPROFILE%" + fullPath.Substring(profile.Length);
            }
            return fullPath;
        }

        public static bool Deploy(out string deployedPath) {
            return DeployFromSource(GetCurrentExePath(), out deployedPath, true);
        }

        public static bool DeployFromSource(string source, out string deployedPath, bool allowElevate) {
            deployedPath = null;
            try {
                string folder = GetDeploymentFolder();
                string target = GetDeploymentExePath();

                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(target) || !File.Exists(source)) {
                    return false;
                }

                string emergencyPath = Path.Combine(folder, EmergencyScriptName);

                if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) {
                    if (!File.Exists(target)) return false;
                    if (!File.Exists(emergencyPath)) {
                        WriteEmergencyScript();
                    }
                    deployedPath = target;
                    return true;
                }

                if (File.Exists(target) && FilesHaveSameSha256(source, target) && File.Exists(emergencyPath)) {
                    deployedPath = target;
                    return true;
                }

                bool needsElevation = false;
                try {
                    RemoveLegacyDuplicate(folder);

                    if (!Directory.Exists(folder)) {
                        Directory.CreateDirectory(folder);
                    }

                    try {
                        File.Copy(source, target, true);
                    } catch (IOException) {
                        // Se o destino já existe e está em uso, só aceita se o hash SHA-256 coincidir.
                        if (!File.Exists(target) || !FilesHaveSameSha256(source, target)) {
                            return false;
                        }
                    }

                    WriteEmergencyScript();
                } catch (UnauthorizedAccessException) {
                    needsElevation = true;
                } catch (System.Security.SecurityException) {
                    needsElevation = true;
                }

                if (needsElevation) {
                    if (!allowElevate || FirewallHelper.IsRunningAsAdmin()) {
                        return false;
                    }
                    if (!RunElevatedDeploy(source)) {
                        return false;
                    }
                }

                if (!File.Exists(target)) return false;
                deployedPath = target;
                return true;
            } catch {
                return false;
            }
        }

        private static bool RunElevatedDeploy(string sourceExe) {
            try {
                string selfExe = GetCurrentExePath();
                if (string.IsNullOrEmpty(selfExe) || !File.Exists(selfExe)) return false;

                var psi = new ProcessStartInfo {
                    FileName = selfExe,
                    Arguments = string.Format("--deploy-system \"{0}\"", sourceExe),
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var proc = Process.Start(psi)) {
                    if (proc == null) return false;
                    proc.WaitForExit();
                    return proc.ExitCode == 0;
                }
            } catch {
                return false;
            }
        }

        private static void RemoveLegacyDuplicate(string folder) {
            try {
                if (string.IsNullOrEmpty(folder)) return;
                string[] legacyNames = new string[] {
                    "VideoKioskSyncPlayer.exe",
                    "VideoKioskSync Player v1.0.exe",
                    "VideoKioskSync.exe"
                };
                foreach (var name in legacyNames) {
                    string legacyCopy = Path.Combine(folder, name);
                    if (File.Exists(legacyCopy)) {
                        File.Delete(legacyCopy);
                    }
                }
            } catch { }
        }

        private static bool FilesHaveSameSha256(string pathA, string pathB) {
            try {
                using (var sha = SHA256.Create())
                using (var fsA = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var fsB = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    byte[] hA = sha.ComputeHash(fsA);
                    byte[] hB = sha.ComputeHash(fsB);
                    if (hA.Length != hB.Length) return false;
                    int diff = 0;
                    for (int i = 0; i < hA.Length; i++) diff |= hA[i] ^ hB[i];
                    return diff == 0;
                }
            } catch {
                return false;
            }
        }

        public static string GetStartupTargetPath() {
            string deployed;
            if (Deploy(out deployed) && File.Exists(deployed)) {
                return deployed;
            }
            return null;
        }

        public static void WriteEmergencyScript() {
            try {
                string folder = GetDeploymentFolder();
                if (string.IsNullOrEmpty(folder)) return;
                if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                string scriptPath = Path.Combine(folder, EmergencyScriptName);
                string content =
                    "@echo off\r\n" +
                    "echo ========================================================\r\n" +
                    "echo VideoKioskSync - Restauracao de Emergencia do Explorer\r\n" +
                    "echo ========================================================\r\n" +
                    "echo Removendo Custom Shell do HKCU...\r\n" +
                    "reg delete \"HKCU\\Software\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon\" /v Shell /f >nul 2>&1\r\n" +
                    "echo Iniciando o Windows Explorer...\r\n" +
                    "start \"\" explorer.exe\r\n" +
                    "echo Concluido! A area de trabalho foi restaurada.\r\n" +
                    "timeout /t 3 >nul\r\n";

                Encoding enc = Encoding.GetEncoding(850);
                if (File.Exists(scriptPath)) {
                    try {
                        string existing = File.ReadAllText(scriptPath, enc);
                        if (string.Equals(existing, content, StringComparison.Ordinal)) {
                            return;
                        }
                    } catch { }
                }

                File.WriteAllText(scriptPath, content, enc);
            } catch { }
        }

        // -------------------------------------------------------------
        // Custom Shell (Kiosk) via HKCU Winlogon
        // -------------------------------------------------------------

        public static string GetCurrentShellValue() {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(WinlogonSubKey, false)) {
                    if (key != null) {
                        object val = key.GetValue(ShellValueName);
                        if (val != null) return val.ToString();
                    }
                }
            } catch { }
            return null;
        }

        public static bool IsKioskActive() {
            try {
                string current = GetCurrentShellValue();
                if (string.IsNullOrEmpty(current)) return false;
                return current.IndexOf("VideoKiosk", StringComparison.OrdinalIgnoreCase) >= 0;
            } catch {
                return false;
            }
        }

        public static bool EnableCustomShell(string exePath, out string errorMessage) {
            errorMessage = null;
            try {
                if (string.IsNullOrEmpty(exePath)) {
                    exePath = GetStartupTargetPath();
                }
                if (string.IsNullOrEmpty(exePath) || exePath.IndexOf('"') >= 0 || !File.Exists(exePath)) {
                    errorMessage = "Arquivo executável não encontrado: " + MaskUserProfile(exePath);
                    return false;
                }

                string cmd = string.Format("\"{0}\" --autostart", exePath);

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(WinlogonSubKey)) {
                    if (key != null) {
                        key.SetValue(ShellValueName, cmd, RegistryValueKind.String);
                        WriteEmergencyScript();
                        return true;
                    } else {
                        errorMessage = "Não foi possível abrir HKCU Winlogon.";
                        return false;
                    }
                }
            } catch (Exception ex) {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static bool DisableCustomShell(out string errorMessage) {
            errorMessage = null;
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(WinlogonSubKey, true)) {
                    if (key != null) {
                        key.DeleteValue(ShellValueName, false);
                    }
                }
                if (IsKioskActive()) {
                    errorMessage = "Não foi possível remover o valor Shell em HKCU Winlogon.";
                    return false;
                }
                return true;
            } catch (Exception ex) {
                errorMessage = ex.Message;
                return false;
            }
        }

        // -------------------------------------------------------------
        // Agendador de Tarefas / Chave Run (Área de Trabalho)
        // -------------------------------------------------------------

        public static bool IsTaskInstalled() {
            object service = null;
            object root = null;
            object registered = null;
            try {
                service = CreateScheduleService();
                if (service == null) return IsRunKeyInstalled();

                InvokeMethod(service, "Connect");
                root = InvokeMethod(service, "GetFolder", "\\");
                if (root == null) return IsRunKeyInstalled();

                registered = InvokeMethod(root, "GetTask", TaskName);
                return registered != null;
            } catch {
                return IsRunKeyInstalled();
            } finally {
                ReleaseCom(registered);
                ReleaseCom(root);
                ReleaseCom(service);
            }
        }

        public static bool IsRunKeyInstalled() {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false)) {
                    if (key == null) return false;
                    object val = key.GetValue(RunKeyName);
                    return val != null && val.ToString().IndexOf("VideoKiosk", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            } catch {
                return false;
            }
        }

        public static bool IsTaskActive() {
            return IsTaskInstalled() || IsRunKeyInstalled();
        }

        public static bool InstallTask(string exePath, out string message) {
            if (string.IsNullOrEmpty(exePath)) exePath = GetStartupTargetPath();

            if (string.IsNullOrEmpty(exePath) || exePath.IndexOf('"') >= 0 || !File.Exists(exePath)) {
                message = "Executável inexistente: " + MaskUserProfile(exePath);
                return false;
            }

            string comErr;
            if (InstallTaskCom(exePath, out comErr)) {
                RemoveRunKey();
                message = "Tarefa agendada registrada com sucesso.";
                return true;
            }

            string runErr;
            if (InstallRunKey(exePath, out runErr)) {
                message = "Inicialização registrada na chave do usuário (HKCU Run).";
                return true;
            }

            message = comErr ?? runErr ?? "Falha ao registrar tarefa de inicialização.";
            return false;
        }

        private static bool InstallTaskCom(string exePath, out string message) {
            message = null;
            object service = null;
            object root = null;
            object task = null;
            object registration = null;
            object principal = null;
            object settings = null;
            object triggers = null;
            object trigger = null;
            object actions = null;
            object action = null;
            object registeredTask = null;
            try {
                service = CreateScheduleService();
                if (service == null) {
                    message = "Schedule.Service indisponível.";
                    return false;
                }
                InvokeMethod(service, "Connect");
                root = InvokeMethod(service, "GetFolder", "\\");
                if (root == null) {
                    message = "Pasta raiz do Agendador indisponível.";
                    return false;
                }

                task = InvokeMethod(service, "NewTask", 0);
                if (task == null) {
                    message = "Falha ao criar NewTask.";
                    return false;
                }

                string workingDir = Path.GetDirectoryName(exePath) ?? string.Empty;
                string userId = Environment.UserDomainName + "\\" + Environment.UserName;

                registration = GetProperty(task, "RegistrationInfo");
                SetPropertySafe(registration, "Description", "VideoKioskSync Player - Inicialização automática no logon");
                SetPropertySafe(registration, "Author", "WJR - HITSS");

                principal = GetProperty(task, "Principal");
                SetPropertySafe(principal, "UserId", userId);
                SetPropertySafe(principal, "LogonType", TASK_LOGON_INTERACTIVE_TOKEN);
                SetPropertySafe(principal, "RunLevel", TASK_RUNLEVEL_LUA);

                settings = GetProperty(task, "Settings");
                SetPropertySafe(settings, "Enabled", true);
                SetPropertySafe(settings, "Priority", 4);
                SetPropertySafe(settings, "StartWhenAvailable", true);

                triggers = GetProperty(task, "Triggers");
                trigger = InvokeMethod(triggers, "Create", 9); // 9 = TASK_TRIGGER_LOGON
                SetPropertySafe(trigger, "UserId", userId);
                SetPropertySafe(trigger, "Enabled", true);

                actions = GetProperty(task, "Actions");
                action = InvokeMethod(actions, "Create", 0); // 0 = TASK_ACTION_EXEC
                SetPropertySafe(action, "Path", exePath);
                SetPropertySafe(action, "Arguments", "--task-mode");
                SetPropertySafe(action, "WorkingDirectory", workingDir);

                registeredTask = InvokeMethod(root, "RegisterTaskDefinition",
                    TaskName, task, 6, null, null, TASK_LOGON_INTERACTIVE_TOKEN, null);

                return true;
            } catch (Exception ex) {
                message = ex.Message;
                return false;
            } finally {
                ReleaseCom(registeredTask);
                ReleaseCom(action);
                ReleaseCom(actions);
                ReleaseCom(trigger);
                ReleaseCom(triggers);
                ReleaseCom(settings);
                ReleaseCom(principal);
                ReleaseCom(registration);
                ReleaseCom(task);
                ReleaseCom(root);
                ReleaseCom(service);
            }
        }

        private static bool InstallRunKey(string exePath, out string message) {
            message = null;
            try {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath)) {
                    if (key != null) {
                        key.SetValue(RunKeyName, string.Format("\"{0}\" --task-mode", exePath));
                        return true;
                    }
                }
            } catch (Exception ex) {
                message = ex.Message;
            }
            return false;
        }

        public static bool UninstallTask(out string message) {
            message = null;
            string comDeleteErr = null;

            object service = null;
            object root = null;
            try {
                service = CreateScheduleService();
                if (service != null) {
                    InvokeMethod(service, "Connect");
                    root = InvokeMethod(service, "GetFolder", "\\");
                    if (root != null) {
                        try {
                            InvokeMethod(root, "DeleteTask", TaskName, 0);
                        } catch (Exception ex) {
                            comDeleteErr = ex.Message;
                        }
                    }
                }
            } catch (Exception ex) {
                comDeleteErr = ex.Message;
            } finally {
                ReleaseCom(root);
                ReleaseCom(service);
            }

            RemoveRunKey();

            if (!IsTaskActive()) {
                message = "Inicialização em Área de Trabalho removida com sucesso.";
                return true;
            }

            message = !string.IsNullOrEmpty(comDeleteErr)
                ? "Falha ao remover inicialização: " + comDeleteErr
                : "Falha ao remover inicialização.";
            return false;
        }

        private static bool RemoveRunKey() {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)) {
                    if (key != null && key.GetValue(RunKeyName) != null) {
                        key.DeleteValue(RunKeyName, false);
                        return true;
                    }
                }
            } catch { }
            return false;
        }

        // -------------------------------------------------------------
        // Gerenciamento Unificado de Modos
        // -------------------------------------------------------------

        public static StartupModeKind GetActiveStartupMode() {
            if (IsKioskActive()) return StartupModeKind.Kiosk;
            if (IsTaskActive()) return StartupModeKind.Task;
            return StartupModeKind.Normal;
        }

        public static bool ApplyStartupMode(StartupModeKind mode, out string error) {
            error = null;
            string targetExe = GetStartupTargetPath();
            bool taskInstalled = IsTaskActive();
            bool kioskActive = IsKioskActive();

            // 1. Instala/atualiza o novo modo antes de remover o anterior (também repara caminhos obsoletos)
            if (mode == StartupModeKind.Kiosk) {
                string kErr;
                if (!EnableCustomShell(targetExe, out kErr)) {
                    error = "Falha ao ativar Modo Kiosk: " + kErr;
                    return false;
                }
            }

            if (mode == StartupModeKind.Task) {
                string tErr;
                if (!InstallTask(targetExe, out tErr)) {
                    error = "Falha ao ativar Modo Área de Trabalho: " + tErr;
                    return false;
                }
            }

            // 2. Remove o modo que deixou de ser o ativo e propaga falhas reais
            if (mode != StartupModeKind.Task && taskInstalled) {
                string remErr;
                if (!UninstallTask(out remErr)) {
                    error = "Falha ao remover Modo Área de Trabalho: " + remErr;
                    return false;
                }
            }

            if (mode != StartupModeKind.Kiosk && kioskActive) {
                string remShellErr;
                if (!DisableCustomShell(out remShellErr)) {
                    error = "Falha ao desativar Modo Kiosk: " + remShellErr;
                    return false;
                }
            }

            // 3. Garante que o Explorer esteja rodando se não estiver no Kiosk
            if (mode != StartupModeKind.Kiosk) {
                EnsureExplorerRunning();
            }

            return true;
        }

        // -------------------------------------------------------------
        // Anti-lockout do Windows Explorer
        // -------------------------------------------------------------

        public static bool IsExplorerRunning() {
            try {
                if (GetShellWindow() != IntPtr.Zero) return true;
            } catch { }
            try {
                int curSession;
                using (var self = Process.GetCurrentProcess()) {
                    curSession = self.SessionId;
                }
                Process[] procs = Process.GetProcessesByName("explorer");
                bool found = false;
                for (int i = 0; i < procs.Length; i++) {
                    using (var p = procs[i]) {
                        try {
                            if (!found && p.SessionId == curSession) {
                                found = true;
                            }
                        } catch { }
                    }
                }
                return found;
            } catch { }
            return false;
        }

        public static bool EnsureExplorerRunning() {
            try {
                if (IsExplorerRunning()) return true;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string expPath = Path.Combine(winDir, "explorer.exe");
                if (!File.Exists(expPath)) return false;

                using (var proc = Process.Start(new ProcessStartInfo {
                    FileName = expPath,
                    WorkingDirectory = winDir,
                    UseShellExecute = true
                })) {
                    return true;
                }
            } catch {
                return false;
            }
        }

        // -------------------------------------------------------------
        // Auxiliares de Reflexão COM
        // -------------------------------------------------------------

        private static object CreateScheduleService() {
            try {
                Type type = Type.GetTypeFromProgID("Schedule.Service");
                if (type == null) return null;
                return Activator.CreateInstance(type);
            } catch {
                return null;
            }
        }

        private static object InvokeMethod(object target, string methodName, params object[] args) {
            if (target == null) return null;
            return target.GetType().InvokeMember(
                methodName,
                BindingFlags.InvokeMethod,
                null,
                target,
                args);
        }

        private static object GetProperty(object target, string propName) {
            if (target == null) return null;
            return target.GetType().InvokeMember(
                propName,
                BindingFlags.GetProperty,
                null,
                target,
                null);
        }

        private static void SetPropertySafe(object target, string propName, object val) {
            if (target == null) return;
            try {
                target.GetType().InvokeMember(
                    propName,
                    BindingFlags.SetProperty,
                    null,
                    target,
                    new object[] { val });
            } catch { }
        }

        private static void ReleaseCom(object obj) {
            if (obj != null && Marshal.IsComObject(obj)) {
                try {
                    Marshal.ReleaseComObject(obj);
                } catch { }
            }
        }
    }
}
