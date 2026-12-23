using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstaPSLauncher.Models;

namespace AstaPSLauncher.Services
{
    public class PatchOperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public int AffectedCount { get; set; }
        public List<string> Details { get; set; }

        public PatchOperationResult()
        {
            Details = new List<string>();
        }
    }

    public class PatchBackupEngine
    {
        public const string BuiltInAstrolabeResourceName = "AstaLauncher.Embedded.Astrolabe.dll";
        public const string BuiltInAstrolabeOsResourceName = "AstaLauncher.Embedded.Astrolabe_OS.dll";
        public const string BuiltInAccountPlatMarker = "[内置国服登录适配] AccountPlatNative.dll";

        private const string OfficialPassportOrigin = "https://passport-api.mihoyo.com";
        private const string LocalPassportOrigin    = "http://astaps730@127.0.0.1:8088"; // exact 31 bytes, strict IPv4 127.0.0.1 + NO_PROXY=* bypass!
        private const string OfficialPassportRsaSpki =
            "MIGfMA0GCSqGSIb3DQEBAQUAA4GNADCBiQKBgQDDvekdPMHN3AYhm/vktJT+YJr7cI5DcsNKqdsx5DZX0gDuWFuIjzdwButrIYPNmRJ1G8ybDIF7oDW2eEpm5sMbL9zs9ExXCdvqrn51qELbqj0XxtMTIpaCHFSI50PfPpTFV9Xt/hmyVwokoOXFlAEgCn+QCgGs52bFoYMtyi+xEQIDAQAB";
        private const string LocalPassportRsaSpki =
            "MIGfMA0GCSqGSIb3DQEBAQUAA4GNADCBiQKBgQCER6CcohKANqzlVO5EFSWLEH5u+Y+9cpreRU7bZQRmM8YxQUuYiXcOEf52xmjuomf8Z8kJSQ/UUDQwnkGPw9fwhq0skogn10wI12cCWRdOUyDzpBACEdk3ze8/izCPkgtysY0qXdgBnj1+/OjueF65O3T/jR/QeQd01rV1QcQIGwIDAQAB";

        private readonly string _backupRootDir;
        private readonly string _officialBackupDir;
        private readonly string _sessionFilePath;
        private readonly object _lockObj = new object();

        public event Action<int, string> ProgressChanged;

        public string BackupRootDir
        {
            get { return _backupRootDir; }
        }

        public string SessionFilePath
        {
            get { return _sessionFilePath; }
        }

        public PatchBackupEngine(string appBaseDir)
        {
            _backupRootDir = Path.Combine(appBaseDir, "backups");
            _officialBackupDir = Path.Combine(_backupRootDir, "official");
            _sessionFilePath = Path.Combine(_backupRootDir, "active_session.json");
        }

        public static string GetBuiltInResourceName(bool isOsClient)
        {
            return isOsClient ? BuiltInAstrolabeOsResourceName : BuiltInAstrolabeResourceName;
        }

        public static bool HasBuiltInAstrolabeResource()
        {
            return HasBuiltInAstrolabeResource(false);
        }

        public static bool HasBuiltInAstrolabeResource(bool isOsClient)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetBuiltInResourceName(isOsClient)))
            {
                return s != null && s.Length > 0;
            }
        }

        public static long GetBuiltInAstrolabeSize()
        {
            return GetBuiltInAstrolabeSize(false);
        }

        public static long GetBuiltInAstrolabeSize(bool isOsClient)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetBuiltInResourceName(isOsClient)))
            {
                return s != null ? s.Length : 0L;
            }
        }

        public static byte[] ReadBuiltInAstrolabeBytes()
        {
            return ReadBuiltInAstrolabeBytes(false);
        }

        public static byte[] ReadBuiltInAstrolabeBytes(bool isOsClient)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetBuiltInResourceName(isOsClient)))
            {
                if (s == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        public PatchSession GetActiveSession()
        {
            if (!File.Exists(_sessionFilePath))
                return null;
            PatchSession session = JsonHelper.LoadFromFile<PatchSession>(_sessionFilePath);
            if (session != null && session.IsActive && session.Files != null && session.Files.Count > 0)
                return session;
            return null;
        }

        public bool HasPendingRestore()
        {
            return GetActiveSession() != null;
        }

        public List<PatchPlanItem> BuildPatchPlan(LauncherConfig config)
        {
            Dictionary<string, PatchPlanItem> planMap = new Dictionary<string, PatchPlanItem>(StringComparer.OrdinalIgnoreCase);
            if (config == null || !config.HasValidClient())
                return new List<PatchPlanItem>();

            string clientDir = Path.GetFullPath(config.ClientDirectory);
            string mode = string.IsNullOrWhiteSpace(config.PatchMode) ? "Both" : config.PatchMode;

            // 0. Built-in embedded Astrolabe.dll patch (auto-selects CN 7.3.0 vs OS 7.3.0 inside AstaLauncher.exe!)
            bool isOsClient = config.IsGlobalClient();
            if (config.EnableBuiltInAstrolabePatch && HasBuiltInAstrolabeResource(isOsClient))
            {
                string relPath = config.GetBuiltInAstrolabeRelativePath();
                string targetPath = Path.GetFullPath(Path.Combine(clientDir, relPath));
                if (IsPathUnderRoot(targetPath, clientDir))
                {
                    PatchPlanItem builtInItem = new PatchPlanItem();
                    builtInItem.RelativePath = relPath;
                    builtInItem.SourcePath = isOsClient
                        ? "[Built-in OS 7.3.0] Astrolabe.dll"
                        : "[Built-in CN 7.3.0] Astrolabe.dll";
                    builtInItem.IsBuiltInResource = true;
                    builtInItem.TargetPath = targetPath;
                    builtInItem.TargetExistsCurrently = File.Exists(targetPath);
                    builtInItem.SourceSize = GetBuiltInAstrolabeSize(isOsClient);
                    planMap[relPath] = builtInItem;
                }

                // 0b. CN 7.3.0 AccountPlatNative.dll in-place redirect & RSA key patch (CN client only)
                if (!isOsClient)
                {
                    string pluginDirRel = Path.GetDirectoryName(relPath);
                    string accountPlatRel = string.IsNullOrEmpty(pluginDirRel)
                        ? "AccountPlatNative.dll"
                        : Path.Combine(pluginDirRel, "AccountPlatNative.dll");
                    string accountPlatTarget = Path.GetFullPath(Path.Combine(clientDir, accountPlatRel));
                    if (IsPathUnderRoot(accountPlatTarget, clientDir) && File.Exists(accountPlatTarget))
                    {
                        FileInfo apInfo = new FileInfo(accountPlatTarget);
                        PatchPlanItem apItem = new PatchPlanItem();
                        apItem.RelativePath = accountPlatRel;
                        apItem.SourcePath = BuiltInAccountPlatMarker;
                        apItem.IsBuiltInResource = false;
                        apItem.TargetPath = accountPlatTarget;
                        apItem.TargetExistsCurrently = true;
                        apItem.SourceSize = apInfo.Length;
                        planMap[accountPlatRel] = apItem;
                    }
                }
            }

            // 1. Optional external directory mirror mode (can override or supplement built-in patch)
            if ((string.Equals(mode, "Directory", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(mode, "Both", StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(config.PatchDirectory) &&
                Directory.Exists(config.PatchDirectory))
            {
                string patchRoot = Path.GetFullPath(config.PatchDirectory);
                string[] files = Directory.GetFiles(patchRoot, "*", SearchOption.AllDirectories);
                foreach (string srcFile in files)
                {
                    string fileName = Path.GetFileName(srcFile);
                    if (string.Equals(fileName, "README.txt", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fileName, "使用说明.txt", StringComparison.OrdinalIgnoreCase) ||
                        fileName.StartsWith("."))
                    {
                        continue;
                    }

                    string relPath = MakeRelativePath(patchRoot, srcFile);
                    string targetPath = Path.GetFullPath(Path.Combine(clientDir, relPath));
                    if (!IsPathUnderRoot(targetPath, clientDir))
                        continue;

                    FileInfo fi = new FileInfo(srcFile);
                    PatchPlanItem item = new PatchPlanItem();
                    item.RelativePath = relPath;
                    item.SourcePath = srcFile;
                    item.IsBuiltInResource = false;
                    item.TargetPath = targetPath;
                    item.TargetExistsCurrently = File.Exists(targetPath);
                    item.SourceSize = fi.Length;
                    planMap[relPath] = item;
                }
            }

            // 2. Explicit custom file mappings
            if ((string.Equals(mode, "Mappings", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(mode, "Both", StringComparison.OrdinalIgnoreCase)) &&
                config.FileMappings != null)
            {
                foreach (PatchFileMapping mapping in config.FileMappings)
                {
                    if (mapping == null || !mapping.Enabled)
                        continue;
                    if (string.IsNullOrWhiteSpace(mapping.SourceFile) || !File.Exists(mapping.SourceFile))
                        continue;

                    string relPath = string.IsNullOrWhiteSpace(mapping.TargetRelativePath)
                        ? Path.GetFileName(mapping.SourceFile)
                        : mapping.TargetRelativePath.Trim().TrimStart('\\', '/');

                    string targetPath = Path.GetFullPath(Path.Combine(clientDir, relPath));
                    if (!IsPathUnderRoot(targetPath, clientDir))
                        continue;

                    FileInfo fi = new FileInfo(mapping.SourceFile);
                    PatchPlanItem item = new PatchPlanItem();
                    item.RelativePath = relPath;
                    item.SourcePath = Path.GetFullPath(mapping.SourceFile);
                    item.IsBuiltInResource = false;
                    item.TargetPath = targetPath;
                    item.TargetExistsCurrently = File.Exists(targetPath);
                    item.SourceSize = fi.Length;
                    planMap[relPath] = item;
                }
            }

            List<PatchPlanItem> result = new List<PatchPlanItem>(planMap.Values);
            result.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public PatchOperationResult ApplyPatchesWithBackup(LauncherConfig config)
        {
            lock (_lockObj)
            {
                PatchOperationResult res = new PatchOperationResult();
                if (config == null || !config.HasValidClient())
                {
                    res.Success = false;
                    res.Message = "未匹配到有效的原神客户端目录。";
                    return res;
                }

                // Safety guard: refuse to overwrite official backup if an unrestored session exists!
                PatchSession existing = GetActiveSession();
                if (existing != null)
                {
                    res.Success = false;
                    res.Message = "检测到上次存在未还原的补丁会话，为保护官服原文件不被覆盖，请先执行官服还原。";
                    return res;
                }

                List<PatchPlanItem> plan = BuildPatchPlan(config);
                if (plan.Count == 0)
                {
                    res.Success = true;
                    res.AffectedCount = 0;
                    res.Message = "未检测到需要替换的补丁文件，将以原版客户端直接启动。";
                    return res;
                }

                Directory.CreateDirectory(_backupRootDir);
                if (Directory.Exists(_officialBackupDir))
                {
                    try { Directory.Delete(_officialBackupDir, true); } catch { }
                }
                Directory.CreateDirectory(_officialBackupDir);

                byte[] builtInBytes = null;
                string builtInHash = string.Empty;

                PatchSession session = new PatchSession();
                session.SessionId = DateTime.Now.ToString("yyyyMMdd_HHmmss_") + Guid.NewGuid().ToString("N").Substring(0, 6);
                session.CreatedAtUtc = DateTime.UtcNow.ToString("o");
                session.ClientDirectory = Path.GetFullPath(config.ClientDirectory);
                session.ClientExePath = Path.GetFullPath(config.GetFullClientExePath());
                session.IsActive = true;

                int totalSteps = plan.Count * 2;
                int currentStep = 0;

                try
                {
                    // Phase 1: Backup all official target files BEFORE touching client directory
                    foreach (PatchPlanItem item in plan)
                    {
                        currentStep++;
                        RaiseProgress((int)(currentStep * 100.0 / totalSteps),
                            string.Format("备份官服文件: {0}", item.RelativePath));

                        PatchedFileRecord rec = new PatchedFileRecord();
                        rec.RelativePath = item.RelativePath;
                        rec.TargetFullPath = item.TargetPath;
                        rec.SourcePatchPath = item.SourcePath;
                        rec.IsBuiltInResource = item.IsBuiltInResource;

                        if (item.IsBuiltInResource)
                        {
                            if (builtInBytes == null)
                            {
                                bool isOsClient = config.IsGlobalClient();
                                builtInBytes = ReadBuiltInAstrolabeBytes(isOsClient);
                                if (builtInBytes == null || builtInBytes.Length == 0)
                                    throw new InvalidOperationException(isOsClient
                                        ? "未能读取启动器内置的 OS 7.3.0 Astrolabe.dll 资源。"
                                        : "未能读取启动器内置的 CN 7.3.0 Astrolabe.dll 资源。");
                                builtInHash = ComputeSha256Bytes(builtInBytes);
                            }
                            rec.PatchSha256 = builtInHash;
                        }
                        else if (string.Equals(item.SourcePath, BuiltInAccountPlatMarker, StringComparison.Ordinal))
                        {
                            rec.PatchSha256 = "accountplat-in-place";
                        }
                        else
                        {
                            rec.PatchSha256 = ComputeSha256(item.SourcePath);
                        }

                        if (File.Exists(item.TargetPath))
                        {
                            string backupPath = Path.Combine(_officialBackupDir, item.RelativePath);
                            string backupSubDir = Path.GetDirectoryName(backupPath);
                            if (!string.IsNullOrEmpty(backupSubDir) && !Directory.Exists(backupSubDir))
                                Directory.CreateDirectory(backupSubDir);

                            File.Copy(item.TargetPath, backupPath, true);
                            FileInfo origInfo = new FileInfo(item.TargetPath);

                            rec.Action = "Replaced";
                            rec.BackupFullPath = backupPath;
                            rec.OriginalSize = origInfo.Length;
                            rec.OriginalSha256 = ComputeSha256(backupPath);
                        }
                        else
                        {
                            rec.Action = "Added";
                            rec.BackupFullPath = string.Empty;
                            rec.OriginalSize = 0;
                            rec.OriginalSha256 = string.Empty;
                        }

                        // Astrolabe.dll proxy/swap patch requires official signed DLL right beside it as Astrolabe_orig.dll!
                        if (string.Equals(Path.GetFileName(rec.TargetFullPath), "Astrolabe.dll", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(rec.Action, "Replaced", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(rec.BackupFullPath))
                        {
                            string pluginDir = Path.GetDirectoryName(rec.TargetFullPath);
                            string origSibling = Path.Combine(pluginDir, "Astrolabe_orig.dll");
                            if (!File.Exists(origSibling))
                            {
                                PatchedFileRecord origRec = new PatchedFileRecord();
                                origRec.RelativePath = MakeRelativePath(session.ClientDirectory, origSibling);
                                origRec.TargetFullPath = origSibling;
                                origRec.SourcePatchPath = rec.BackupFullPath;
                                origRec.IsBuiltInResource = false;
                                origRec.Action = "Added";
                                origRec.OriginalSize = 0;
                                origRec.OriginalSha256 = string.Empty;
                                origRec.PatchSha256 = rec.OriginalSha256;
                                session.Files.Add(origRec);
                            }
                        }

                        session.Files.Add(rec);
                    }

                    // Persist active session manifest BEFORE overwriting any game files (crash-safe)
                    JsonHelper.SaveToFileAtomic(_sessionFilePath, session);

                    totalSteps = plan.Count + session.Files.Count;

                    // Phase 2: Write companion Astrolabe_orig.dll & embedded / external patch files into client directory
                    foreach (PatchedFileRecord rec in session.Files)
                    {
                        currentStep++;
                        RaiseProgress((int)(currentStep * 100.0 / Math.Max(1, totalSteps)),
                            string.Format("写入补丁文件: {0}", rec.RelativePath));

                        string targetDir = Path.GetDirectoryName(rec.TargetFullPath);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                            Directory.CreateDirectory(targetDir);

                        if (rec.IsBuiltInResource)
                        {
                            WriteBytesWithRetry(builtInBytes, rec.TargetFullPath, 5, 300);
                        }
                        else if (string.Equals(rec.SourcePatchPath, BuiltInAccountPlatMarker, StringComparison.Ordinal))
                        {
                            byte[] patchedAp = BuildPatchedAccountPlatBytes(rec.BackupFullPath);
                            WriteBytesWithRetry(patchedAp, rec.TargetFullPath, 5, 300);
                        }
                        else
                        {
                            CopyFileWithRetry(rec.SourcePatchPath, rec.TargetFullPath, 5, 300);
                        }

                        res.Details.Add(string.Format("[{0}] {1}", rec.Action == "Replaced" ? "已备份官服并替换" : "已新增", rec.RelativePath));
                    }

                    RaiseProgress(100, "补丁替换与官服备份完成");
                    res.Success = true;
                    res.AffectedCount = session.Files.Count;
                    res.Message = string.Format("已完成 {0} 个补丁文件的安全备份与替换。", session.Files.Count);
                    return res;
                }
                catch (Exception ex)
                {
                    try { RestoreInternal(session, null); } catch { }
                    res.Success = false;
                    res.Message = string.Format("替换补丁时出错（已自动回滚）：{0}", ex.Message);
                    return res;
                }
            }
        }

        public PatchOperationResult RestoreOfficialFiles()
        {
            lock (_lockObj)
            {
                PatchSession session = GetActiveSession();
                if (session == null)
                {
                    PatchOperationResult emptyRes = new PatchOperationResult();
                    emptyRes.Success = true;
                    emptyRes.AffectedCount = 0;
                    emptyRes.Message = "当前没有待还原的补丁会话，客户端处于官服状态。";
                    return emptyRes;
                }
                return RestoreInternal(session, ProgressChanged);
            }
        }

        private PatchOperationResult RestoreInternal(PatchSession session, Action<int, string> progressCallback)
        {
            PatchOperationResult res = new PatchOperationResult();
            List<string> errors = new List<string>();
            int total = Math.Max(1, session.Files.Count);
            int idx = 0;

            foreach (PatchedFileRecord rec in session.Files)
            {
                idx++;
                if (progressCallback != null)
                {
                    progressCallback((int)(idx * 100.0 / total),
                        string.Format("还原官服文件: {0}", rec.RelativePath));
                }

                try
                {
                    if (string.Equals(rec.Action, "Replaced", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!File.Exists(rec.BackupFullPath))
                        {
                            errors.Add(string.Format("找不到备份文件：{0}", rec.RelativePath));
                            continue;
                        }

                        string targetDir = Path.GetDirectoryName(rec.TargetFullPath);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                            Directory.CreateDirectory(targetDir);

                        // Clean up any temporary .lunagc-live* / .sgi-live* swap files
                        string targetFileName = Path.GetFileName(rec.TargetFullPath);
                        if ((string.Equals(targetFileName, "Astrolabe.dll", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(targetFileName, "AccountPlatNative.dll", StringComparison.OrdinalIgnoreCase)) &&
                            !string.IsNullOrEmpty(targetDir) && Directory.Exists(targetDir))
                        {
                            try
                            {
                                string[] swapPatterns = new string[] { targetFileName + ".lunagc-live*", targetFileName + ".sgi-live*" };
                                foreach (string pat in swapPatterns)
                                {
                                    string[] swapFiles = Directory.GetFiles(targetDir, pat);
                                    foreach (string sf in swapFiles)
                                    {
                                        try { DeleteFileWithRetry(sf, 8, 500); } catch { }
                                    }
                                }
                            }
                            catch { }
                        }

                        CopyFileWithRetry(rec.BackupFullPath, rec.TargetFullPath, 10, 700);

                        if (!string.IsNullOrEmpty(rec.OriginalSha256))
                        {
                            string restoredHash = ComputeSha256(rec.TargetFullPath);
                            if (!string.Equals(restoredHash, rec.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                            {
                                errors.Add(string.Format("还原校验不一致：{0}", rec.RelativePath));
                                continue;
                            }
                        }

                        res.Details.Add(string.Format("[已还原官服] {0}", rec.RelativePath));
                        res.AffectedCount++;
                    }
                    else
                    {
                        if (File.Exists(rec.TargetFullPath))
                        {
                            DeleteFileWithRetry(rec.TargetFullPath, 10, 700);
                        }
                        TryCleanEmptyParentDirs(Path.GetDirectoryName(rec.TargetFullPath), session.ClientDirectory);
                        res.Details.Add(string.Format("[已清理补丁] {0}", rec.RelativePath));
                        res.AffectedCount++;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(string.Format("{0}: {1}", rec.RelativePath, ex.Message));
                }
            }

            if (errors.Count == 0)
            {
                try
                {
                    if (File.Exists(_sessionFilePath))
                        File.Delete(_sessionFilePath);
                    if (Directory.Exists(_officialBackupDir))
                        Directory.Delete(_officialBackupDir, true);
                }
                catch
                {
                }

                res.Success = true;
                res.Message = string.Format("官服文件已全部无损还原并校验通过（共处理 {0} 项）。", res.AffectedCount);
            }
            else
            {
                res.Success = false;
                res.Message = "部分文件还原失败（可能仍被占用），请关闭游戏进程后重试还原：\n" + string.Join("\n", errors);
            }
            return res;
        }

        public Task WaitForGameProcessExitAsync(Process launchedProcess, string clientExePath, CancellationToken token)
        {
            return Task.Run(() =>
            {
                string targetProcName = Path.GetFileNameWithoutExtension(clientExePath);
                string normalizedExe = Path.GetFullPath(clientExePath);

                try
                {
                    if (launchedProcess != null && !launchedProcess.HasExited)
                    {
                        while (!launchedProcess.WaitForExit(600))
                        {
                            if (token.IsCancellationRequested) return;
                        }
                    }
                }
                catch { }

                for (int i = 0; i < 4; i++)
                {
                    if (token.IsCancellationRequested) return;
                    Thread.Sleep(500);
                }

                while (!token.IsCancellationRequested && IsGameProcessRunning(targetProcName, normalizedExe))
                {
                    Thread.Sleep(1000);
                }

                if (!token.IsCancellationRequested)
                {
                    Thread.Sleep(1200);
                }
            }, token);
        }

        public static bool IsGameProcessRunning(string processName, string expectedExePath)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(processName);
                if (procs == null || procs.Length == 0) return false;

                foreach (Process p in procs)
                {
                    try
                    {
                        if (p.HasExited) continue;
                        string path = null;
                        try { path = p.MainModule != null ? p.MainModule.FileName : null; }
                        catch { return true; }

                        if (string.IsNullOrEmpty(expectedExePath) ||
                            string.IsNullOrEmpty(path) ||
                            string.Equals(Path.GetFullPath(path), expectedExePath, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(Path.GetFileName(path), Path.GetFileName(expectedExePath), StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void WriteBytesWithRetry(byte[] data, string dst, int attempts, int delayMs)
        {
            Exception last = null;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    if (File.Exists(dst))
                    {
                        FileAttributes attrs = File.GetAttributes(dst);
                        if ((attrs & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                            File.SetAttributes(dst, attrs & ~FileAttributes.ReadOnly);
                    }
                    File.WriteAllBytes(dst, data);
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(delayMs);
                }
            }
            throw last;
        }

        private static void CopyFileWithRetry(string src, string dst, int attempts, int delayMs)
        {
            Exception last = null;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    if (File.Exists(dst))
                    {
                        FileAttributes attrs = File.GetAttributes(dst);
                        if ((attrs & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                            File.SetAttributes(dst, attrs & ~FileAttributes.ReadOnly);
                    }
                    File.Copy(src, dst, true);
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(delayMs);
                }
            }
            throw last;
        }

        private static void DeleteFileWithRetry(string path, int attempts, int delayMs)
        {
            Exception last = null;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    if (!File.Exists(path)) return;
                    FileAttributes attrs = File.GetAttributes(path);
                    if ((attrs & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                        File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                    File.Delete(path);
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(delayMs);
                }
            }
            throw last;
        }

        private static void TryCleanEmptyParentDirs(string dir, string stopAtRoot)
        {
            try
            {
                string rootFull = Path.GetFullPath(stopAtRoot).TrimEnd('\\');
                string current = dir != null ? Path.GetFullPath(dir).TrimEnd('\\') : string.Empty;
                while (!string.IsNullOrEmpty(current) &&
                       current.Length > rootFull.Length &&
                       current.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                {
                    if (Directory.Exists(current) &&
                        Directory.GetFiles(current).Length == 0 &&
                        Directory.GetDirectories(current).Length == 0)
                    {
                        Directory.Delete(current);
                        current = Path.GetDirectoryName(current);
                    }
                    else break;
                }
            }
            catch { }
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        public static string ComputeSha256Bytes(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string MakeRelativePath(string rootDir, string fullPath)
        {
            string r = Path.GetFullPath(rootDir);
            if (!r.EndsWith("\\")) r += "\\";
            string f = Path.GetFullPath(fullPath);
            if (f.StartsWith(r, StringComparison.OrdinalIgnoreCase))
                return f.Substring(r.Length);
            return Path.GetFileName(f);
        }

        private static bool IsPathUnderRoot(string candidatePath, string rootDir)
        {
            string r = Path.GetFullPath(rootDir).TrimEnd('\\') + "\\";
            string c = Path.GetFullPath(candidatePath);
            return c.StartsWith(r, StringComparison.OrdinalIgnoreCase);
        }

        private static byte[] BuildPatchedAccountPlatBytes(string officialBackupPath)
        {
            byte[] data = File.ReadAllBytes(officialBackupPath);
            byte[] oldUrl = System.Text.Encoding.ASCII.GetBytes(OfficialPassportOrigin);
            byte[] newUrl = System.Text.Encoding.ASCII.GetBytes(LocalPassportOrigin);
            byte[] oldKey = System.Text.Encoding.ASCII.GetBytes(OfficialPassportRsaSpki);
            byte[] newKey = System.Text.Encoding.ASCII.GetBytes(LocalPassportRsaSpki);

            if (oldUrl.Length != newUrl.Length || oldKey.Length != newKey.Length)
                throw new InvalidOperationException("AccountPlatNative 补丁字节长度配置不一致。");

            ReplaceAllBytesInPlace(data, oldUrl, newUrl);
            ReplaceAllBytesInPlace(data, oldKey, newKey);
            return data;
        }

        private static int ReplaceAllBytesInPlace(byte[] buffer, byte[] pattern, byte[] replacement)
        {
            int count = 0;
            int limit = buffer.Length - pattern.Length;
            byte first = pattern[0];
            for (int i = 0; i <= limit; i++)
            {
                if (buffer[i] != first) continue;
                bool match = true;
                for (int j = 1; j < pattern.Length; j++)
                {
                    if (buffer[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    Buffer.BlockCopy(replacement, 0, buffer, i, replacement.Length);
                    count++;
                    i += pattern.Length - 1;
                }
            }
            return count;
        }

        /// <summary>
        /// Watches for YuanShen.exe to load our patched AccountPlatNative.dll into memory, then immediately renames
        /// the locked image aside (*.sgi-live) and copies the official signed AccountPlatNative.dll back into the
        /// on-disk slot (mirroring Astrolabe.dll's own [swap] behavior so MHYPBase on-disk signature checks stay green!).
        /// </summary>
        public Task SwapSignedAccountPlatWhenLoadedAsync(CancellationToken token)
        {
            return Task.Run(() =>
            {
                PatchSession session = GetActiveSession();
                if (session == null || session.Files == null) return;

                PatchedFileRecord apRec = null;
                foreach (PatchedFileRecord r in session.Files)
                {
                    if (string.Equals(Path.GetFileName(r.TargetFullPath), "AccountPlatNative.dll", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r.SourcePatchPath, BuiltInAccountPlatMarker, StringComparison.Ordinal) &&
                        !string.IsNullOrEmpty(r.BackupFullPath) && File.Exists(r.BackupFullPath))
                    {
                        apRec = r;
                        break;
                    }
                }
                if (apRec == null) return;

                string targetPath = apRec.TargetFullPath;
                // Poll up to 45s until YuanShen.exe locks (loads) AccountPlatNative.dll
                bool loadedByGame = false;
                for (int i = 0; i < 300; i++)
                {
                    if (token.IsCancellationRequested) return;
                    if (IsFileLockedForExclusiveWrite(targetPath))
                    {
                        loadedByGame = true;
                        break;
                    }
                    Thread.Sleep(150);
                }

                if (!loadedByGame || token.IsCancellationRequested) return;
                Thread.Sleep(250);

                // Rename locked patched DLL aside and restore official signed DLL into the on-disk slot
                string dir = Path.GetDirectoryName(targetPath);
                string livePath = Path.Combine(dir, "AccountPlatNative.dll.sgi-live");
                try
                {
                    if (File.Exists(livePath))
                    {
                        try { File.Delete(livePath); }
                        catch { livePath = Path.Combine(dir, "AccountPlatNative.dll.sgi-live." + Guid.NewGuid().ToString("N").Substring(0, 6)); }
                    }
                    File.Move(targetPath, livePath);
                    CopyFileWithRetry(apRec.BackupFullPath, targetPath, 5, 200);
                }
                catch
                {
                    // If rename fails, leave as-is; game-exit RestoreOfficialFiles will still cleanly restore everything.
                }
            }, token);
        }

        private static bool IsFileLockedForExclusiveWrite(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ContainsNonAscii(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            for (int i = 0; i < path.Length; i++)
            {
                if (path[i] > 127) return true;
            }
            return false;
        }

        /// <summary>
        /// Maps a directory containing Chinese/non-ASCII characters to an unused ASCII virtual drive letter (via subst)
        /// so native patches calling GetModuleFileNameA + UTF-8 decode cleanly recognize YuanShen.exe.
        /// </summary>
        public static bool TryMountAsciiDrive(string targetDir, out string driveRoot, out string error)
        {
            driveRoot = string.Empty;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir))
            {
                error = "目标目录不存在。";
                return false;
            }

            string normalized = Path.GetFullPath(targetDir).TrimEnd('\\');
            char[] candidates = new char[] { 'S', 'T', 'U', 'V', 'W', 'Y', 'R', 'P', 'O', 'N', 'M', 'K', 'J' };
            foreach (char letter in candidates)
            {
                string root = letter + ":\\";
                if (Directory.Exists(root)) continue;

                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "subst.exe";
                    psi.Arguments = string.Format("{0}: \"{1}\"", letter, normalized);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    using (Process p = Process.Start(psi))
                    {
                        if (p != null)
                        {
                            p.WaitForExit(4000);
                            if (p.ExitCode == 0 && Directory.Exists(root))
                            {
                                driveRoot = root;
                                return true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            }

            if (string.IsNullOrEmpty(error))
                error = "未找到可用的空闲盘符用于英文路径映射。";
            return false;
        }

        public static void UnmountAsciiDrive(string driveRoot)
        {
            if (string.IsNullOrWhiteSpace(driveRoot) || driveRoot.Length < 2) return;
            char letter = char.ToUpperInvariant(driveRoot[0]);
            if (letter < 'A' || letter > 'Z') return;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "subst.exe";
                psi.Arguments = string.Format("{0}: /D", letter);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch { }
        }

        private void RaiseProgress(int percent, string message)
        {
            Action<int, string> handler = ProgressChanged;
            if (handler != null)
                handler(Math.Max(0, Math.Min(100, percent)), message);
        }
    }
}
