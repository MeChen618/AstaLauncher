using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AstaPSLauncher.Services
{
    public class SophonChunkInfo
    {
        public string ChunkName;
        public string DecompressedMd5;
        public long FileOffset;
        public long CompressedSize;
        public long DecompressedSize;
        public string CompressedMd5;
    }

    public class SophonAssetInfo
    {
        public string AssetName;
        public int AssetType;
        public long AssetSize;
        public string AssetMd5;
        public List<SophonChunkInfo> Chunks = new List<SophonChunkInfo>();
    }

    /// <summary>
    /// Native 64-bit Zstandard codec backed by the embedded official libzstd.dll resource.
    /// </summary>
    public static class NativeZstd
    {
        private static readonly object _initLock = new object();
        private static bool _initialized;
        private static string _extractedDllPath;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern ulong ZSTD_getFrameContentSize(byte[] src, UIntPtr srcSize);

        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern UIntPtr ZSTD_decompress(byte[] dst, UIntPtr dstCapacity, byte[] src, UIntPtr srcSize);

        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern uint ZSTD_isError(UIntPtr code);

        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr ZSTD_getErrorName(UIntPtr code);

        private const ulong ZSTD_CONTENTSIZE_UNKNOWN = unchecked((ulong)-1);
        private const ulong ZSTD_CONTENTSIZE_ERROR = unchecked((ulong)-2);

        public static void EnsureLoaded()
        {
            if (_initialized) return;
            lock (_initLock)
            {
                if (_initialized) return;

                string dllPath = FindOrExtractDll();
                if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
                    throw new InvalidOperationException("未能加载内置 Zstandard 解压库 (libzstd.dll)。");

                IntPtr h = LoadLibrary(dllPath);
                if (h == IntPtr.Zero)
                    throw new InvalidOperationException("加载 libzstd.dll 失败 (Win32 Error " + Marshal.GetLastWin32Error() + ")。");

                _extractedDllPath = dllPath;
                _initialized = true;
            }
        }

        private static string FindOrExtractDll()
        {
            string localAsset = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "libzstd.dll");
            if (File.Exists(localAsset)) return localAsset;

            string tempDir = Path.Combine(Path.GetTempPath(), "AstaLauncher_Native");
            Directory.CreateDirectory(tempDir);
            string target = Path.Combine(tempDir, "libzstd.dll");

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("AstaLauncher.Embedded.libzstd.dll"))
            {
                if (s == null) return File.Exists(target) ? target : null;
                if (!File.Exists(target) || new FileInfo(target).Length != s.Length)
                {
                    string tmp = target + ".tmp";
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        s.CopyTo(fs);
                    }
                    try
                    {
                        if (File.Exists(target)) File.Delete(target);
                        File.Move(tmp, target);
                    }
                    catch
                    {
                        if (File.Exists(target)) return target;
                        throw;
                    }
                }
            }
            return target;
        }

        public static bool IsZstdFrame(byte[] data)
        {
            return data != null && data.Length >= 4 &&
                   data[0] == 0x28 && data[1] == 0xB5 && data[2] == 0x2F && data[3] == 0xFD;
        }

        public static byte[] Decompress(byte[] compressed, long expectedDecompressedSize)
        {
            if (compressed == null || compressed.Length == 0) return new byte[0];
            if (!IsZstdFrame(compressed)) return compressed;

            EnsureLoaded();

            ulong frameSize = ZSTD_getFrameContentSize(compressed, (UIntPtr)compressed.Length);
            long cap = 0;
            if (frameSize != ZSTD_CONTENTSIZE_UNKNOWN && frameSize != ZSTD_CONTENTSIZE_ERROR && frameSize > 0 && frameSize <= 256UL * 1024 * 1024)
            {
                cap = (long)frameSize;
            }
            else if (expectedDecompressedSize > 0 && expectedDecompressedSize <= 256L * 1024 * 1024)
            {
                cap = expectedDecompressedSize;
            }
            else
            {
                cap = Math.Max(65536L, compressed.Length * 8L);
            }

            for (int attempt = 0; attempt < 4; attempt++)
            {
                byte[] dst = new byte[cap];
                UIntPtr res = ZSTD_decompress(dst, (UIntPtr)dst.Length, compressed, (UIntPtr)compressed.Length);
                if (ZSTD_isError(res) == 0)
                {
                    int actual = (int)res;
                    if (actual == dst.Length) return dst;
                    byte[] exact = new byte[actual];
                    Buffer.BlockCopy(dst, 0, exact, 0, actual);
                    return exact;
                }

                string errName = Marshal.PtrToStringAnsi(ZSTD_getErrorName(res)) ?? "ZSTD_ERROR";
                if (errName.IndexOf("Destination buffer is too small", StringComparison.OrdinalIgnoreCase) >= 0 && cap < 256L * 1024 * 1024)
                {
                    cap = Math.Min(256L * 1024 * 1024, cap * 2L);
                    continue;
                }
                throw new InvalidOperationException("Zstd 解压失败：" + errName);
            }

            throw new InvalidOperationException("Zstd 解压超出缓冲区上限。");
        }
    }

    /// <summary>
    /// High-speed official HoYoPlay Sophon (7.3.0+) concurrent chunk downloader with:
    /// - Zero-dependency protobuf manifest parsing
    /// - Multi-threaded chunk download + native libzstd decompression + MD5 verification
    /// - Direct-to-disk game layout assembly &amp; automatic resume skipping completed assets
    /// </summary>
    public static class SophonDownloader
    {
        public static List<SophonAssetInfo> ParseManifestProtobuf(byte[] raw)
        {
            List<SophonAssetInfo> assets = new List<SophonAssetInfo>();
            int pos = 0;
            while (pos < raw.Length)
            {
                ulong tag = ReadVarint(raw, ref pos);
                int fieldNum = (int)(tag >> 3);
                int wireType = (int)(tag & 7);

                if (wireType == 2)
                {
                    int len = (int)ReadVarint(raw, ref pos);
                    int end = Math.Min(raw.Length, pos + len);
                    if (fieldNum == 1)
                    {
                        assets.Add(ParseAsset(raw, pos, end));
                    }
                    pos = end;
                }
                else
                {
                    SkipField(raw, ref pos, wireType);
                }
            }
            return assets;
        }

        private static SophonAssetInfo ParseAsset(byte[] raw, int start, int end)
        {
            SophonAssetInfo asset = new SophonAssetInfo();
            int pos = start;
            while (pos < end)
            {
                ulong tag = ReadVarint(raw, ref pos);
                int fn = (int)(tag >> 3);
                int wt = (int)(tag & 7);

                if (wt == 0)
                {
                    ulong val = ReadVarint(raw, ref pos);
                    if (fn == 3) asset.AssetType = (int)val;
                    else if (fn == 4) asset.AssetSize = (long)val;
                }
                else if (wt == 2)
                {
                    int len = (int)ReadVarint(raw, ref pos);
                    int subEnd = Math.Min(end, pos + len);
                    if (fn == 1)
                        asset.AssetName = Encoding.UTF8.GetString(raw, pos, subEnd - pos);
                    else if (fn == 2)
                        asset.Chunks.Add(ParseChunk(raw, pos, subEnd));
                    else if (fn == 5)
                        asset.AssetMd5 = Encoding.UTF8.GetString(raw, pos, subEnd - pos);
                    pos = subEnd;
                }
                else
                {
                    SkipField(raw, ref pos, wt);
                }
            }
            return asset;
        }

        private static SophonChunkInfo ParseChunk(byte[] raw, int start, int end)
        {
            SophonChunkInfo c = new SophonChunkInfo();
            int pos = start;
            while (pos < end)
            {
                ulong tag = ReadVarint(raw, ref pos);
                int fn = (int)(tag >> 3);
                int wt = (int)(tag & 7);

                if (wt == 0)
                {
                    ulong val = ReadVarint(raw, ref pos);
                    if (fn == 3) c.FileOffset = (long)val;
                    else if (fn == 4) c.CompressedSize = (long)val;
                    else if (fn == 5) c.DecompressedSize = (long)val;
                }
                else if (wt == 2)
                {
                    int len = (int)ReadVarint(raw, ref pos);
                    int subEnd = Math.Min(end, pos + len);
                    if (fn == 1)
                        c.ChunkName = Encoding.UTF8.GetString(raw, pos, subEnd - pos);
                    else if (fn == 2)
                        c.DecompressedMd5 = Encoding.UTF8.GetString(raw, pos, subEnd - pos);
                    else if (fn == 7)
                        c.CompressedMd5 = Encoding.UTF8.GetString(raw, pos, subEnd - pos);
                    pos = subEnd;
                }
                else
                {
                    SkipField(raw, ref pos, wt);
                }
            }
            return c;
        }

        private static ulong ReadVarint(byte[] b, ref int pos)
        {
            ulong v = 0;
            int shift = 0;
            while (pos < b.Length)
            {
                byte cur = b[pos++];
                v |= (ulong)(cur & 0x7F) << shift;
                if ((cur & 0x80) == 0) break;
                shift += 7;
            }
            return v;
        }

        private static void SkipField(byte[] b, ref int pos, int wireType)
        {
            if (wireType == 0) ReadVarint(b, ref pos);
            else if (wireType == 1) pos += 8;
            else if (wireType == 2) { int len = (int)ReadVarint(b, ref pos); pos += len; }
            else if (wireType == 5) pos += 4;
            else pos = b.Length;
        }

        private class FileDownloadJob
        {
            public SophonAssetInfo Asset;
            public string ChunkUrlPrefix;
            public bool ChunkCompressed;
            public string OutputPath;
        }

        public static async Task<DownloadResult> DownloadSophonQueueAsync(
            List<OfficialPackageFile> sophonPackages,
            string targetDirectory,
            IProgress<DownloadProgressInfo> progress,
            CancellationToken cancellationToken)
        {
            DownloadResult result = new DownloadResult();
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 32;
                NativeZstd.EnsureLoaded();

                if (string.IsNullOrWhiteSpace(targetDirectory))
                    targetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "downloads");

                string gameDir = Path.Combine(targetDirectory, "Genshin Impact Game");
                Directory.CreateDirectory(gameDir);

                string detectedVersion = "7.3.0";
                bool isGlobal = false;

                List<FileDownloadJob> jobs = new List<FileDownloadJob>();
                long totalCompressedBytes = 0;

                bool preferDirect = true;
                foreach (OfficialPackageFile sp in sophonPackages)
                {
                    if (sp != null && string.Equals(sp.RegionTag, "Global", StringComparison.OrdinalIgnoreCase))
                    {
                        preferDirect = false;
                        break;
                    }
                }

                using (HttpClient client = OfficialPackageService.CreateFastHttpClient(preferDirect, TimeSpan.FromMinutes(10)))
                {

                    // 1. Download & parse each selected Sophon manifest (main game + selected voice packs)
                    for (int i = 0; i < sophonPackages.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        OfficialPackageFile pkg = sophonPackages[i];
                        if (!string.IsNullOrWhiteSpace(pkg.BuildVersion)) detectedVersion = pkg.BuildVersion;
                        if (string.Equals(pkg.RegionTag, "Global", StringComparison.OrdinalIgnoreCase)) isGlobal = true;

                        if (progress != null)
                        {
                            progress.Report(new DownloadProgressInfo
                            {
                                Percent = Math.Min(3, i + 1),
                                StatusTitle = "解析官方 7.3.0 清单",
                                SubText = string.Format("{0} ({1}/{2})", pkg.DisplayLabel, i + 1, sophonPackages.Count)
                            });
                        }

                        byte[] rawManifest = await DownloadBytesWithRetryAsync(client, pkg.ManifestUrl, 3, cancellationToken);
                        byte[] protoBytes = pkg.ManifestCompression == 1 || NativeZstd.IsZstdFrame(rawManifest)
                            ? NativeZstd.Decompress(rawManifest, 0)
                            : rawManifest;

                        List<SophonAssetInfo> assets = await Task.Run(() => ParseManifestProtobuf(protoBytes), cancellationToken);
                        string rootFull = Path.GetFullPath(gameDir);

                        foreach (SophonAssetInfo a in assets)
                        {
                            if (string.IsNullOrWhiteSpace(a.AssetName)) continue;
                            string safeRel = a.AssetName.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                            string outPath = Path.GetFullPath(Path.Combine(gameDir, safeRel));
                            if (!outPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;

                            if (a.AssetType == 64 || (a.Chunks.Count == 0 && a.AssetSize == 0))
                            {
                                if (a.AssetType == 64)
                                {
                                    Directory.CreateDirectory(outPath);
                                }
                                else
                                {
                                    string pdir = Path.GetDirectoryName(outPath);
                                    if (!string.IsNullOrEmpty(pdir)) Directory.CreateDirectory(pdir);
                                    if (!File.Exists(outPath)) File.WriteAllBytes(outPath, new byte[0]);
                                }
                                continue;
                            }

                            long assetCompSize = 0;
                            foreach (SophonChunkInfo c in a.Chunks)
                                assetCompSize += Math.Max(0, c.CompressedSize);
                            totalCompressedBytes += assetCompSize;

                            jobs.Add(new FileDownloadJob
                            {
                                Asset = a,
                                ChunkUrlPrefix = pkg.ChunkUrlPrefix,
                                ChunkCompressed = (pkg.ChunkCompression == 1),
                                OutputPath = outPath
                            });
                        }
                    }

                    if (jobs.Count == 0)
                    {
                        result.Success = false;
                        result.Message = "官方 Sophon 清单解析结果为空。";
                        return result;
                    }

                    // 2. Concurrent chunk download, native Zstd decompression, MD5 verify & assembly
                    long downloadedBytes = 0;
                    long skippedBytes = 0;
                    int completedFiles = 0;
                    int totalFiles = jobs.Count;
                    Stopwatch sw = Stopwatch.StartNew();
                    long lastReportMs = 0;
                    long lastNetBytes = 0;
                    object reportLock = new object();

                    int maxConcurrency = 8;
                    using (SemaphoreSlim sem = new SemaphoreSlim(maxConcurrency, maxConcurrency))
                    {
                        List<Task> tasks = new List<Task>();
                        int jobIdx = 0;

                        // Process files in parallel (large files also download chunks concurrently!)
                        foreach (FileDownloadJob job in jobs)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            FileDownloadJob curJob = job;
                            jobIdx++;

                            // Fast resume check: skip files already complete with exact size & matching MD5
                            if (File.Exists(curJob.OutputPath))
                            {
                                FileInfo existing = new FileInfo(curJob.OutputPath);
                                if (existing.Length == curJob.Asset.AssetSize)
                                {
                                    bool match = true;
                                    if (!string.IsNullOrWhiteSpace(curJob.Asset.AssetMd5) && curJob.Asset.AssetSize <= 64L * 1024 * 1024)
                                    {
                                        string existingMd5 = await Task.Run(() => ComputeFileMd5(curJob.OutputPath), cancellationToken);
                                        match = string.Equals(existingMd5, curJob.Asset.AssetMd5, StringComparison.OrdinalIgnoreCase);
                                    }
                                    if (match)
                                    {
                                        long skipComp = 0;
                                        foreach (SophonChunkInfo c in curJob.Asset.Chunks) skipComp += Math.Max(0, c.CompressedSize);
                                        Interlocked.Add(ref skippedBytes, skipComp);
                                        int doneNow = Interlocked.Increment(ref completedFiles);
                                        ReportProgress(progress, reportLock, sw, ref lastReportMs, ref lastNetBytes, downloadedBytes, skippedBytes, totalCompressedBytes, doneNow, totalFiles, "校验并跳过已有文件");
                                        continue;
                                    }
                                }
                            }

                            string parentDir = Path.GetDirectoryName(curJob.OutputPath);
                            if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);

                            string tempPath = curJob.OutputPath + ".sophon.part";
                            using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 131072))
                            {
                                if (curJob.Asset.AssetSize > 0)
                                    fs.SetLength(curJob.Asset.AssetSize);

                                object fileWriteLock = new object();
                                List<Task> chunkTasks = new List<Task>();

                                foreach (SophonChunkInfo chunk in curJob.Asset.Chunks)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    SophonChunkInfo curChunk = chunk;
                                    await sem.WaitAsync(cancellationToken);

                                    Task ct = Task.Run(async () =>
                                    {
                                        try
                                        {
                                            string chunkUrl = curJob.ChunkUrlPrefix.TrimEnd('/') + "/" + curChunk.ChunkName;
                                            byte[] compBytes = await DownloadBytesWithRetryAsync(client, chunkUrl, 4, cancellationToken);
                                            byte[] rawData = curJob.ChunkCompressed || NativeZstd.IsZstdFrame(compBytes)
                                                ? NativeZstd.Decompress(compBytes, curChunk.DecompressedSize)
                                                : compBytes;

                                            if (!string.IsNullOrWhiteSpace(curChunk.DecompressedMd5))
                                            {
                                                string md5 = ComputeBytesMd5(rawData);
                                                if (!string.Equals(md5, curChunk.DecompressedMd5, StringComparison.OrdinalIgnoreCase))
                                                {
                                                    // Retry once on rare corruption
                                                    compBytes = await DownloadBytesWithRetryAsync(client, chunkUrl, 2, cancellationToken);
                                                    rawData = curJob.ChunkCompressed || NativeZstd.IsZstdFrame(compBytes)
                                                        ? NativeZstd.Decompress(compBytes, curChunk.DecompressedSize)
                                                        : compBytes;
                                                    md5 = ComputeBytesMd5(rawData);
                                                    if (!string.Equals(md5, curChunk.DecompressedMd5, StringComparison.OrdinalIgnoreCase))
                                                        throw new InvalidOperationException("块校验失败：" + curChunk.ChunkName);
                                                }
                                            }

                                            lock (fileWriteLock)
                                            {
                                                fs.Seek(curChunk.FileOffset, SeekOrigin.Begin);
                                                fs.Write(rawData, 0, rawData.Length);
                                            }

                                            long dlNow = Interlocked.Add(ref downloadedBytes, compBytes.Length);
                                            ReportProgress(progress, reportLock, sw, ref lastReportMs, ref lastNetBytes, dlNow, skippedBytes, totalCompressedBytes, completedFiles, totalFiles, "官方高速下载 v" + detectedVersion);
                                        }
                                        finally
                                        {
                                            sem.Release();
                                        }
                                    }, cancellationToken);
                                    chunkTasks.Add(ct);
                                }

                                await Task.WhenAll(chunkTasks.ToArray());
                            }

                            if (File.Exists(curJob.OutputPath)) File.Delete(curJob.OutputPath);
                            File.Move(tempPath, curJob.OutputPath);
                            int finished = Interlocked.Increment(ref completedFiles);
                            ReportProgress(progress, reportLock, sw, ref lastReportMs, ref lastNetBytes, downloadedBytes, skippedBytes, totalCompressedBytes, finished, totalFiles, "官方高速下载 v" + detectedVersion);
                        }
                    }
                }

                // Write standard config.ini so ClientDetector recognizes region & version cleanly
                string cfgIniPath = Path.Combine(gameDir, "config.ini");
                if (!File.Exists(cfgIniPath))
                {
                    string iniText = string.Format(
                        "[General]\r\nchannel={0}\r\ncps={1}\r\ngame_version={2}\r\nsub_channel=0\r\nsdk_version=\r\ngame_biz={3}\r\n",
                        isGlobal ? "1" : "1",
                        isGlobal ? "hoyoverse" : "mihoyo",
                        detectedVersion,
                        isGlobal ? "hk4e_global" : "hk4e_cn");
                    File.WriteAllText(cfgIniPath, iniText, new UTF8Encoding(false));
                }

                result.Success = true;
                result.DownloadedCount = jobs.Count;
                result.ExtractedDirectory = gameDir;
                result.SavedFilePath = gameDir;
                result.Message = string.Format("官方 v{0} 客户端下载并校验完成（共 {1} 个游戏文件）！", detectedVersion, jobs.Count);
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Cancelled = true;
                result.Message = "已暂停官方下载（已完成文件已保留，再次下载将自动跳过续传）。";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "官方 Sophon 下载失败：" + ex.Message;
                return result;
            }
        }

        private static void ReportProgress(
            IProgress<DownloadProgressInfo> progress,
            object reportLock,
            Stopwatch sw,
            ref long lastReportMs,
            ref long lastNetBytes,
            long downloadedBytes,
            long skippedBytes,
            long totalBytes,
            int completedFiles,
            int totalFiles,
            string title)
        {
            if (progress == null) return;
            lock (reportLock)
            {
                long nowMs = sw.ElapsedMilliseconds;
                if (nowMs - lastReportMs < 260 && completedFiles < totalFiles) return;

                double deltaSec = Math.Max(0.08, (nowMs - lastReportMs) / 1000.0);
                double speedBps = Math.Max(0, (downloadedBytes - lastNetBytes) / deltaSec);
                lastReportMs = nowMs;
                lastNetBytes = downloadedBytes;

                long effectiveDone = downloadedBytes + skippedBytes;
                int pct = totalBytes > 0 ? (int)Math.Min(99, effectiveDone * 100L / totalBytes) : 0;

                string etaStr = "--:--:--";
                if (totalBytes > 0 && speedBps > 1024)
                {
                    double remainSec = Math.Max(0, (totalBytes - effectiveDone) / speedBps);
                    TimeSpan ts = TimeSpan.FromSeconds(Math.Min(remainSec, 359999));
                    etaStr = string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
                }

                progress.Report(new DownloadProgressInfo
                {
                    Percent = pct,
                    StatusTitle = title,
                    SubText = string.Format("{0}/s · {1} ({2}/{3})", FormatSpeed(speedBps), etaStr, completedFiles, totalFiles),
                    BytesReceived = effectiveDone,
                    TotalBytes = totalBytes
                });
            }
        }

        private static async Task<byte[]> DownloadBytesWithRetryAsync(HttpClient client, string url, int maxRetries, CancellationToken ct)
        {
            Exception lastEx = null;
            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                bool failed = false;
                try
                {
                    using (HttpResponseMessage resp = await client.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct))
                    {
                        resp.EnsureSuccessStatusCode();
                        return await resp.Content.ReadAsByteArrayAsync();
                    }
                }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested) throw;
                    lastEx = ex;
                    failed = true;
                }
                if (failed && attempt + 1 < maxRetries)
                {
                    await Task.Delay(350 * (attempt + 1), ct);
                }
            }
            throw lastEx ?? new InvalidOperationException("网络请求失败：" + url);
        }

        private static string ComputeBytesMd5(byte[] data)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(data);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string ComputeFileMd5(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string FormatSpeed(double bps)
        {
            if (bps >= 1024 * 1024 * 1024) return string.Format("{0:0.00} GB", bps / (1024 * 1024 * 1024));
            if (bps >= 1024 * 1024) return string.Format("{0:0.0} MB", bps / (1024 * 1024));
            if (bps >= 1024) return string.Format("{0:0.0} KB", bps / 1024);
            return string.Format("{0:0} B", bps);
        }
    }
}
