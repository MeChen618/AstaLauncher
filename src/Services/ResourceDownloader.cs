using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AstaPSLauncher.Services
{
    public class DownloadProgressInfo
    {
        public int Percent { get; set; }
        public string StatusTitle { get; set; }
        public string SubText { get; set; }
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
    }

    public class DownloadResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string SavedFilePath { get; set; }
        public string ExtractedDirectory { get; set; }
        public int DownloadedCount { get; set; }
        public string Message { get; set; }
    }

    public class ResourceDownloader
    {
        public Task<DownloadResult> DownloadAsync(
            string url,
            string targetDirectory,
            bool autoExtractZip,
            IProgress<DownloadProgressInfo> progress,
            CancellationToken cancellationToken)
        {
            OfficialPackageFile single = new OfficialPackageFile();
            single.Url = url;
            single.DisplayLabel = "下载自定义资源";
            List<OfficialPackageFile> list = new List<OfficialPackageFile>();
            list.Add(single);
            return DownloadQueueAsync(list, targetDirectory, autoExtractZip, progress, cancellationToken);
        }

        public async Task<DownloadResult> DownloadQueueAsync(
            List<OfficialPackageFile> packages,
            string targetDirectory,
            bool autoExtractZip,
            IProgress<DownloadProgressInfo> progress,
            CancellationToken cancellationToken)
        {
            DownloadResult result = new DownloadResult();
            if (packages == null || packages.Count == 0)
            {
                result.Success = false;
                result.Message = "没有可下载的资源文件。";
                return result;
            }

            // Route modern HoYoPlay 7.3.0+ Sophon Chunk manifests to high-speed native SophonDownloader
            bool hasSophon = false;
            foreach (OfficialPackageFile pf in packages)
            {
                if (pf != null && pf.IsSophonManifest) { hasSophon = true; break; }
            }
            if (hasSophon)
            {
                return await SophonDownloader.DownloadSophonQueueAsync(packages, targetDirectory, progress, cancellationToken);
            }

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                if (string.IsNullOrWhiteSpace(targetDirectory))
                    targetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "downloads");

                Directory.CreateDirectory(targetDirectory);

                long grandTotalBytes = 0;
                foreach (OfficialPackageFile pkg in packages)
                    grandTotalBytes += Math.Max(0, pkg.Size);

                long completedBeforeCurrent = 0;
                List<string> savedFiles = new List<string>();

                using (HttpClient client = OfficialPackageService.CreateFastHttpClient(false, TimeSpan.FromHours(12)))
                {

                    for (int i = 0; i < packages.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        OfficialPackageFile pkg = packages[i];
                        if (string.IsNullOrWhiteSpace(pkg.Url)) continue;

                        Uri uri = new Uri(pkg.Url);
                        string fileName = Path.GetFileName(uri.LocalPath);
                        if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                            fileName = string.Format("astalauncher_pkg_{0}.zip", i + 1);

                        string savePath = Path.Combine(targetDirectory, fileName);
                        string tempPath = savePath + ".downloading";
                        string label = string.IsNullOrWhiteSpace(pkg.DisplayLabel)
                            ? string.Format("下载资源 {0}/{1}", i + 1, packages.Count)
                            : pkg.DisplayLabel;

                        // Skip already-completed file with matching expected size (resume-friendly!)
                        if (File.Exists(savePath) && pkg.Size > 0 && new FileInfo(savePath).Length == pkg.Size)
                        {
                            completedBeforeCurrent += pkg.Size;
                            savedFiles.Add(savePath);
                            result.DownloadedCount++;
                            if (progress != null)
                            {
                                int pct = grandTotalBytes > 0 ? (int)Math.Min(99, completedBeforeCurrent * 100L / grandTotalBytes) : (int)((i + 1) * 100.0 / packages.Count);
                                progress.Report(new DownloadProgressInfo
                                {
                                    Percent = pct,
                                    StatusTitle = label,
                                    SubText = "已存在完整文件，跳过续传"
                                });
                            }
                            continue;
                        }

                        long existingOffset = 0;
                        if (File.Exists(tempPath))
                        {
                            existingOffset = new FileInfo(tempPath).Length;
                            if (pkg.Size > 0 && existingOffset > pkg.Size)
                                existingOffset = 0;
                        }

                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, pkg.Url))
                        {
                            if (existingOffset > 0)
                                req.Headers.Range = new RangeHeaderValue(existingOffset, null);

                            using (HttpResponseMessage response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                            {
                                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                                {
                                    existingOffset = 0;
                                }
                                else
                                {
                                    response.EnsureSuccessStatusCode();
                                }

                                bool isPartial = response.StatusCode == HttpStatusCode.PartialContent;
                                long fileTotal = pkg.Size;
                                if (response.Content.Headers.ContentLength.HasValue)
                                {
                                    long contentLen = response.Content.Headers.ContentLength.Value;
                                    fileTotal = isPartial ? (existingOffset + contentLen) : contentLen;
                                }

                                long effectiveTotalAll = grandTotalBytes > 0 ? grandTotalBytes : fileTotal;
                                FileMode fileMode = isPartial && existingOffset > 0 ? FileMode.Append : FileMode.Create;
                                long receivedThisFile = isPartial ? existingOffset : 0;

                                using (Stream netStream = await response.Content.ReadAsStreamAsync())
                                using (FileStream fs = new FileStream(tempPath, fileMode, FileAccess.Write, FileShare.None, 131072, true))
                                {
                                    byte[] buffer = new byte[131072];
                                    Stopwatch sw = Stopwatch.StartNew();
                                    long lastReportMs = 0;
                                    long lastBytes = receivedThisFile;

                                    int read;
                                    while ((read = await netStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                                    {
                                        await fs.WriteAsync(buffer, 0, read, cancellationToken);
                                        receivedThisFile += read;

                                        long elapsedMs = sw.ElapsedMilliseconds;
                                        if (elapsedMs - lastReportMs >= 260 || (fileTotal > 0 && receivedThisFile >= fileTotal))
                                        {
                                            double deltaSec = Math.Max(0.05, (elapsedMs - lastReportMs) / 1000.0);
                                            double speedBps = Math.Max(0, (receivedThisFile - lastBytes) / deltaSec);
                                            lastReportMs = elapsedMs;
                                            lastBytes = receivedThisFile;

                                            long aggDone = completedBeforeCurrent + receivedThisFile;
                                            int pct = effectiveTotalAll > 0
                                                ? (int)Math.Min(99, aggDone * 100L / effectiveTotalAll)
                                                : 0;

                                            string etaStr = "--:--:--";
                                            if (effectiveTotalAll > 0 && speedBps > 100)
                                            {
                                                double remainSec = Math.Max(0, (effectiveTotalAll - aggDone) / speedBps);
                                                TimeSpan ts = TimeSpan.FromSeconds(Math.Min(remainSec, 359999));
                                                etaStr = string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
                                            }

                                            if (progress != null)
                                            {
                                                progress.Report(new DownloadProgressInfo
                                                {
                                                    Percent = pct,
                                                    StatusTitle = label,
                                                    SubText = string.Format("{0}/s · {1}", FormatBytes(speedBps), etaStr),
                                                    BytesReceived = aggDone,
                                                    TotalBytes = effectiveTotalAll
                                                });
                                            }
                                        }
                                    }
                                }

                                completedBeforeCurrent += (fileTotal > 0 ? fileTotal : receivedThisFile);
                            }
                        }

                        // Optional official MD5 verification
                        if (!string.IsNullOrWhiteSpace(pkg.Md5))
                        {
                            if (progress != null)
                            {
                                progress.Report(new DownloadProgressInfo
                                {
                                    Percent = grandTotalBytes > 0 ? (int)Math.Min(99, completedBeforeCurrent * 100L / grandTotalBytes) : 95,
                                    StatusTitle = "校验官方 MD5",
                                    SubText = fileName
                                });
                            }

                            string actualMd5 = await Task.Run(() => ComputeMd5(tempPath), cancellationToken);
                            if (!string.Equals(actualMd5, pkg.Md5, StringComparison.OrdinalIgnoreCase))
                            {
                                try { File.Delete(tempPath); } catch { }
                                throw new InvalidOperationException(string.Format("文件 {0} 的官方 MD5 校验不一致，请重新下载。", fileName));
                            }
                        }

                        if (File.Exists(savePath)) File.Delete(savePath);
                        File.Move(tempPath, savePath);
                        savedFiles.Add(savePath);
                        result.DownloadedCount++;
                    }
                }

                result.SavedFilePath = savedFiles.Count > 0 ? savedFiles[0] : targetDirectory;

                // Auto-extract if requested
                if (autoExtractZip && savedFiles.Count > 0)
                {
                    string firstSplit = null;
                    List<string> standardZips = new List<string>();
                    foreach (string sf in savedFiles)
                    {
                        if (sf.EndsWith(".zip.001", StringComparison.OrdinalIgnoreCase))
                            firstSplit = sf;
                        else if (sf.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            standardZips.Add(sf);
                    }

                    string extractRoot = Path.Combine(targetDirectory, "Genshin Impact Game");
                    Directory.CreateDirectory(extractRoot);

                    // Extract multi-volume official .zip.001 if 7z.exe is available on system
                    if (!string.IsNullOrEmpty(firstSplit))
                    {
                        string sevenZip = FindSevenZipExe();
                        if (!string.IsNullOrEmpty(sevenZip))
                        {
                            if (progress != null)
                            {
                                progress.Report(new DownloadProgressInfo
                                {
                                    Percent = 96,
                                    StatusTitle = "解压官方分卷客户端",
                                    SubText = Path.GetFileName(firstSplit)
                                });
                            }
                            await RunProcessAsync(sevenZip, string.Format("x \"{0}\" -o\"{1}\" -y", firstSplit, extractRoot), cancellationToken);
                            result.ExtractedDirectory = extractRoot;
                        }
                    }

                    // Extract standard .zip archives (e.g. official voice packs or single custom zip)
                    foreach (string zf in standardZips)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (progress != null)
                        {
                            progress.Report(new DownloadProgressInfo
                            {
                                Percent = 98,
                                StatusTitle = "解压官方资源包",
                                SubText = Path.GetFileName(zf)
                            });
                        }

                        string destDir = !string.IsNullOrEmpty(firstSplit)
                            ? extractRoot
                            : Path.Combine(targetDirectory, Path.GetFileNameWithoutExtension(zf));

                        await ExtractZipAsync(zf, destDir, cancellationToken);
                        if (string.IsNullOrEmpty(result.ExtractedDirectory))
                            result.ExtractedDirectory = destDir;
                    }
                }

                result.Success = true;
                result.Message = string.Format("官方资源下载完成（共 {0} 个文件）！", result.DownloadedCount);
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Cancelled = true;
                result.Message = "已暂停/取消下载（已保留断点续传进度）。";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "下载失败：" + ex.Message;
                return result;
            }
        }

        private static Task ExtractZipAsync(string zipPath, string extractDir, CancellationToken token)
        {
            return Task.Run(() =>
            {
                Directory.CreateDirectory(extractDir);
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    string rootFull = Path.GetFullPath(extractDir);
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        token.ThrowIfCancellationRequested();
                        string destPath = Path.GetFullPath(Path.Combine(extractDir, entry.FullName));
                        if (!destPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(destPath);
                        }
                        else
                        {
                            string parent = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            entry.ExtractToFile(destPath, true);
                        }
                    }
                }
            }, token);
        }

        private static string FindSevenZipExe()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\7-Zip\7z.exe",
                @"C:\Program Files (x86)\7-Zip\7z.exe"
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return null;
        }

        private static Task RunProcessAsync(string exe, string args, CancellationToken token)
        {
            return Task.Run(() =>
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    while (p != null && !p.WaitForExit(400))
                    {
                        if (token.IsCancellationRequested)
                        {
                            try { p.Kill(); } catch { }
                            token.ThrowIfCancellationRequested();
                        }
                    }
                }
            }, token);
        }

        private static string ComputeMd5(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string FormatBytes(double bytes)
        {
            if (bytes >= 1024 * 1024 * 1024)
                return string.Format("{0:0.00} GB", bytes / (1024 * 1024 * 1024));
            if (bytes >= 1024 * 1024)
                return string.Format("{0:0.0} MB", bytes / (1024 * 1024));
            if (bytes >= 1024)
                return string.Format("{0:0.0} KB", bytes / 1024);
            return string.Format("{0:0} B", bytes);
        }
    }
}
