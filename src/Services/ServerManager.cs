using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstaPSLauncher.Models;

namespace AstaPSLauncher.Services
{
    public class ServerManager
    {
        private Process _serverProcess;
        private Process _mongoProcess;
        private int _lastMongoPort = 27017;
        private bool _isStarting;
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
                if (IsTcpPortOpen("127.0.0.1", _lastMongoPort, 150))
                    return true;

                lock (_sync)
                {
                    try
                    {
                        if (_mongoProcess != null && !_mongoProcess.HasExited)
                            return true;
                    }
                    catch { }
                }
                return false;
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

        public Task<Tuple<bool, string>> StartServerAsync(LauncherConfig config)
        {
            return Task.Run(() =>
            {
                string err;
                bool ok = StartServer(config, out err);
                return Tuple.Create(ok, err);
            });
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
                errorMessage = L10n.T("配置无效。", "Invalid configuration.");
                return false;
            }

            lock (_sync)
            {
                if (_isStarting)
                {
                    errorMessage = L10n.T("AstaPS 服务端正在启动中，请稍候。", "AstaPS server is already starting, please wait.");
                    return false;
                }
                _isStarting = true;
            }

            try
            {
                return StartServerCore(config, out errorMessage);
            }
            finally
            {
                lock (_sync)
                {
                    _isStarting = false;
                }
            }
        }

