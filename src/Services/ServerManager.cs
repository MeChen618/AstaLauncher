using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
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
        private string _lastMongoHost = "127.0.0.1";
        private int _lastMongoPort = 27017;
        private bool _isStarting;
        private bool _shutdownRequested;
        private CancellationTokenSource _startupCts;
        private readonly ManualResetEventSlim _startupFinishedEvent = new ManualResetEventSlim(true);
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

        public bool IsStarting
        {
            get
            {
                lock (_sync)
                {
                    return _isStarting;
                }
            }
        }

        public bool IsShuttingDown
        {
            get
            {
                lock (_sync)
                {
                    return _shutdownRequested;
                }
            }
        }

        public bool HasManagedMongoProcess
        {
            get
            {
                lock (_sync)
                {
                    try
                    {
                        return _mongoProcess != null && !_mongoProcess.HasExited;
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
                string mongoHost;
                int mongoPort;
                lock (_sync)
                {
                    mongoHost = _lastMongoHost;
                    mongoPort = _lastMongoPort;
                }

                if (IsTcpPortOpen(mongoHost, mongoPort, 150))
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
            CancellationTokenSource cts;
            bool alreadyRunning;
            string earlyError;
            if (!TryBeginStartup(config, out cts, out alreadyRunning, out earlyError))
            {
                return Task.FromResult(Tuple.Create(alreadyRunning, earlyError));
            }

            return Task.Run(() =>
            {
                try
                {
                    string err;
                    bool ok = StartServerCore(config, cts.Token, out err);
                    return Tuple.Create(ok, err);
                }
                finally
                {
                    EndStartup();
                }
            });
        }

        public bool StartServer(LauncherConfig config, out string errorMessage)
        {
            CancellationTokenSource cts;
            bool alreadyRunning;
            if (!TryBeginStartup(config, out cts, out alreadyRunning, out errorMessage))
            {
                return alreadyRunning;
            }

            try
            {
                return StartServerCore(config, cts.Token, out errorMessage);
            }
            finally
            {
                EndStartup();
            }
        }

        private bool TryBeginStartup(LauncherConfig config, out CancellationTokenSource cts, out bool alreadyRunning, out string errorMessage)
        {
            cts = null;
            alreadyRunning = false;
            errorMessage = string.Empty;

            if (IsRunning)
            {
                alreadyRunning = true;
                errorMessage = L10n.T("AstaPS 服务端已经在运行中。", "AstaPS server is already running.");
                return false;
            }

            if (config == null)
            {
                errorMessage = L10n.T("配置无效。", "Invalid configuration.");
                return false;
            }

            lock (_sync)
            {
                if (_shutdownRequested)
                {
                    errorMessage = L10n.T("启动器正在关闭，已取消启动 AstaPS 服务端。", "Launcher is closing; AstaPS server startup was cancelled.");
                    return false;
                }
                if (_isStarting)
                {
                    errorMessage = L10n.T("AstaPS 服务端正在启动中，请稍候。", "AstaPS server is already starting, please wait.");
                    return false;
                }
                _isStarting = true;
                cts = new CancellationTokenSource();
                _startupCts = cts;
                _startupFinishedEvent.Reset();
            }
            return true;
        }

        private void EndStartup()
        {
            CancellationTokenSource ctsToDispose;
            lock (_sync)
            {
                _isStarting = false;
                ctsToDispose = _startupCts;
                _startupCts = null;
                _startupFinishedEvent.Set();
            }
            if (ctsToDispose != null)
            {
                try { ctsToDispose.Dispose(); } catch { }
            }
        }

        private bool StartServerCore(LauncherConfig config, CancellationToken startupToken, out string errorMessage)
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
            if (!EnsureMongoReadyBeforeServerStart(config, startupToken, out mongoError))
            {
                errorMessage = mongoError;
                return false;
            }

            if (startupToken.IsCancellationRequested || IsShuttingDown)
            {
                errorMessage = L10n.T("已取消启动 AstaPS 服务端。", "AstaPS server startup was cancelled.");
                AppendLog("[系统] " + errorMessage, false);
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

                bool cancelledAfterStart;
                lock (_sync)
                {
                    cancelledAfterStart = startupToken.IsCancellationRequested || _shutdownRequested;
                    if (!cancelledAfterStart)
                        _serverProcess = proc;
                }

                if (cancelledAfterStart)
                {
                    try
                    {
                        if (!proc.HasExited)
                        {
                            KillProcessTree(proc.Id);
                            try { proc.Kill(); } catch { }
                        }
                    }
                    catch { }
                    errorMessage = L10n.T("已取消启动 AstaPS 服务端。", "AstaPS server startup was cancelled.");
                    AppendLog("[系统] " + errorMessage, false);
                    return false;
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

        public void MarkClosing()
        {
            lock (_sync)
            {
                _shutdownRequested = true;
            }
        }

        public Task CancelStartupAndStopAsync(bool alsoStopManagedMongo)
        {
            MarkClosing();
            return StopServerAsync(alsoStopManagedMongo);
        }

        public Task StopServerAsync(bool alsoStopManagedMongo)
        {
            return Task.Run(() =>
            {
                lock (_sync)
                {
                    if (_startupCts != null)
                    {
                        try { _startupCts.Cancel(); } catch { }
                    }
                }
                try { _startupFinishedEvent.Wait(4000); } catch { }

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
                    string mongoHost;
                    int mongoPort;
                    lock (_sync)
                    {
                        mProc = _mongoProcess;
                        _mongoProcess = null;
                        mongoHost = _lastMongoHost;
                        mongoPort = _lastMongoPort;
                    }
                    if (mProc != null)
                    {
                        try
                        {
                            if (!mProc.HasExited)
                            {
                                TrySendMongoShutdownCommand(mongoHost, mongoPort);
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

        private bool EnsureMongoReadyBeforeServerStart(LauncherConfig config, CancellationToken startupToken, out string mongoError)
        {
            mongoError = string.Empty;
            string appBaseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configuredExe = (config.MongoExePath ?? string.Empty).Trim();
            string exeHint = !string.IsNullOrEmpty(configuredExe) && File.Exists(configuredExe)
                ? configuredExe
                : ServerEnvDeployService.ResolveMongoExecutable(config, appBaseDir);

            string mongoHost;
            int mongoPort;
            ResolveMongoEndpoint(config.MongoArgs, exeHint, appBaseDir, out mongoHost, out mongoPort);
            string mongoEndpoint = FormatHostPort(mongoHost, mongoPort);
            lock (_sync)
            {
                _lastMongoHost = mongoHost;
                _lastMongoPort = mongoPort;
            }

            if (startupToken.IsCancellationRequested || IsShuttingDown)
            {
                mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                return false;
            }

            if (IsTcpPortOpen(mongoHost, mongoPort, 200))
            {
                AppendLog(string.Format("[系统] 检测到 MongoDB 已在 {0} 运行。", mongoEndpoint), false);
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
                AppendLog(string.Format("[系统] 正在等待已拉起的 MongoDB 进程监听 {0}...", mongoEndpoint), false);
                for (int i = 0; i < 40; i++)
                {
                    if (startupToken.IsCancellationRequested || IsShuttingDown)
                    {
                        mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                        return false;
                    }
                    if (IsTcpPortOpen(mongoHost, mongoPort, 200))
                    {
                        AppendLog(string.Format("[系统] MongoDB 数据库已就绪 ({0})。", mongoEndpoint), false);
                        return true;
                    }
                    try { if (existingManaged.HasExited) break; } catch { break; }
                    if (startupToken.WaitHandle.WaitOne(250))
                    {
                        mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                        return false;
                    }
                }
            }

            string mongoExe = null;

            if (config.EnableMongoAutoStart)
            {
                if (!string.IsNullOrEmpty(configuredExe) && File.Exists(configuredExe))
                {
                    mongoExe = configuredExe;
                }
                else
                {
                    string detected = !string.IsNullOrEmpty(exeHint) && File.Exists(exeHint)
                        ? exeHint
                        : ServerEnvDeployService.ResolveMongoExecutable(config, appBaseDir);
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
                string detected = !string.IsNullOrEmpty(exeHint) && File.Exists(exeHint)
                    ? exeHint
                    : ServerEnvDeployService.ResolveMongoExecutable(config, appBaseDir);
                if (!string.IsNullOrEmpty(detected))
                {
                    mongoExe = detected;
                    config.MongoExePath = detected;
                    config.EnableMongoAutoStart = true;
                    AppendLog(string.Format("[系统] 检测到 {0} 未运行，自动启用并拉起 MongoDB: {1}", mongoEndpoint, detected), false);
                }
                else
                {
                    AppendLog(string.Format("[警告] {0} 当前未监听且未检测到本机 MongoDB。如连接本地数据库将会超时，请先在「部署中心」一键安装便携版 MongoDB。", mongoEndpoint), true);
                    return true;
                }
            }
            else
            {
                AppendLog(string.Format("[警告] {0} 当前未监听（MongoDB 自动拉起已关闭）。如连接本地数据库将会超时，请在设置中开启自动拉起或手动启动 MongoDB 服务。", mongoEndpoint), true);
                return true;
            }

            string effectiveArgs = BuildEffectiveMongoArgs(config.MongoArgs, appBaseDir);
            if (string.IsNullOrWhiteSpace(config.MongoArgs))
                config.MongoArgs = effectiveArgs;

            ResolveMongoEndpoint(effectiveArgs, mongoExe, appBaseDir, out mongoHost, out mongoPort);
            mongoEndpoint = FormatHostPort(mongoHost, mongoPort);
            lock (_sync)
            {
                _lastMongoHost = mongoHost;
                _lastMongoPort = mongoPort;
            }

            if (startupToken.IsCancellationRequested || IsShuttingDown)
            {
                mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                return false;
            }

            if (IsTcpPortOpen(mongoHost, mongoPort, 200))
            {
                AppendLog(string.Format("[系统] 检测到 MongoDB 已在 {0} 运行。", mongoEndpoint), false);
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

                if (startupToken.IsCancellationRequested || IsShuttingDown)
                {
                    mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                    return false;
                }

                AppendLog(string.Format("[系统] 正在拉起 MongoDB: \"{0}\" {1}", mongoExe, effectiveArgs), false);
                mongoProc.Start();
                mongoProc.BeginOutputReadLine();
                mongoProc.BeginErrorReadLine();

                bool cancelled = false;
                lock (_sync)
                {
                    if (startupToken.IsCancellationRequested || _shutdownRequested)
                    {
                        cancelled = true;
                    }
                    else
                    {
                        _mongoProcess = mongoProc;
                    }
                }

                bool ready = false;
                if (!cancelled)
                {
                    for (int i = 0; i < 80; i++)
                    {
                        if (startupToken.IsCancellationRequested || IsShuttingDown)
                        {
                            cancelled = true;
                            break;
                        }
                        if (IsTcpPortOpen(mongoHost, mongoPort, 200))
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
                        if (startupToken.WaitHandle.WaitOne(250))
                        {
                            cancelled = true;
                            break;
                        }
                    }
                }

                if (!cancelled && (startupToken.IsCancellationRequested || IsShuttingDown))
                {
                    cancelled = true;
                    ready = false;
                }

                startupFinished = true;

                if (ready && !cancelled)
                {
                    AppendLog(string.Format("[系统] MongoDB 数据库已就绪 ({0})。", mongoEndpoint), false);
                    return true;
                }

                if (cancelled)
                {
                    try
                    {
                        if (!mongoProc.HasExited)
                        {
                            if (IsTcpPortOpen(mongoHost, mongoPort, 150))
                            {
                                TrySendMongoShutdownCommand(mongoHost, mongoPort);
                                if (!mongoProc.WaitForExit(1500))
                                    mongoProc.Kill();
                            }
                            else
                            {
                                mongoProc.Kill();
                            }
                        }
                    }
                    catch { }

                    lock (_sync)
                    {
                        if (_mongoProcess == mongoProc)
                            _mongoProcess = null;
                    }

                    mongoError = L10n.T("已取消启动 MongoDB 与服务端。", "MongoDB and server startup was cancelled.");
                    AppendLog("[系统] " + mongoError, false);
                    return false;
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

                mongoError = FormatMongoStartupFailure(exited, exitCode, snapshot, mongoHost, mongoPort);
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

        public static string FormatHostPort(string host, int port)
        {
            string h = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
            if (h.IndexOf(':') >= 0 && !h.StartsWith("["))
                return string.Format("[{0}]:{1}", h, port);
            return string.Format("{0}:{1}", h, port);
        }

        public static int ParseMongoPortFromArgs(string args)
        {
            return ParseMongoPortFromArgs(args, null, null);
        }

        public static int ParseMongoPortFromArgs(string args, string mongoExePath, string appBaseDir)
        {
            string host;
            int port;
            ResolveMongoEndpoint(args, mongoExePath, appBaseDir, out host, out port);
            return port;
        }

        public static void ResolveMongoEndpoint(string args, string mongoExePath, string appBaseDir, out string host, out int port)
        {
            host = "127.0.0.1";
            port = 27017;
            if (string.IsNullOrWhiteSpace(args)) return;

            try
            {
                List<string> tokens = SplitCommandLineArgs(args);

                int cliPort = 0;
                bool hasCliPort = false;
                string cliBindIp = null;
                bool cliBindIpAll = false;
                string configFileArg = null;

                for (int i = 0; i < tokens.Count; i++)
                {
                    string tok = tokens[i];
                    string val;
                    if (TryMatchCliOption(tokens, ref i, "--port", true, out val))
                    {
                        int parsed;
                        if (TryParseValidPort(val, out parsed))
                        {
                            cliPort = parsed;
                            hasCliPort = true;
                        }
                    }
                    else if (TryMatchCliOption(tokens, ref i, "--bind_ip", true, out val))
                    {
                        cliBindIp = val;
                        cliBindIpAll = false;
                    }
                    else if (string.Equals(tok, "--bind_ip_all", StringComparison.OrdinalIgnoreCase))
                    {
                        cliBindIpAll = true;
                        cliBindIp = null;
                    }
                    else if (TryMatchCliOption(tokens, ref i, "--config", true, out val) ||
                             TryMatchCliOption(tokens, ref i, "-f", false, out val))
                    {
                        if (!string.IsNullOrWhiteSpace(val))
                            configFileArg = val.Trim();
                    }
                }

                int cfgPort = 0;
                bool hasCfgPort = false;
                string cfgBindIp = null;
                bool cfgBindIpAll = false;

                if (!string.IsNullOrWhiteSpace(configFileArg))
                {
                    string resolvedCfg = ResolveMongoConfigFilePath(configFileArg, mongoExePath, appBaseDir);
                    if (!string.IsNullOrEmpty(resolvedCfg) && File.Exists(resolvedCfg))
                    {
                        TryParseMongoConfigFile(resolvedCfg, out hasCfgPort, out cfgPort, out cfgBindIp, out cfgBindIpAll);
                    }
                }

                if (hasCliPort)
                    port = cliPort;
                else if (hasCfgPort)
                    port = cfgPort;

                if (cliBindIpAll)
                    host = "127.0.0.1";
                else if (!string.IsNullOrWhiteSpace(cliBindIp))
                    host = ResolveProbeHost(cliBindIp, false);
                else if (cfgBindIpAll)
                    host = "127.0.0.1";
                else if (!string.IsNullOrWhiteSpace(cfgBindIp))
                    host = ResolveProbeHost(cfgBindIp, false);
            }
            catch { }
        }

        private static List<string> SplitCommandLineArgs(string args)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(args)) return result;

            StringBuilder current = new StringBuilder();
            char quoteChar = '\0';
            bool hasToken = false;

            for (int i = 0; i < args.Length; i++)
            {
                char c = args[i];
                if (quoteChar != '\0')
                {
                    if (c == quoteChar)
                    {
                        quoteChar = '\0';
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else if (c == '"' || c == '\'')
                {
                    quoteChar = c;
                    hasToken = true;
                }
                else if (char.IsWhiteSpace(c))
                {
                    if (hasToken)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                        hasToken = false;
                    }
                }
                else
                {
                    current.Append(c);
                    hasToken = true;
                }
            }

            if (hasToken)
                result.Add(current.ToString());

            return result;
        }

        private static bool TryMatchCliOption(List<string> tokens, ref int index, string optionName, bool ignoreCase, out string value)
        {
            value = null;
            string tok = tokens[index];
            StringComparison cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            if (string.Equals(tok, optionName, cmp))
            {
                if (index + 1 < tokens.Count)
                {
                    index++;
                    value = tokens[index];
                    return true;
                }
                return false;
            }

            string prefix = optionName + "=";
            if (tok.StartsWith(prefix, cmp))
            {
                value = tok.Substring(prefix.Length);
                return true;
            }

            return false;
        }

        private static string ResolveMongoConfigFilePath(string rawPath, string mongoExePath, string appBaseDir)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return null;
            string cleaned = rawPath.Trim().Trim('"', '\'');
            if (string.IsNullOrWhiteSpace(cleaned)) return null;

            try
            {
                if (Path.IsPathRooted(cleaned))
                    return cleaned;

                if (!string.IsNullOrWhiteSpace(mongoExePath))
                {
                    string exeDir = Path.GetDirectoryName(mongoExePath);
                    if (!string.IsNullOrWhiteSpace(exeDir))
                    {
                        string fromExeDir = Path.Combine(exeDir, cleaned);
                        if (File.Exists(fromExeDir))
                            return fromExeDir;
                    }
                }

                string baseDir = string.IsNullOrWhiteSpace(appBaseDir) ? AppDomain.CurrentDomain.BaseDirectory : appBaseDir;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    string fromBase = Path.Combine(baseDir, cleaned);
                    if (File.Exists(fromBase))
                        return fromBase;
                }

                if (File.Exists(cleaned))
                    return Path.GetFullPath(cleaned);
            }
            catch { }
            return null;
        }

        private static void TryParseMongoConfigFile(string configPath, out bool hasPort, out int port, out string bindIp, out bool bindIpAll)
        {
            hasPort = false;
            port = 27017;
            bindIp = null;
            bindIpAll = false;

            string[] lines = File.ReadAllLines(configPath, Encoding.UTF8);
            bool inNetSection = false;
            int netSectionIndent = -1;
            int netChildIndent = -1;
            bool inBindIpSeq = false;
            int bindIpKeyIndent = -1;
            List<string> seqBindIps = new List<string>();

            for (int li = 0; li < lines.Length; li++)
            {
                string line = StripConfigComment(lines[li]);
                if (string.IsNullOrWhiteSpace(line)) continue;

                int indent = CountConfigIndent(line);
                string trimmed = line.Trim();

                if (inBindIpSeq)
                {
                    if (indent >= bindIpKeyIndent && trimmed.StartsWith("-"))
                    {
                        string item = UnquoteConfigScalar(trimmed.Substring(1).Trim());
                        if (!string.IsNullOrWhiteSpace(item))
                            seqBindIps.Add(item);
                        continue;
                    }
                    inBindIpSeq = false;
                }

                if (inNetSection && indent <= netSectionIndent)
                {
                    inNetSection = false;
                    netChildIndent = -1;
                }

                // Legacy MongoDB INI format: key = value at top level
                int eqIdx = trimmed.IndexOf('=');
                int colonIdx = trimmed.IndexOf(':');
                if (indent == 0 && eqIdx > 0 && (colonIdx < 0 || eqIdx < colonIdx))
                {
                    inNetSection = false;
                    netChildIndent = -1;
                    string iniKey = trimmed.Substring(0, eqIdx).Trim();
                    string iniVal = UnquoteConfigScalar(trimmed.Substring(eqIdx + 1).Trim());
                    if (string.Equals(iniKey, "port", StringComparison.OrdinalIgnoreCase))
                    {
                        int parsed;
                        if (TryParseValidPort(iniVal, out parsed))
                        {
                            port = parsed;
                            hasPort = true;
                        }
                    }
                    else if (string.Equals(iniKey, "bind_ip", StringComparison.OrdinalIgnoreCase))
                    {
                        bindIp = iniVal;
                    }
                    else if (string.Equals(iniKey, "bind_ip_all", StringComparison.OrdinalIgnoreCase))
                    {
                        bindIpAll = ParseYamlBool(iniVal);
                    }
                    continue;
                }

                if (colonIdx <= 0) continue;

                string key = trimmed.Substring(0, colonIdx).Trim();
                string val = trimmed.Substring(colonIdx + 1).Trim();

                if (indent == 0)
                {
                    if (string.Equals(key, "net", StringComparison.OrdinalIgnoreCase))
                    {
                        if (val.StartsWith("{") && val.EndsWith("}"))
                        {
                            ParseInlineNetFlowMap(val.Substring(1, val.Length - 2), ref hasPort, ref port, ref bindIp, ref bindIpAll);
                        }
                        else if (string.IsNullOrEmpty(val))
                        {
                            inNetSection = true;
                            netSectionIndent = indent;
                            netChildIndent = -1;
                        }
                    }
                    else if (string.Equals(key, "net.port", StringComparison.OrdinalIgnoreCase))
                    {
                        int parsed;
                        if (TryParseValidPort(UnquoteConfigScalar(val), out parsed))
                        {
                            port = parsed;
                            hasPort = true;
                        }
                    }
                    else if (string.Equals(key, "net.bindIp", StringComparison.OrdinalIgnoreCase))
                    {
                        bindIp = NormalizeBindIpValue(val);
                    }
                    else if (string.Equals(key, "net.bindIpAll", StringComparison.OrdinalIgnoreCase))
                    {
                        bindIpAll = ParseYamlBool(UnquoteConfigScalar(val));
                    }
                }
                else if (inNetSection && indent > netSectionIndent)
                {
                    if (netChildIndent < 0)
                        netChildIndent = indent;

                    if (indent == netChildIndent)
                    {
                        if (string.Equals(key, "port", StringComparison.OrdinalIgnoreCase))
                        {
                            int parsed;
                            if (TryParseValidPort(UnquoteConfigScalar(val), out parsed))
                            {
                                port = parsed;
                                hasPort = true;
                            }
                        }
                        else if (string.Equals(key, "bindIp", StringComparison.OrdinalIgnoreCase))
                        {
                            if (string.IsNullOrEmpty(val))
                            {
                                inBindIpSeq = true;
                                bindIpKeyIndent = indent;
                            }
                            else
                            {
                                bindIp = NormalizeBindIpValue(val);
                            }
                        }
                        else if (string.Equals(key, "bindIpAll", StringComparison.OrdinalIgnoreCase))
                        {
                            bindIpAll = ParseYamlBool(UnquoteConfigScalar(val));
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(bindIp) && seqBindIps.Count > 0)
                bindIp = string.Join(",", seqBindIps.ToArray());
        }

        private static void ParseInlineNetFlowMap(string inner, ref bool hasPort, ref int port, ref string bindIp, ref bool bindIpAll)
        {
            List<string> entries = SplitRespectingQuotes(inner, ',');
            for (int i = 0; i < entries.Count; i++)
            {
                string entry = entries[i].Trim();
                int colonIdx = entry.IndexOf(':');
                if (colonIdx <= 0) continue;
                string key = entry.Substring(0, colonIdx).Trim();
                string val = entry.Substring(colonIdx + 1).Trim();
                if (string.Equals(key, "port", StringComparison.OrdinalIgnoreCase))
                {
                    int parsed;
                    if (TryParseValidPort(UnquoteConfigScalar(val), out parsed))
                    {
                        port = parsed;
                        hasPort = true;
                    }
                }
                else if (string.Equals(key, "bindIp", StringComparison.OrdinalIgnoreCase))
                {
                    bindIp = NormalizeBindIpValue(val);
                }
                else if (string.Equals(key, "bindIpAll", StringComparison.OrdinalIgnoreCase))
                {
                    bindIpAll = ParseYamlBool(UnquoteConfigScalar(val));
                }
            }
        }

        private static string StripConfigComment(string line)
        {
            if (string.IsNullOrEmpty(line)) return string.Empty;
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0')
                {
                    if (c == quote) quote = '\0';
                }
                else if (c == '"' || c == '\'')
                {
                    quote = c;
                }
                else if (c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
                {
                    return line.Substring(0, i);
                }
            }
            return line;
        }

        private static int CountConfigIndent(string line)
        {
            int count = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == ' ') count++;
                else if (line[i] == '\t') count += 4;
                else break;
            }
            return count;
        }

        private static string UnquoteConfigScalar(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return string.Empty;
            string s = val.Trim();
            if (s.Length >= 2 && ((s[0] == '"' && s[s.Length - 1] == '"') || (s[0] == '\'' && s[s.Length - 1] == '\'')))
                return s.Substring(1, s.Length - 2).Trim();
            return s;
        }

        private static string NormalizeBindIpValue(string rawVal)
        {
            string s = (rawVal ?? string.Empty).Trim();
            if (s.StartsWith("[") && s.EndsWith("]"))
            {
                List<string> parts = SplitRespectingQuotes(s.Substring(1, s.Length - 2), ',');
                List<string> cleaned = new List<string>();
                for (int i = 0; i < parts.Count; i++)
                {
                    string item = UnquoteConfigScalar(parts[i]);
                    if (!string.IsNullOrWhiteSpace(item))
                        cleaned.Add(item);
                }
                return string.Join(",", cleaned.ToArray());
            }
            return UnquoteConfigScalar(s);
        }

        private static List<string> SplitRespectingQuotes(string input, char separator)
        {
            List<string> parts = new List<string>();
            if (string.IsNullOrEmpty(input)) return parts;

            StringBuilder cur = new StringBuilder();
            char quote = '\0';
            int bracketDepth = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (quote != '\0')
                {
                    if (c == quote) quote = '\0';
                    cur.Append(c);
                }
                else if (c == '"' || c == '\'')
                {
                    quote = c;
                    cur.Append(c);
                }
                else if (c == '[' || c == '{')
                {
                    bracketDepth++;
                    cur.Append(c);
                }
                else if (c == ']' || c == '}')
                {
                    if (bracketDepth > 0) bracketDepth--;
                    cur.Append(c);
                }
                else if (c == separator && bracketDepth == 0)
                {
                    parts.Add(cur.ToString());
                    cur.Length = 0;
                }
                else
                {
                    cur.Append(c);
                }
            }
            parts.Add(cur.ToString());
            return parts;
        }

        private static bool ParseYamlBool(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return false;
            string s = val.Trim();
            return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "1", StringComparison.Ordinal) ||
                   string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseValidPort(string raw, out int port)
        {
            port = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            int parsed;
            if (int.TryParse(raw.Trim(), out parsed) && parsed >= 1 && parsed <= 65535)
            {
                port = parsed;
                return true;
            }
            return false;
        }

        private static string ResolveProbeHost(string bindIp, bool bindIpAll)
        {
            if (bindIpAll || string.IsNullOrWhiteSpace(bindIp))
                return "127.0.0.1";

            bool hasIpv6Loopback = false;
            string firstOther = null;
            List<string> tokens = SplitRespectingQuotes(bindIp, ',');
            for (int i = 0; i < tokens.Count; i++)
            {
                string tok = UnquoteConfigScalar(tokens[i]);
                if (string.IsNullOrWhiteSpace(tok)) continue;
                if (tok.StartsWith("/") || tok.EndsWith(".sock", StringComparison.OrdinalIgnoreCase)) continue;
                if (tok.StartsWith("[") && tok.EndsWith("]"))
                    tok = tok.Substring(1, tok.Length - 2).Trim();
                if (string.IsNullOrWhiteSpace(tok)) continue;

                if (string.Equals(tok, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tok, "localhost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tok, "0.0.0.0", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tok, "*", StringComparison.Ordinal))
                {
                    return "127.0.0.1";
                }
                if (string.Equals(tok, "::1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tok, "::", StringComparison.OrdinalIgnoreCase))
                {
                    hasIpv6Loopback = true;
                    continue;
                }
                if (firstOther == null)
                    firstOther = tok;
            }

            if (hasIpv6Loopback) return "::1";
            if (!string.IsNullOrEmpty(firstOther)) return firstOther;
            return "127.0.0.1";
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

        private static string FormatMongoStartupFailure(bool exited, int exitCode, List<string> recentLines, string mongoHost, int mongoPort)
        {
            string endpoint = FormatHostPort(mongoHost, mongoPort);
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
                else if (exitCode == unchecked((int)0xC0000139))
                {
                    reason = L10n.T(
                        "MongoDB 进程因系统/运行库入口点不兼容退出 (退出码 0xC0000139)：当前 MongoDB 版本可能高于系统支持范围，请在「部署中心」重新安装便携版 MongoDB 7.0 LTS，并确认已安装 Microsoft Visual C++ 2015-2022 Redistributable (x64)。",
                        "MongoDB exited due to an incompatible OS/runtime entry point (0xC0000139): your MongoDB version may be too new for this Windows version. Please reinstall portable MongoDB 7.0 LTS in Deploy Center and ensure Microsoft Visual C++ 2015-2022 Redistributable (x64) is installed.");
                }
                else if (exitCode == 48)
                {
                    reason = L10n.Tf(
                        "MongoDB 启动失败 (退出码 48)：端点 {0} 可能被其他程序占用，或监听地址无效。",
                        "MongoDB failed to start (exit code 48): endpoint {0} may already be in use or bind address is invalid.",
                        endpoint);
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
                        "MongoDB 进程已异常退出 (退出码: {0})，未能监听 {1}。",
                        "MongoDB process exited unexpectedly (exit code: {0}) before listening on {1}.",
                        exitCode, endpoint);
                }
            }
            else
            {
                reason = L10n.Tf(
                    "等待 MongoDB 监听 {0} 超时（20 秒），已取消启动 AstaPS 服务端。",
                    "Timed out after 20s waiting for MongoDB to listen on {0}; AstaPS startup aborted.",
                    endpoint);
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
                IPAddress ip = null;
                bool parsedIp = !string.IsNullOrWhiteSpace(host) && IPAddress.TryParse(host, out ip);
                using (TcpClient client = parsedIp ? new TcpClient(ip.AddressFamily) : new TcpClient())
                {
                    IAsyncResult ar = parsedIp
                        ? client.BeginConnect(ip, port, null, null)
                        : client.BeginConnect(host, port, null, null);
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

        public static bool IsTcpPortOpen(string host, int port, int timeoutMs)
        {
            try
            {
                IPAddress ip = null;
                bool parsedIp = !string.IsNullOrWhiteSpace(host) && IPAddress.TryParse(host, out ip);
                using (TcpClient client = parsedIp ? new TcpClient(ip.AddressFamily) : new TcpClient())
                {
                    IAsyncResult ar = parsedIp
                        ? client.BeginConnect(ip, port, null, null)
                        : client.BeginConnect(host, port, null, null);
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
