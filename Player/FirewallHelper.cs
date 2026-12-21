using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace VideoKioskSync {
    /// <summary>
    /// Utilitário para verificar e configurar regras de entrada do Windows Defender Firewall
    /// para o VideoKioskSync Player (portas TCP HTTP, UDP Discovery e executável).
    /// </summary>
    public static class FirewallHelper {
        public const string TcpRuleName = "VideoKioskSync Player (TCP)";
        public const string UdpRuleName = "VideoKioskSync Player (UDP)";
        public const string AppRuleName = "VideoKioskSync Player (App)";
        public const string LocalAppRuleName = "VideoKioskSync Player (Local)";

        public static bool IsRunningAsAdmin() {
            try {
                using (var identity = WindowsIdentity.GetCurrent()) {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            } catch {
                return false;
            }
        }

        public static bool IsFirewallConfigured(int httpPort, int udpPort) {
            try {
                string tcpOut;
                int tcpCode = RunNetsh(
                    string.Format("advfirewall firewall show rule name=\"{0}\"", TcpRuleName),
                    out tcpOut);
                if (tcpCode != 0 || string.IsNullOrEmpty(tcpOut) || tcpOut.IndexOf(httpPort.ToString(), StringComparison.Ordinal) < 0) {
                    return false;
                }

                string udpOut;
                int udpCode = RunNetsh(
                    string.Format("advfirewall firewall show rule name=\"{0}\"", UdpRuleName),
                    out udpOut);
                if (udpCode != 0 || string.IsNullOrEmpty(udpOut) || udpOut.IndexOf(udpPort.ToString(), StringComparison.Ordinal) < 0) {
                    return false;
                }

                return true;
            } catch {
                return false;
            }
        }

        public static bool ConfigureFirewall(int httpPort, int udpPort, string currentExePath, out string error) {
            error = null;
            if (httpPort < 1024 || httpPort > 65535) httpPort = AppInfo.DefaultHttpPort;
            if (udpPort < 1024 || udpPort > 65535) udpPort = AppInfo.DefaultDiscoveryPort;

            if (IsRunningAsAdmin()) {
                return ConfigureFirewallElevated(httpPort, udpPort, currentExePath, out error);
            }

            try {
                string selfExe = StartupEngine.GetCurrentExePath();
                if (string.IsNullOrEmpty(selfExe) || !File.Exists(selfExe)) {
                    error = "Executável do Player não encontrado para solicitar elevação.";
                    return false;
                }

                string exeArg = !string.IsNullOrEmpty(currentExePath) ? currentExePath : selfExe;
                if (exeArg.IndexOf('"') >= 0) {
                    error = "Caminho do executável inválido para configurar o firewall.";
                    return false;
                }
                string args = string.Format("--configure-firewall {0} {1} \"{2}\"", httpPort, udpPort, exeArg);

                var psi = new ProcessStartInfo {
                    FileName = selfExe,
                    Arguments = args,
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using (var proc = Process.Start(psi)) {
                    if (proc == null) {
                        error = "Não foi possível iniciar o processo elevado para configurar o firewall.";
                        return false;
                    }
                    proc.WaitForExit();
                    if (proc.ExitCode == 0) {
                        return true;
                    }
                    error = "Falha ao aplicar regras no Firewall do Windows (código " + proc.ExitCode + ").";
                    return false;
                }
            } catch (Win32Exception wex) {
                if (wex.NativeErrorCode == 1223) {
                    error = "Autorização de administrador (UAC) cancelada pelo usuário.";
                } else {
                    error = wex.Message;
                }
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public static bool ConfigureFirewallElevated(int httpPort, int udpPort, string currentExePath, out string error) {
            error = null;
            try {
                if (httpPort < 1024 || httpPort > 65535) httpPort = AppInfo.DefaultHttpPort;
                if (udpPort < 1024 || udpPort > 65535) udpPort = AppInfo.DefaultDiscoveryPort;

                string ignored;
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", TcpRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", UdpRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", AppRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", LocalAppRuleName), out ignored);

                string tcpOut;
                int tcpCode = RunNetsh(
                    string.Format("advfirewall firewall add rule name=\"{0}\" dir=in action=allow protocol=TCP localport={1} profile=any enable=yes",
                        TcpRuleName, httpPort),
                    out tcpOut);
                if (tcpCode != 0) {
                    error = "Falha ao criar regra TCP " + httpPort + ": " + (tcpOut ?? "").Trim();
                    return false;
                }

                string udpOut;
                int udpCode = RunNetsh(
                    string.Format("advfirewall firewall add rule name=\"{0}\" dir=in action=allow protocol=UDP localport={1} profile=any enable=yes",
                        UdpRuleName, udpPort),
                    out udpOut);
                if (udpCode != 0) {
                    error = "Falha ao criar regra UDP " + udpPort + ": " + (udpOut ?? "").Trim();
                    return false;
                }

                string deployedExe = StartupEngine.GetDeploymentExePath();
                if (!string.IsNullOrEmpty(deployedExe) && File.Exists(deployedExe)) {
                    RunNetsh(
                        string.Format("advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" profile=any enable=yes",
                            AppRuleName, deployedExe),
                        out ignored);
                }

                if (!string.IsNullOrEmpty(currentExePath) &&
                    currentExePath.IndexOf('"') < 0 &&
                    File.Exists(currentExePath) &&
                    string.Equals(Path.GetExtension(currentExePath), ".exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(currentExePath, deployedExe, StringComparison.OrdinalIgnoreCase)) {
                    RunNetsh(
                        string.Format("advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" profile=any enable=yes",
                            LocalAppRuleName, currentExePath),
                        out ignored);
                }

                return true;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        private static int RunNetsh(string arguments, out string output) {
            output = string.Empty;
            var psi = new ProcessStartInfo {
                FileName = "netsh",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(psi)) {
                if (proc == null) return -1;
                string stdOut = proc.StandardOutput.ReadToEnd();
                string stdErr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                output = string.IsNullOrEmpty(stdOut) ? stdErr : stdOut;
                return proc.ExitCode;
            }
        }
    }
}
