using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace VideoKioskSync {
    /// <summary>
    /// Gerenciador de inicialização automática do VideoKioskSync Player (Windows 11).
    /// Suporta:
    /// - Normal (Desligado)
    /// - Kiosk (Custom Shell Winlogon - sem Explorer)
    /// - Task (Área de Trabalho - Agendador de Tarefas via COM Schedule.Service com fallback HKCU Run)
    /// Sempre implanta uma cópia segura em %USERPROFILE%\VideoKioskSync e gera o script de emergência.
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
        // Implantação Segura em %USERPROFILE%\VideoKioskSync
        // -------------------------------------------------------------

        public static string GetUserProfileFolder() {
            try {
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            } catch {
                return null;
            }
        }

        public static string GetDeploymentFolder() {
            string profile = GetUserProfileFolder();
            if (string.IsNullOrEmpty(profile)) return null;
            return Path.Combine(profile, DeploymentFolderName);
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
                return Process.GetCurrentProcess().MainModule.FileName;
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
            deployedPath = null;
            try {
                string source = GetCurrentExePath();
                string folder = GetDeploymentFolder();
                string target = GetDeploymentExePath();

                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(target)) {
                    return false;
                }

                RemoveLegacyDuplicate(folder);

                if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) {
                    deployedPath = target;
                    return true;
                }

                if (!Directory.Exists(folder)) {
                    Directory.CreateDirectory(folder);
                }

                try {
                    File.Copy(source, target, true);
                } catch {
                    // Se o arquivo estiver em uso, a versão existente continua válida
                }

                deployedPath = target;
                return true;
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

        public static string GetStartupTargetPath() {
            string deployed;
            if (Deploy(out deployed) && File.Exists(deployed)) {
                return deployed;
            }
            return GetCurrentExePath();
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

                File.WriteAllText(scriptPath, content, Encoding.GetEncoding(850));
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
                if (!File.Exists(exePath)) {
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
            try {
                service = CreateScheduleService();
                if (service == null) return IsRunKeyInstalled();

                InvokeMethod(service, "Connect");
                object root = InvokeMethod(service, "GetFolder", "\\");
                if (root == null) return IsRunKeyInstalled();

                object registered = InvokeMethod(root, "GetTask", TaskName);
                return registered != null;
            } catch {
                return IsRunKeyInstalled();
            } finally {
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

            if (!File.Exists(exePath)) {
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

                object registration = GetProperty(task, "RegistrationInfo");
                SetPropertySafe(registration, "Description", "VideoKioskSync Player - Inicialização automática no logon");
                SetPropertySafe(registration, "Author", "WJR - HITSS");

                object principal = GetProperty(task, "Principal");
                SetPropertySafe(principal, "UserId", userId);
                SetPropertySafe(principal, "LogonType", TASK_LOGON_INTERACTIVE_TOKEN);
                SetPropertySafe(principal, "RunLevel", TASK_RUNLEVEL_LUA);

                object settings = GetProperty(task, "Settings");
                SetPropertySafe(settings, "Enabled", true);
                SetPropertySafe(settings, "Priority", 4);
                SetPropertySafe(settings, "StartWhenAvailable", true);

                object triggers = GetProperty(task, "Triggers");
                object trigger = InvokeMethod(triggers, "Create", 9); // 9 = TASK_TRIGGER_LOGON
                SetPropertySafe(trigger, "UserId", userId);
                SetPropertySafe(trigger, "Enabled", true);

                object actions = GetProperty(task, "Actions");
                object action = InvokeMethod(actions, "Create", 0); // 0 = TASK_ACTION_EXEC
                SetPropertySafe(action, "Path", exePath);
                SetPropertySafe(action, "Arguments", "--task-mode");
                SetPropertySafe(action, "WorkingDirectory", workingDir);

                InvokeMethod(root, "RegisterTaskDefinition",
                    TaskName, task, 6, null, null, TASK_LOGON_INTERACTIVE_TOKEN, null);

                return true;
            } catch (Exception ex) {
                message = ex.Message;
                return false;
            } finally {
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
            bool uninstalledAny = false;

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
                            uninstalledAny = true;
                        } catch { }
                    }
                }
            } catch { } finally {
                ReleaseCom(root);
                ReleaseCom(service);
            }

            if (RemoveRunKey()) uninstalledAny = true;

            if (!IsTaskActive() || uninstalledAny) {
                message = "Inicialização em Área de Trabalho removida com sucesso.";
                return true;
            }

            message = "Falha ao remover inicialização.";
            return false;
        }

        private static bool RemoveRunKey() {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)) {
                    if (key != null) {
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

            // 1. Instala o novo modo antes de remover o anterior
            if (mode == StartupModeKind.Kiosk && !kioskActive) {
                string kErr;
                if (!EnableCustomShell(targetExe, out kErr)) {
                    error = "Falha ao ativar Modo Kiosk: " + kErr;
                    return false;
                }
            }

            if (mode == StartupModeKind.Task && !taskInstalled) {
                string tErr;
                if (!InstallTask(targetExe, out tErr)) {
                    error = "Falha ao ativar Modo Área de Trabalho: " + tErr;
                    return false;
                }
            }

            // 2. Remove o modo que deixou de ser o ativo
            if (mode != StartupModeKind.Task && taskInstalled) {
                string remErr;
                UninstallTask(out remErr);
            }

            if (mode != StartupModeKind.Kiosk && kioskActive) {
                string remShellErr;
                DisableCustomShell(out remShellErr);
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
                int curSession = Process.GetCurrentProcess().SessionId;
                Process[] procs = Process.GetProcessesByName("explorer");
                foreach (var p in procs) {
                    try {
                        if (p.SessionId == curSession) return true;
                    } catch { }
                }
            } catch { }
            return false;
        }

        public static bool EnsureExplorerRunning() {
            try {
                if (IsExplorerRunning()) return true;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string expPath = Path.Combine(winDir, "explorer.exe");
                Process.Start(new ProcessStartInfo {
                    FileName = expPath,
                    WorkingDirectory = winDir,
                    UseShellExecute = true
                });
                return true;
            } catch {
                try {
                    Process.Start("explorer.exe");
                    return true;
                } catch {
                    return false;
                }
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
