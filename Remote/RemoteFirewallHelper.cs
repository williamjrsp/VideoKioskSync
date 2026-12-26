using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace VideoKioskSync.Client
{
    /// <summary>
    /// Verifica e configura regras do Windows Defender Firewall para o VideoKioskSync Remote
    /// (saída/entrada do executável e porta UDP de descoberta na rede local/VPN).
    /// </summary>
    public static class RemoteFirewallHelper
    {
        public const string AppInRuleName = "VideoKioskSync Remote (App In)";
        public const string AppOutRuleName = "VideoKioskSync Remote (App Out)";
        public const string UdpInRuleName = "VideoKioskSync Remote (UDP In)";
        public const string UdpOutRuleName = "VideoKioskSync Remote (UDP Out)";

        public static bool IsRunningAsAdmin()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsFirewallConfigured(int udpPort)
        {
            try
            {
                string outText;
                int inCode = RunNetsh(
                    string.Format("advfirewall firewall show rule name=\"{0}\"", AppInRuleName),
                    out outText);
                if (inCode != 0) return false;

                int outCode = RunNetsh(
                    string.Format("advfirewall firewall show rule name=\"{0}\"", AppOutRuleName),
                    out outText);
                if (outCode != 0) return false;

                int udpCode = RunNetsh(
                    string.Format("advfirewall firewall show rule name=\"{0}\"", UdpInRuleName),
                    out outText);
                if (udpCode != 0 || string.IsNullOrEmpty(outText) || outText.IndexOf(udpPort.ToString(), StringComparison.Ordinal) < 0)
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ConfigureFirewall(int udpPort, string currentExePath, out string error)
        {
            error = null;
            if (udpPort < 1024 || udpPort > 65535) udpPort = AppInfo.DefaultDiscoveryPort;

            if (IsRunningAsAdmin())
            {
                return ConfigureFirewallElevated(udpPort, currentExePath, out error);
            }

            try
            {
                string selfExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(selfExe) || !File.Exists(selfExe))
                {
                    error = "Executável do Remote não encontrado para solicitar elevação.";
                    return false;
                }

                string exeArg = !string.IsNullOrEmpty(currentExePath) ? currentExePath : selfExe;
                if (exeArg.IndexOf('"') >= 0)
                {
                    error = "Caminho do executável inválido para configurar o firewall.";
                    return false;
                }

                string args = string.Format("--configure-remote-firewall {0} \"{1}\"", udpPort, exeArg);
                var psi = new ProcessStartInfo
                {
                    FileName = selfExe,
                    Arguments = args,
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        error = "Não foi possível iniciar o processo elevado para configurar o firewall.";
                        return false;
                    }
                    proc.WaitForExit();
                    if (proc.ExitCode == 0) return true;
                    error = "Falha ao aplicar regras no Firewall do Windows (código " + proc.ExitCode + ").";
                    return false;
                }
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                {
                    error = "Autorização de administrador (UAC) cancelada pelo usuário.";
                }
                else
                {
                    error = wex.Message;
                }
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool ConfigureFirewallElevated(int udpPort, string currentExePath, out string error)
        {
            error = null;
            try
            {
                if (udpPort < 1024 || udpPort > 65535) udpPort = AppInfo.DefaultDiscoveryPort;
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath) ||
                    !currentExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    currentExePath.IndexOf('"') >= 0)
                {
                    error = "Executável do Remote inválido.";
                    return false;
                }

                string ignored;
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", AppInRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", AppOutRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", UdpInRuleName), out ignored);
                RunNetsh(string.Format("advfirewall firewall delete rule name=\"{0}\"", UdpOutRuleName), out ignored);

                string outMsg;
                int c1 = RunNetsh(string.Format(
                    "advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" profile=any enable=yes",
                    AppInRuleName, currentExePath), out outMsg);
                if (c1 != 0) { error = "Falha ao criar regra de entrada do app: " + outMsg; return false; }

                int c2 = RunNetsh(string.Format(
                    "advfirewall firewall add rule name=\"{0}\" dir=out action=allow program=\"{1}\" profile=any enable=yes",
                    AppOutRuleName, currentExePath), out outMsg);
                if (c2 != 0) { error = "Falha ao criar regra de saída do app: " + outMsg; return false; }

                int c3 = RunNetsh(string.Format(
                    "advfirewall firewall add rule name=\"{0}\" dir=in action=allow protocol=UDP localport={1} profile=any enable=yes",
                    UdpInRuleName, udpPort), out outMsg);
                if (c3 != 0) { error = "Falha ao criar regra UDP de entrada: " + outMsg; return false; }

                int c4 = RunNetsh(string.Format(
                    "advfirewall firewall add rule name=\"{0}\" dir=out action=allow protocol=UDP remoteport={1} profile=any enable=yes",
                    UdpOutRuleName, udpPort), out outMsg);
                if (c4 != 0) { error = "Falha ao criar regra UDP de saída: " + outMsg; return false; }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static int RunNetsh(string arguments, out string output)
        {
            output = string.Empty;
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(psi))
            {
                if (proc == null) return -1;
                string stdOut = proc.StandardOutput.ReadToEnd();
                string stdErr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                output = string.IsNullOrWhiteSpace(stdOut) ? stdErr : stdOut;
                return proc.ExitCode;
            }
        }
    }
}
