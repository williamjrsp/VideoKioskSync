using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace VideoKioskSync
{
    /// <summary>
    /// Helper nativo de self-update em C# (sem PowerShell).
    /// Copia o próprio executável para uma pasta de updates em %LocalAppData% e realiza
    /// a troca atômica com backup e rollback automático em caso de falha.
    /// </summary>
    public static class SelfUpdater
    {
        public static bool CanWriteToDirectory(string dirPath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
            {
                error = "Pasta do executável não encontrada.";
                return false;
            }
            string probe = Path.Combine(dirPath, ".vks_write_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0x01);
                }
                File.Delete(probe);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = "Sem permissão de escrita na pasta do executável (" + dirPath + "). Atualize via Admin/MDM ou instale em %LocalAppData%.";
                return false;
            }
            catch (Exception ex)
            {
                error = "Não foi possível validar permissão de escrita na pasta do executável: " + ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(probe)) File.Delete(probe); } catch { }
            }
        }

        public static bool LaunchNativeUpdater(
            string configDir,
            string currentExePath,
            string stagedExePath,
            string resultJsonPath,
            string logPath,
            string readyEventName,
            out string error)
        {
            return LaunchNativeUpdater(configDir, currentExePath, stagedExePath, resultJsonPath, logPath, readyEventName, false, 0, 0, 0, 0, null, null, out error);
        }

        public static bool LaunchNativeUpdater(
            string configDir,
            string currentExePath,
            string stagedExePath,
            string resultJsonPath,
            string logPath,
            string readyEventName,
            bool showSplash,
            int scrX,
            int scrY,
            int scrW,
            int scrH,
            string splashTitle,
            string splashSub,
            out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath))
                {
                    error = "Executável atual não localizado.";
                    return false;
                }
                if (string.IsNullOrEmpty(stagedExePath) || !File.Exists(stagedExePath))
                {
                    error = "Executável baixado não encontrado.";
                    return false;
                }

                string exeDir = Path.GetDirectoryName(currentExePath);
                if (!CanWriteToDirectory(exeDir, out error))
                {
                    return false;
                }

                string updatesDir = Path.Combine(configDir, "updates");
                if (!Directory.Exists(updatesDir))
                {
                    Directory.CreateDirectory(updatesDir);
                }

                // Remove updaters antigos que já não estejam em uso (preservando sempre o staged atual)
                CleanupOldUpdaters(updatesDir, stagedExePath);

                string helperPath = Path.Combine(updatesDir, "vks_updater_" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(currentExePath, helperPath, true);

                int currentPid = Process.GetCurrentProcess().Id;
                string safeLog = string.IsNullOrEmpty(logPath) ? "-" : logPath;
                string safeReady = string.IsNullOrEmpty(readyEventName) ? "-" : readyEventName;
                string safeResult = string.IsNullOrEmpty(resultJsonPath) ? "-" : resultJsonPath;
                string safeTitle = string.IsNullOrWhiteSpace(splashTitle) ? "VKS Player" : splashTitle.Replace("\"", "'");
                string safeSub = string.IsNullOrWhiteSpace(splashSub) ? "Aguarde o reinício automático." : splashSub.Replace("\"", "'");

                string args = string.Format(
                    "--apply-update {0} \"{1}\" \"{2}\" \"{3}\" \"{4}\" \"{5}\"",
                    currentPid,
                    stagedExePath,
                    currentExePath,
                    safeResult,
                    safeLog,
                    safeReady);

                EventWaitHandle splashShownEvt = null;
                bool useSplash = showSplash && scrW > 0 && scrH > 0 && !string.IsNullOrEmpty(readyEventName);
                if (useSplash)
                {
                    try
                    {
                        bool created;
                        splashShownEvt = new EventWaitHandle(false, EventResetMode.ManualReset, readyEventName + "_SplashShown", out created);
                        splashShownEvt.Reset();
                    }
                    catch { }
                    args += string.Format(
                        " --splash {0} {1} {2} {3} \"{4}\" \"{5}\"",
                        scrX, scrY, scrW, scrH, safeTitle, safeSub);
                }

                var psi = new ProcessStartInfo
                {
                    FileName = helperPath,
                    Arguments = args,
                    WorkingDirectory = updatesDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);

                // Aguarda o splash preto TopMost confirmar que já está desenhado antes do Player antigo fechar
                if (splashShownEvt != null)
                {
                    try { splashShownEvt.WaitOne(2000); } catch { }
                    try { splashShownEvt.Dispose(); } catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool TryHandleApplyUpdateArgs(string[] args)
        {
            if (args == null || args.Length == 0) return false;
            int idx = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--apply-update", StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0) return false;

            int exitCode = 1;
            try
            {
                if (idx + 6 < args.Length)
                {
                    int oldPid;
                    int.TryParse(args[idx + 1], out oldPid);
                    string staged = args[idx + 2];
                    string target = args[idx + 3];
                    string resultFile = args[idx + 4] == "-" ? null : args[idx + 4];
                    string logFile = args[idx + 5] == "-" ? null : args[idx + 5];
                    string readyEventName = args[idx + 6] == "-" ? null : args[idx + 6];

                    bool showSplash = false;
                    int sx = 0, sy = 0, sw = 0, sh = 0;
                    string splashTitle = "VKS Player";
                    string splashSub = "Aguarde o reinício automático.";
                    if (idx + 13 < args.Length && string.Equals(args[idx + 7], "--splash", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[idx + 8], out sx) &&
                            int.TryParse(args[idx + 9], out sy) &&
                            int.TryParse(args[idx + 10], out sw) &&
                            int.TryParse(args[idx + 11], out sh) &&
                            sw > 0 && sh > 0)
                        {
                            splashTitle = args[idx + 12];
                            splashSub = args[idx + 13];
                            showSplash = true;
                        }
                    }

                    exitCode = RunApplyUpdate(oldPid, staged, target, resultFile, logFile, readyEventName, showSplash, sx, sy, sw, sh, splashTitle, splashSub);
                }
            }
            catch { }

            Environment.Exit(exitCode);
            return true;
        }

        private static int RunApplyUpdate(
            int oldPid,
            string staged,
            string target,
            string resultFile,
            string logFile,
            string readyEventName,
            bool showSplash,
            int sx,
            int sy,
            int sw,
            int sh,
            string splashTitle,
            string splashSub)
        {
            WriteLog(logFile, string.Format("Iniciando self-update nativo PID={0} target={1}", oldPid, target));
            EventWaitHandle readyEvent = null;
            if (!string.IsNullOrEmpty(readyEventName))
            {
                try
                {
                    bool created;
                    readyEvent = new EventWaitHandle(false, EventResetMode.ManualReset, readyEventName, out created);
                    readyEvent.Reset();
                }
                catch { }
            }

            if (showSplash && sw > 0 && sh > 0 && !string.IsNullOrEmpty(readyEventName))
            {
                StartSplashThread(sx, sy, sw, sh, splashTitle, splashSub, readyEventName);
            }

            try
            {
                // 1. Aguarda processo anterior encerrar (até 15s)
                if (oldPid > 0)
                {
                    for (int i = 0; i < 60; i++)
                    {
                        if (!IsProcessAlive(oldPid)) break;
                        Thread.Sleep(250);
                    }
                    if (IsProcessAlive(oldPid))
                    {
                        WriteLog(logFile, "Forçando encerramento do PID antigo " + oldPid);
                        try
                        {
                            using (var p = Process.GetProcessById(oldPid))
                            {
                                p.Kill();
                                p.WaitForExit(3000);
                            }
                        }
                        catch { }
                    }
                }

                // 2. Backup + substituição com retries (normalizando para o nome oficial do executável)
                string workDir = Path.GetDirectoryName(target) ?? Environment.CurrentDirectory;
                string canonicalName = ResolveCanonicalExeName(staged);
                string finalTarget = !string.IsNullOrEmpty(canonicalName)
                    ? Path.Combine(workDir, canonicalName)
                    : target;
                bool renamedTarget = !string.Equals(Path.GetFullPath(finalTarget), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);

                string bak = finalTarget + ".bak";
                bool hadExistingFinal = File.Exists(finalTarget);
                bool swapped = false;
                string swapErr = string.Empty;

                for (int r = 0; r < 15; r++)
                {
                    if (!File.Exists(staged))
                    {
                        swapErr = "Arquivo de atualização não encontrado: " + staged;
                        break;
                    }
                    try
                    {
                        if (hadExistingFinal)
                        {
                            try { File.SetAttributes(finalTarget, FileAttributes.Normal); } catch { }
                            try
                            {
                                if (File.Exists(bak)) File.Delete(bak);
                                File.Move(finalTarget, bak);
                            }
                            catch
                            {
                                File.Copy(finalTarget, bak, true);
                            }
                        }
                        else if (File.Exists(target))
                        {
                            File.Copy(target, bak, true);
                        }
                        File.Copy(staged, finalTarget, true);
                        try { File.Delete(staged); } catch { }
                        swapped = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        swapErr = ex.Message;
                        Thread.Sleep(400);
                    }
                }

                if (!swapped)
                {
                    WriteLog(logFile, "Falha no swap: " + swapErr);
                    string failMsg = !string.IsNullOrEmpty(swapErr)
                        ? "Não foi possível substituir o executável: " + swapErr
                        : "Não foi possível substituir o executável em uso.";
                    WriteResultJson(resultFile, false, failMsg);
                    SignalEvent(readyEvent);
                    TryStartProcess(target, workDir, "--update-failed");
                    return 1;
                }

                WriteLog(logFile, string.Format("Swap concluído (target={0}, renamed={1}); iniciando versão nova --post-update", finalTarget, renamedTarget));
                Thread.Sleep(350);

                Process newProc = TryStartProcess(finalTarget, workDir, "--post-update");
                Thread.Sleep(2500);

                if (newProc == null || newProc.HasExited)
                {
                    WriteLog(logFile, "Novo executável encerrou prematuramente; aplicando rollback");
                    try
                    {
                        if (renamedTarget)
                        {
                            if (hadExistingFinal && File.Exists(bak))
                            {
                                File.Copy(bak, finalTarget, true);
                            }
                            else if (File.Exists(finalTarget))
                            {
                                File.Delete(finalTarget);
                            }
                        }
                        else if (File.Exists(bak))
                        {
                            File.Copy(bak, target, true);
                        }
                    }
                    catch { }
                    WriteResultJson(resultFile, false, "Novo executável encerrou inesperadamente; versão anterior restaurada.");
                    SignalEvent(readyEvent);
                    TryStartProcess(target, workDir, "--update-failed");
                    return 1;
                }

                // Se houve renomeação (ex.: VKSPlayer_v1.1.1.exe -> VideoKioskSyncPlayer.exe), remove o executável antigo
                if (renamedTarget && File.Exists(target))
                {
                    try
                    {
                        File.Delete(target);
                        WriteLog(logFile, "Executável antigo renomeado/removido: " + target);
                    }
                    catch (Exception ex)
                    {
                        WriteLog(logFile, "Aviso: não foi possível remover executável antigo: " + ex.Message);
                    }
                }

                WriteLog(logFile, "Novo executável ativo PID=" + newProc.Id);
                if (readyEvent != null)
                {
                    try { readyEvent.WaitOne(8000); } catch { }
                    SignalEvent(readyEvent);
                }
                return 0;
            }
            finally
            {
                if (readyEvent != null)
                {
                    try { readyEvent.Dispose(); } catch { }
                }
            }
        }

        private static void StartSplashThread(int sx, int sy, int sw, int sh, string pName, string pSub, string evName)
        {
            var t = new Thread(() =>
            {
                try
                {
                    var f = new System.Windows.Forms.Form
                    {
                        FormBorderStyle = System.Windows.Forms.FormBorderStyle.None,
                        StartPosition = System.Windows.Forms.FormStartPosition.Manual,
                        Bounds = new System.Drawing.Rectangle(sx, sy, sw, sh),
                        BackColor = System.Drawing.Color.Black,
                        TopMost = true,
                        ShowInTaskbar = false
                    };
                    var panel = new System.Windows.Forms.TableLayoutPanel
                    {
                        Dock = System.Windows.Forms.DockStyle.Fill,
                        ColumnCount = 1,
                        RowCount = 5
                    };
                    panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 40f));
                    panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
                    panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
                    panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
                    panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 60f));

                    panel.Controls.Add(new System.Windows.Forms.Label
                    {
                        Text = pName,
                        AutoSize = true,
                        Anchor = System.Windows.Forms.AnchorStyles.None,
                        ForeColor = System.Drawing.Color.FromArgb(56, 189, 248),
                        Font = new System.Drawing.Font("Segoe UI Semibold", 44f)
                    }, 0, 1);
                    panel.Controls.Add(new System.Windows.Forms.Label
                    {
                        Text = "Atualizando VKS Player...",
                        AutoSize = true,
                        Anchor = System.Windows.Forms.AnchorStyles.None,
                        ForeColor = System.Drawing.Color.White,
                        Font = new System.Drawing.Font("Segoe UI", 22f),
                        Padding = new System.Windows.Forms.Padding(0, 14, 0, 6)
                    }, 0, 2);
                    panel.Controls.Add(new System.Windows.Forms.Label
                    {
                        Text = pSub,
                        AutoSize = true,
                        Anchor = System.Windows.Forms.AnchorStyles.None,
                        ForeColor = System.Drawing.Color.FromArgb(148, 163, 184),
                        Font = new System.Drawing.Font("Segoe UI", 14f)
                    }, 0, 3);
                    f.Controls.Add(panel);

                    var timer = new System.Windows.Forms.Timer { Interval = 25 };
                    DateTime startUtc = DateTime.UtcNow;
                    bool fadingOut = false;

                    f.Shown += (s, e) =>
                    {
                        try { f.Refresh(); } catch { }
                        try
                        {
                            using (var shownEv = EventWaitHandle.OpenExisting(evName + "_SplashShown"))
                            {
                                shownEv.Set();
                            }
                        }
                        catch { }
                    };

                    timer.Tick += (s, e) =>
                    {
                        if (fadingOut)
                        {
                            double nextOp = f.Opacity - 0.12; // ~210ms total em ticks de 25ms
                            if (nextOp <= 0.02)
                            {
                                timer.Stop();
                                f.Close();
                            }
                            else
                            {
                                f.Opacity = nextOp;
                            }
                            return;
                        }

                        if ((DateTime.UtcNow - startUtc).TotalSeconds > 15)
                        {
                            fadingOut = true;
                            return;
                        }
                        try
                        {
                            using (var ev = EventWaitHandle.OpenExisting(evName))
                            {
                                if (ev.WaitOne(0))
                                {
                                    fadingOut = true;
                                }
                            }
                        }
                        catch { }
                    };
                    timer.Start();
                    System.Windows.Forms.Application.Run(f);
                }
                catch { }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        private static bool IsProcessAlive(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private static Process TryStartProcess(string exePath, string workDir, string args)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    WorkingDirectory = workDir,
                    UseShellExecute = false
                };
                return Process.Start(psi);
            }
            catch
            {
                return null;
            }
        }

        private static void SignalEvent(EventWaitHandle ev)
        {
            if (ev == null) return;
            try { ev.Set(); } catch { }
        }

        private static void WriteResultJson(string path, bool success, string error)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string escErr = (error ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
                string json = string.Format("{{\"Success\":{0},\"Error\":\"{1}\"}}", success ? "true" : "false", escErr);
                File.WriteAllText(path, json, Encoding.UTF8);
            }
            catch { }
        }

        private static void WriteLog(string path, string msg)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine;
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch { }
        }

        private static string ResolveCanonicalExeName(string stagedExePath)
        {
            if (string.IsNullOrEmpty(stagedExePath) || !File.Exists(stagedExePath)) return null;
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(stagedExePath);
                string orig = fvi != null ? (fvi.OriginalFilename ?? string.Empty).Trim() : string.Empty;
                if (string.Equals(orig, "VideoKioskSyncPlayer.exe", StringComparison.OrdinalIgnoreCase))
                    return "VideoKioskSyncPlayer.exe";
                if (string.Equals(orig, "VideoKioskSyncRemote.exe", StringComparison.OrdinalIgnoreCase))
                    return "VideoKioskSyncRemote.exe";
            }
            catch { }
            return null;
        }

        private static void CleanupOldUpdaters(string updatesDir, string keepStagedPath)
        {
            try
            {
                string keepFull = null;
                if (!string.IsNullOrEmpty(keepStagedPath))
                {
                    try { keepFull = Path.GetFullPath(keepStagedPath); } catch { keepFull = keepStagedPath; }
                }

                string[] patterns = new string[] {
                    "vks_updater_*.exe",
                    "vks_*update_*.ps1",
                    "dl_*.tmp",
                    "gh_*",
                    "vks_player_staged_*.exe",
                    "vks_remote_staged_*.exe"
                };
                for (int p = 0; p < patterns.Length; p++)
                {
                    string[] files = Directory.GetFiles(updatesDir, patterns[p]);
                    for (int i = 0; i < files.Length; i++)
                    {
                        try
                        {
                            string candidate = files[i];
                            if (keepFull != null)
                            {
                                string candFull;
                                try { candFull = Path.GetFullPath(candidate); } catch { candFull = candidate; }
                                if (string.Equals(candFull, keepFull, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }
                            File.Delete(candidate);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
    }
}
