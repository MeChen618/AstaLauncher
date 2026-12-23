using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstaPSLauncher.Models;

namespace AstaPSLauncher.Services
{
    public class ServerManager
    {
        private Process _serverProcess;
        private Process _mongoProcess;
        private readonly object _sync = new object();
        private readonly List<string> _logBuffer = new List<string>();
        private const int MaxLogLines = 1500;

        public event Action<string, bool> LogReceived;
        public event Action<bool> RunningStateChanged;

        public bool IsRunning
        {
            get
            {
                lock (_sync)
                {
                    try
                    {
                        return _serverProcess != null && !_serverProcess.HasExited;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        public bool IsMongoRunning
        {
            get
            {
                lock (_sync)
                {
                    try
                    {
                        if (_mongoProcess != null && !_mongoProcess.HasExited)
                            return true;
                    }
                    catch { }
                }
                try
                {
                    return Process.GetProcessesByName("mongod").Length > 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        public int ServerPid
        {
            get
            {
                lock (_sync)
                {
                    try
                    {
                        return (_serverProcess != null && !_serverProcess.HasExited) ? _serverProcess.Id : -1;
                    }
                    catch { return -1; }
                }
            }
        }

        public List<string> GetLogSnapshot()
        {
            lock (_sync)
            {
                return new List<string>(_logBuffer);
            }
        }

        public void ClearLogs()
        {
            lock (_sync)
            {
                _logBuffer.Clear();
            }
        }

        public bool StartServer(LauncherConfig config, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (IsRunning)
            {
                errorMessage = L10n.T("AstaPS 服务端已经在运行中。", "AstaPS server is already running.");
                return true;
            }

            if (config == null)
            {
                errorMessage = "配置无效。";
                return false;
            }

            // Optional MongoDB auto-start (with auto data-dir creation & port readiness wait!)
            if (config.EnableMongoAutoStart && !IsMongoRunning && !string.IsNullOrWhiteSpace(config.MongoExePath))
            {
                if (File.Exists(config.MongoExePath))
                {
                    try
                    {
                        EnsureMongoDataDirFromArgs(config.MongoArgs);
                        ProcessStartInfo msi = new ProcessStartInfo();
                        msi.FileName = config.MongoExePath;
                        msi.Arguments = config.MongoArgs ?? string.Empty;
                        msi.WorkingDirectory = Path.GetDirectoryName(config.MongoExePath);
                        msi.UseShellExecute = false;
                        msi.CreateNoWindow = true;
                        _mongoProcess = Process.Start(msi);
                        AppendLog("[系统] 已自动拉起内置 MongoDB 数据库进程，正在等待 27017 端口就绪...", false);

                        for (int i = 0; i < 20; i++)
                        {
                            if (IsTcpPortOpen("127.0.0.1", 27017, 250)) break;
                            Thread.Sleep(250);
                        }
                        AppendLog("[系统] MongoDB 数据库已就绪 (127.0.0.1:27017)。", false);
                    }
                    catch (Exception mex)
                    {
                        AppendLog("[警告] 自动启动 MongoDB 失败: " + mex.Message, true);
                    }
                }
                else
                {
                    AppendLog("[警告] 配置的 MongoDB 路径不存在: " + config.MongoExePath, true);
                }
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            string mode = string.IsNullOrWhiteSpace(config.ServerStartMode) ? "Jar" : config.ServerStartMode;
            if (string.Equals(mode, "Jar", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(config.ServerJarPath) || !File.Exists(config.ServerJarPath))
                {
                    errorMessage = L10n.T("尚未配置有效的 AstaPS 服务端 .jar 文件路径，请先在「部署中心」从 GitHub 一键拉取或在「设置 -> AstaPS 服务端」中指定。", "No valid AstaPS server .jar configured. Pull one from GitHub in the Deploy Center or set it in Settings.");
                    return false;
                }

                string javaExe = string.IsNullOrWhiteSpace(config.JavaPath) ? "java" : config.JavaPath.Trim();
                string jvmArgs = string.IsNullOrWhiteSpace(config.JvmArgs) ? "-Xms1G -Xmx4G" : config.JvmArgs.Trim();
                string srvArgs = string.IsNullOrWhiteSpace(config.ServerArgs) ? string.Empty : " " + config.ServerArgs.Trim();
                string workDir = !string.IsNullOrWhiteSpace(config.ServerDirectory) && Directory.Exists(config.ServerDirectory)
                    ? config.ServerDirectory
                    : Path.GetDirectoryName(config.ServerJarPath);

                psi.FileName = javaExe;
                psi.Arguments = string.Format("{0} -Dfile.encoding=UTF-8 -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -jar \"{1}\"{2}", jvmArgs, config.ServerJarPath, srvArgs);
                psi.WorkingDirectory = workDir;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(config.ServerScriptPath) || !File.Exists(config.ServerScriptPath))
                {
                    errorMessage = "尚未配置有效的服务端启动脚本或程序路径（.bat / .cmd / .exe）。";
                    return false;
                }

                string ext = Path.GetExtension(config.ServerScriptPath).ToLowerInvariant();
                string workDir = !string.IsNullOrWhiteSpace(config.ServerDirectory) && Directory.Exists(config.ServerDirectory)
                    ? config.ServerDirectory
                    : Path.GetDirectoryName(config.ServerScriptPath);

                if (ext == ".bat" || ext == ".cmd")
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = string.Format("/c \"\"{0}\" {1}\"", config.ServerScriptPath, config.ServerArgs ?? string.Empty);
                }
                else
                {
                    psi.FileName = config.ServerScriptPath;
                    psi.Arguments = config.ServerArgs ?? string.Empty;
                }
                psi.WorkingDirectory = workDir;
            }

            try
            {
                Process proc = new Process();
                proc.StartInfo = psi;
                proc.EnableRaisingEvents = true;
                proc.OutputDataReceived += (s, e) =>
                {
                    if (e.Data != null) AppendLog(e.Data, false);
                };
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null) AppendLog(e.Data, true);
                };
                proc.Exited += (s, e) =>
                {
                    int code = 0;
                    try { code = proc.ExitCode; } catch { }
                    AppendLog(string.Format("[系统] AstaPS 服务端进程已退出 (退出码: {0})。", code), code != 0);
                    lock (_sync)
                    {
                        if (_serverProcess == proc)
                            _serverProcess = null;
                    }
                    RaiseStateChanged(false);
                };

                AppendLog(string.Format("[系统] 正在启动 AstaPS 服务端: {0} {1}", psi.FileName, psi.Arguments), false);
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                lock (_sync)
                {
                    _serverProcess = proc;
                }
                RaiseStateChanged(true);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = L10n.Tf("启动 AstaPS 服务端失败：{0}", "Failed to start AstaPS server: {0}", ex.Message);
                AppendLog("[错误] " + errorMessage, true);
                RaiseStateChanged(false);
                return false;
            }
        }

        public bool SendCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return false;
            lock (_sync)
            {
                if (_serverProcess == null || _serverProcess.HasExited)
                    return false;
                try
                {
                    _serverProcess.StandardInput.WriteLine(command);
                    _serverProcess.StandardInput.Flush();
                    AppendLog("> " + command, false);
                    return true;
                }
                catch (Exception ex)
                {
                    AppendLog("[错误] 发送指令失败: " + ex.Message, true);
                    return false;
                }
            }
        }

        public Task StopServerAsync(bool alsoStopManagedMongo)
        {
            return Task.Run(() =>
            {
                Process proc = null;
                lock (_sync)
                {
                    proc = _serverProcess;
                }

                if (proc != null)
                {
                    try
                    {
                        if (!proc.HasExited)
                        {
                            AppendLog("[系统] 正在发送 stop 指令以优雅关闭服务端...", false);
                            try
                            {
                                proc.StandardInput.WriteLine("stop");
                                proc.StandardInput.Flush();
                            }
                            catch { }

                            if (!proc.WaitForExit(5000))
                            {
                                AppendLog("[系统] 等待超时，正在结束服务端进程树...", true);
                                KillProcessTree(proc.Id);
                                try { proc.Kill(); } catch { }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog("[警告] 停止服务端时发生异常: " + ex.Message, true);
                    }
                }

                if (alsoStopManagedMongo)
                {
                    Process mProc = null;
                    lock (_sync) { mProc = _mongoProcess; _mongoProcess = null; }
                    if (mProc != null)
                    {
                        try
                        {
                            if (!mProc.HasExited)
                            {
                                mProc.Kill();
                                AppendLog("[系统] 已停止由启动器拉起的 MongoDB 进程。", false);
                            }
                        }
                        catch { }
                    }
                }

                lock (_sync)
                {
                    _serverProcess = null;
                }
                RaiseStateChanged(false);
            });
        }

        public static async Task<string> ProbeStatusAsync(string statusUrl)
        {
            if (string.IsNullOrWhiteSpace(statusUrl))
                return "未配置状态探测接口";

            try
            {
                using (HttpClientHandler handler = new HttpClientHandler())
                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(3);
                    HttpResponseMessage resp = await client.GetAsync(statusUrl);
                    string body = await resp.Content.ReadAsStringAsync();
                    if (body.Length > 160) body = body.Substring(0, 160) + "...";
                    return string.Format("HTTP {0}: {1}", (int)resp.StatusCode, body.Replace("\r", " ").Replace("\n", " "));
                }
            }
            catch (Exception ex)
            {
                return "接口暂不可达 (" + ex.Message + ")";
            }
        }

        private static bool IsTcpPortOpen(string host, int port, int timeoutMs)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                    if (!ok) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureMongoDataDirFromArgs(string args)
        {
            if (string.IsNullOrWhiteSpace(args)) return;
            try
            {
                int idx = args.IndexOf("--dbpath", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return;
                string rest = args.Substring(idx + "--dbpath".Length).Trim();
                string dbPath;
                if (rest.StartsWith("\""))
                {
                    int endQ = rest.IndexOf('"', 1);
                    dbPath = endQ > 1 ? rest.Substring(1, endQ - 1) : rest.Trim('"');
                }
                else
                {
                    int sp = rest.IndexOf(' ');
                    dbPath = sp > 0 ? rest.Substring(0, sp) : rest;
                }
                if (!string.IsNullOrWhiteSpace(dbPath) && !Directory.Exists(dbPath))
                    Directory.CreateDirectory(dbPath);
            }
            catch { }
        }

        private static void KillProcessTree(int pid)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("taskkill", string.Format("/PID {0} /T /F", pid));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process tk = Process.Start(psi))
                {
                    if (tk != null) tk.WaitForExit(3000);
                }
            }
            catch
            {
            }
        }

        private void AppendLog(string line, bool isError)
        {
            string stamped = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), line);
            lock (_sync)
            {
                _logBuffer.Add(stamped);
                if (_logBuffer.Count > MaxLogLines)
                    _logBuffer.RemoveRange(0, _logBuffer.Count - MaxLogLines);
            }
            Action<string, bool> handler = LogReceived;
            if (handler != null)
                handler(stamped, isError);
        }

        private void RaiseStateChanged(bool running)
        {
            Action<bool> handler = RunningStateChanged;
            if (handler != null)
                handler(running);
        }
    }
}