        private bool StartServerCore(LauncherConfig config, out string errorMessage)
        {
            errorMessage = string.Empty;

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

            string mongoError;
            if (!EnsureMongoReadyBeforeServerStart(config, out mongoError))
            {
                errorMessage = mongoError;
                return false;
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
                    int mongoPort;
                    lock (_sync)
                    {
                        mProc = _mongoProcess;
                        _mongoProcess = null;
                        mongoPort = _lastMongoPort;
                    }
                    if (mProc != null)
                    {
                        try
                        {
                            if (!mProc.HasExited)
                            {
                                TrySendMongoShutdownCommand("127.0.0.1", mongoPort);
                                if (!mProc.WaitForExit(1500))
                                {
                                    mProc.Kill();
                                }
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

        private bool EnsureMongoReadyBeforeServerStart(LauncherConfig config, out string mongoError)
        {
            mongoError = string.Empty;
            string appBaseDir = AppDomain.CurrentDomain.BaseDirectory;
            int mongoPort = ParseMongoPortFromArgs(config.MongoArgs);
            lock (_sync) { _lastMongoPort = mongoPort; }

            if (IsTcpPortOpen("127.0.0.1", mongoPort, 200))
            {
                AppendLog(string.Format("[系统] 检测到 MongoDB 已在 127.0.0.1:{0} 运行。", mongoPort), false);
                return true;
            }

            // If we previously launched a managed mongod that is still warming up, wait for it before spawning another.
            Process existingManaged = null;
            lock (_sync)
            {
                try
                {
                    if (_mongoProcess != null && !_mongoProcess.HasExited)
                        existingManaged = _mongoProcess;
                }
                catch { }
            }
            if (existingManaged != null)
            {
                AppendLog(string.Format("[系统] 正在等待已拉起的 MongoDB 进程监听 127.0.0.1:{0}...", mongoPort), false);
                for (int i = 0; i < 40; i++)
                {
                    if (IsTcpPortOpen("127.0.0.1", mongoPort, 200))
                    {
                        AppendLog(string.Format("[系统] MongoDB 数据库已就绪 (127.0.0.1:{0})。", mongoPort), false);
                        return true;
                    }
                    try { if (existingManaged.HasExited) break; } catch { break; }
                    Thread.Sleep(250);
                }
            }

            string configuredExe = (config.MongoExePath ?? string.Empty).Trim();
            string mongoExe = null;

            if (config.EnableMongoAutoStart)
            {
                if (!string.IsNullOrEmpty(configuredExe) && File.Exists(configuredExe))
                {
                    mongoExe = configuredExe;
                }
                else
                {
                    string detected = ServerEnvDeployService.ResolveMongoExecutable(config, appBaseDir);
                    if (!string.IsNullOrEmpty(detected))
                    {
                        mongoExe = detected;
                        config.MongoExePath = detected;
                        AppendLog("[系统] 自动定位到 MongoDB 可执行文件: " + detected, false);
                    }
                    else
                    {
                        mongoError = !string.IsNullOrEmpty(configuredExe)
                            ? L10n.Tf(
                                "配置的 MongoDB 路径不存在：{0}\n请在「部署中心」重新安装便携版 MongoDB，或在「设置 -> MongoDB 联动」中修正路径。",
                                "Configured MongoDB path does not exist: {0}\nReinstall portable MongoDB in Deploy Center or fix the path in Settings.",
                                configuredExe)
                            : L10n.T(
                                "已开启 MongoDB 自动启动，但未检测到 mongod.exe。\n请在「部署中心」一键安装便携版 MongoDB，或在「设置 -> MongoDB 联动」中指定路径。",
                                "MongoDB auto-start is enabled, but mongod.exe was not found.\nInstall portable MongoDB in Deploy Center or configure its path in Settings.");
                        AppendLog("[错误] " + mongoError.Replace("\n", " "), true);
                        return false;
                    }
                }
            }
            else if (string.IsNullOrEmpty(configuredExe))
            {
                // Safety net: if config was never wired yet, auto-discover portable or local MongoDB
                string detected = ServerEnvDeployService.ResolveMongoExecutable(config, appBaseDir);
                if (!string.IsNullOrEmpty(detected))
                {
                    mongoExe = detected;
                    config.MongoExePath = detected;
                    config.EnableMongoAutoStart = true;
                    AppendLog(string.Format("[系统] 检测到 127.0.0.1:{0} 未运行，自动启用并拉起 MongoDB: {1}", mongoPort, detected), false);
                }
                else
                {
                    AppendLog(string.Format("[警告] 127.0.0.1:{0} 当前未监听且未检测到本机 MongoDB。如连接本地数据库将会超时，请先在「部署中心」一键安装便携版 MongoDB。", mongoPort), true);
                    return true;
                }
            }
            else
            {
                AppendLog(string.Format("[警告] 127.0.0.1:{0} 当前未监听（MongoDB 自动拉起已关闭）。如连接本地数据库将会超时，请在设置中开启自动拉起或手动启动 MongoDB 服务。", mongoPort), true);
                return true;
            }

            string effectiveArgs = BuildEffectiveMongoArgs(config.MongoArgs, appBaseDir);
            if (string.IsNullOrWhiteSpace(config.MongoArgs))
                config.MongoArgs = effectiveArgs;

            mongoPort = ParseMongoPortFromArgs(effectiveArgs);
            lock (_sync) { _lastMongoPort = mongoPort; }

            if (IsTcpPortOpen("127.0.0.1", mongoPort, 200))
            {
                AppendLog(string.Format("[系统] 检测到 MongoDB 已在 127.0.0.1:{0} 运行。", mongoPort), false);
                return true;
            }

            Process mongoProc = null;
            List<string> recentLines = new List<string>();
            object mongoLogSync = new object();
            bool startupFinished = false;
            ManualResetEventSlim outEof = new ManualResetEventSlim(false);
            ManualResetEventSlim errEof = new ManualResetEventSlim(false);

            try
            {
                EnsureMongoDataDirFromArgs(effectiveArgs);

                ProcessStartInfo msi = new ProcessStartInfo();
                msi.FileName = mongoExe;
                msi.Arguments = effectiveArgs;
                msi.WorkingDirectory = Path.GetDirectoryName(mongoExe);
                msi.UseShellExecute = false;
                msi.CreateNoWindow = true;
                msi.RedirectStandardOutput = true;
                msi.RedirectStandardError = true;
                msi.StandardOutputEncoding = Encoding.UTF8;
                msi.StandardErrorEncoding = Encoding.UTF8;

                mongoProc = new Process();
                mongoProc.StartInfo = msi;
                mongoProc.EnableRaisingEvents = true;

                Action<string, bool> handleMongoLine = (line, isErr) =>
                {
                    if (string.IsNullOrWhiteSpace(line)) return;
                    string snippet = ExtractMongoLogSnippet(line);
                    lock (mongoLogSync)
                    {
                        recentLines.Add(snippet);
                        if (recentLines.Count > 16)
                            recentLines.RemoveAt(0);
                    }
                    bool important = isErr ||
                                     line.IndexOf("\"s\":\"E\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("\"s\":\"F\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("fatal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (important)
                        AppendLog("[MongoDB] " + snippet, true);
                };

                mongoProc.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null)
                        outEof.Set();
                    else
                        handleMongoLine(e.Data, false);
                };
                mongoProc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null)
                        errEof.Set();
                    else
                        handleMongoLine(e.Data, true);
                };
                mongoProc.Exited += (s, e) =>
                {
                    lock (_sync)
                    {
                        if (_mongoProcess == mongoProc)
                            _mongoProcess = null;
                    }
                    if (startupFinished)
                    {
                        int code = 0;
                        try { code = mongoProc.ExitCode; } catch { }
                        AppendLog(string.Format("[警告] 启动器拉起的 MongoDB 进程已退出 (退出码: {0})。", code), code != 0);
                    }
                };

                AppendLog(string.Format("[系统] 正在拉起 MongoDB: \"{0}\" {1}", mongoExe, effectiveArgs), false);
                mongoProc.Start();
                mongoProc.BeginOutputReadLine();
                mongoProc.BeginErrorReadLine();

                lock (_sync)
                {
                    _mongoProcess = mongoProc;
                }

                bool ready = false;
                for (int i = 0; i < 80; i++)
                {
                    if (IsTcpPortOpen("127.0.0.1", mongoPort, 200))
                    {
                        ready = true;
                        break;
                    }
                    try
                    {
                        if (mongoProc.HasExited)
                            break;
                    }
                    catch
                    {
                        break;
                    }
                    Thread.Sleep(250);
                }

                startupFinished = true;

                if (ready)
                {
                    AppendLog(string.Format("[系统] MongoDB 数据库已就绪 (127.0.0.1:{0})。", mongoPort), false);
                    return true;
                }

                bool exited = false;
                int exitCode = 0;
                try
                {
                    exited = mongoProc.HasExited;
                    if (exited)
                    {
                        outEof.Wait(500);
                        errEof.Wait(500);
                        exitCode = mongoProc.ExitCode;
                    }
                    else
                    {
                        try { mongoProc.Kill(); } catch { }
                        outEof.Wait(300);
                        errEof.Wait(300);
                    }
                }
                catch { }

                lock (_sync)
                {
                    if (_mongoProcess == mongoProc)
                        _mongoProcess = null;
                }

                List<string> snapshot;
                lock (mongoLogSync) { snapshot = new List<string>(recentLines); }

                mongoError = FormatMongoStartupFailure(exited, exitCode, snapshot, mongoPort);
                AppendLog("[错误] " + mongoError.Replace("\n", " | "), true);
                return false;
            }
            catch (Exception mex)
            {
                if (mongoProc != null)
                {
                    lock (_sync)
                    {
                        if (_mongoProcess == mongoProc)
                            _mongoProcess = null;
                    }
                }
                mongoError = L10n.Tf(
                    "启动 MongoDB 失败：{0}\n请检查 mongod.exe 路径权限，或在「部署中心」重新安装便携版 MongoDB。",
                    "Failed to launch MongoDB: {0}\nCheck mongod.exe permissions or reinstall portable MongoDB in Deploy Center.",
                    mex.Message);
                AppendLog("[错误] " + mongoError.Replace("\n", " "), true);
                return false;
            }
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

        public static int ParseMongoPortFromArgs(string args)
        {
            if (string.IsNullOrWhiteSpace(args)) return 27017;
            try
            {
                Match m = Regex.Match(args, @"(?:^|\s)--port(?:=|\s+)(\d{1,5})(?:\s|$)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    int port;
                    if (int.TryParse(m.Groups[1].Value, out port) && port >= 1 && port <= 65535)
                        return port;
                }
            }
            catch { }
            return 27017;
        }

        public static string BuildEffectiveMongoArgs(string configuredArgs, string appBaseDir)
        {
            string trimmed = (configuredArgs ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
                return ServerEnvDeployService.BuildDefaultMongoArgs(appBaseDir);

            bool hasDbPath = Regex.IsMatch(trimmed, @"(?:^|\s)--dbpath(?:=|\s|$)", RegexOptions.IgnoreCase);
            bool hasConfigFile = Regex.IsMatch(trimmed, @"(?:^|\s)(?:--config|-f)(?:=|\s|$)", RegexOptions.IgnoreCase);
            if (!hasDbPath && !hasConfigFile)
            {
                string baseDir = string.IsNullOrWhiteSpace(appBaseDir) ? AppDomain.CurrentDomain.BaseDirectory : appBaseDir;
                string mongoDataDir = Path.Combine(baseDir, "runtime", "mongodb", "data").TrimEnd('\\', '/');
                try { Directory.CreateDirectory(mongoDataDir); } catch { }
                trimmed = string.Format("{0} --dbpath \"{1}\"", trimmed, mongoDataDir);
            }

            return trimmed;
        }

        private static string ExtractMongoLogSnippet(string rawLine)
        {
            string trimmed = (rawLine ?? string.Empty).Trim();
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
            {
                Match msgMatch = Regex.Match(trimmed, "\"msg\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
                if (msgMatch.Success)
                {
                    string msg = msgMatch.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
                    Match errMatch = Regex.Match(trimmed, "\"error\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
                    if (errMatch.Success)
                    {
                        string errDetail = errMatch.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
                        msg = msg + ": " + errDetail;
                    }
                    if (msg.Length > 240) msg = msg.Substring(0, 240) + "...";
                    return msg;
                }
            }
            if (trimmed.Length > 240) trimmed = trimmed.Substring(0, 240) + "...";
            return trimmed;
        }

        private static string FormatMongoStartupFailure(bool exited, int exitCode, List<string> recentLines, int mongoPort)
        {
            string reason;
            if (exited)
            {
                if (exitCode == unchecked((int)0xC000001D))
                {
                    reason = L10n.T(
                        "MongoDB 进程因非法指令退出 (退出码 0xC000001D)：当前 CPU 可能不支持 AVX 指令集（MongoDB 5.0+ 必需），请改用 MongoDB 4.4 或启用外部数据库。",
                        "MongoDB exited with illegal instruction (0xC000001D): your CPU may lack AVX support required by MongoDB 5.0+. Please use MongoDB 4.4 or an external database.");
                }
                else if (exitCode == unchecked((int)0xC0000135))
                {
                    reason = L10n.T(
                        "MongoDB 进程因缺少系统运行库退出 (退出码 0xC0000135)：请先安装 Microsoft Visual C++ 2015-2022 Redistributable (x64)。",
                        "MongoDB exited due to a missing DLL (0xC0000135): please install Microsoft Visual C++ 2015-2022 Redistributable (x64).");
                }
                else if (exitCode == 48)
                {
                    reason = L10n.Tf(
                        "MongoDB 启动失败 (退出码 48)：端口 127.0.0.1:{0} 可能被其他程序占用，或监听地址无效。",
                        "MongoDB failed to start (exit code 48): port 127.0.0.1:{0} may already be in use or bind address is invalid.",
                        mongoPort);
                }
                else if (exitCode == 100)
                {
                    reason = L10n.T(
                        "MongoDB 启动失败 (退出码 100)：数据目录 (--dbpath) 不可写、磁盘空间不足或存在损坏的 mongod.lock 文件。",
                        "MongoDB failed to start (exit code 100): data directory (--dbpath) is not writable, disk is full, or mongod.lock is corrupted.");
                }
                else
                {
                    reason = L10n.Tf(
                        "MongoDB 进程已异常退出 (退出码: {0})，未能监听 127.0.0.1:{1}。",
                        "MongoDB process exited unexpectedly (exit code: {0}) before listening on 127.0.0.1:{1}.",
                        exitCode, mongoPort);
                }
            }
            else
            {
                reason = L10n.Tf(
                    "等待 MongoDB 监听 127.0.0.1:{0} 超时（20 秒），已取消启动 AstaPS 服务端。",
                    "Timed out after 20s waiting for MongoDB to listen on 127.0.0.1:{0}; AstaPS startup aborted.",
                    mongoPort);
            }

            if (recentLines != null && recentLines.Count > 0)
            {
                string lastLine = recentLines[recentLines.Count - 1];
                if (!string.IsNullOrWhiteSpace(lastLine))
                    reason = reason + "\n" + L10n.T("最后日志：", "Last log: ") + lastLine;
            }

            return reason;
        }

        private static void TrySendMongoShutdownCommand(string host, int port)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(500, false)) return;
                    client.EndConnect(ar);
                    client.SendTimeout = 500;
                    client.ReceiveTimeout = 500;

                    byte[] packet = BuildMongoShutdownOpMsg();
                    NetworkStream stream = client.GetStream();
                    stream.Write(packet, 0, packet.Length);
                    stream.Flush();
                }
            }
            catch { }
        }

        public static byte[] BuildMongoShutdownOpMsg()
        {
            // BSON document: { "shutdown": (int32)1, "$db": (string)"admin" }
            // Header(16) + flagBits(4) + sectionKind(1) + BSON(34) = 55 bytes
            using (MemoryStream ms = new MemoryStream(55))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(55);    // messageLength
                bw.Write(1);     // requestID
                bw.Write(0);     // responseTo
                bw.Write(2013);  // OP_MSG
                bw.Write(0);     // flagBits
                bw.Write((byte)0); // section kind 0 (body)

                bw.Write(34);    // BSON doc length
                bw.Write((byte)0x10); // int32
                bw.Write(Encoding.ASCII.GetBytes("shutdown\0"));
                bw.Write(1);
                bw.Write((byte)0x02); // utf8 string
                bw.Write(Encoding.ASCII.GetBytes("$db\0"));
                bw.Write(6);     // "admin\0" length
                bw.Write(Encoding.ASCII.GetBytes("admin\0"));
                bw.Write((byte)0x00); // BSON terminator
                bw.Flush();
                return ms.ToArray();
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
                string rest = args.Substring(idx + "--dbpath".Length).TrimStart();
                if (rest.StartsWith("="))
                    rest = rest.Substring(1).TrimStart();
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
