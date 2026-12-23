using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AstaPSLauncher.Services
{
    public class OfficialPackageFile
    {
        public string Url { get; set; }
        public string Md5 { get; set; }
        public long Size { get; set; }
        public long DecompressedSize { get; set; }
        public string Language { get; set; }
        public string DisplayLabel { get; set; }

        // Official HoYoPlay Sophon Chunk protocol fields (7.3.0+ latest builds)
        public bool IsSophonManifest { get; set; }
        public string ManifestUrl { get; set; }
        public string ChunkUrlPrefix { get; set; }
        public int ManifestCompression { get; set; }
        public int ChunkCompression { get; set; }
        public long ChunkCount { get; set; }
        public string BuildVersion { get; set; }
        public string RegionTag { get; set; }
    }

    public class OfficialGameManifest
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string Region { get; set; } // "CN" | "Global"
        public string RegionDisplay { get; set; }
        public string Version { get; set; }
        public bool IsSophonBuild { get; set; }
        public List<OfficialPackageFile> GamePackages { get; set; }
        public List<OfficialPackageFile> AudioPackages { get; set; }

        public OfficialGameManifest()
        {
            GamePackages = new List<OfficialPackageFile>();
            AudioPackages = new List<OfficialPackageFile>();
        }

        public long GetGameTotalDownloadBytes()
        {
            long sum = 0;
            foreach (OfficialPackageFile f in GamePackages) sum += f.Size;
            return sum;
        }

        public long GetGameTotalDecompressedBytes()
        {
            long sum = 0;
            foreach (OfficialPackageFile f in GamePackages) sum += f.DecompressedSize;
            return sum;
        }
    }

    public static class OfficialPackageService
    {
        // New HoYoPlay Sophon endpoints (always serves latest official version e.g. 7.3.0+)
        private const string CnBranchesUrl = "https://hyp-api.mihoyo.com/hyp/hyp-connect/api/getGameBranches?launcher_id=jGHBHlcOq1";
        private const string GlobalBranchesUrl = "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getGameBranches?launcher_id=VYTpXlbWo8";
        private const string CnSophonBuildBase = "https://api-takumi.mihoyo.com/downloader/sophon_chunk/api/getBuild";
        private const string GlobalSophonBuildBase = "https://sg-public-api.hoyoverse.com/downloader/sophon_chunk/api/getBuild";

        // Legacy archive endpoint (frozen at 5.5.0 by HoYoverse, kept only as fallback)
        private const string CnLegacyApiUrl = "https://hyp-api.mihoyo.com/hyp/hyp-connect/api/getGamePackages?launcher_id=jGHBHlcOq1";
        private const string GlobalLegacyApiUrl = "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getGamePackages?launcher_id=VYTpXlbWo8";

        public static HttpClient CreateFastHttpClient(bool preferDirect, TimeSpan timeout)
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            if (preferDirect)
            {
                handler.UseProxy = false;
            }
            else
            {
                string explicitProxy = TryReadExplicitWindowsProxy();
                if (!string.IsNullOrEmpty(explicitProxy))
                {
                    handler.UseProxy = true;
                    handler.Proxy = new WebProxy(explicitProxy);
                }
                else
                {
                    handler.UseProxy = false;
                }
            }

            HttpClient client = new HttpClient(handler, true);
            client.Timeout = timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("HoYoPlay/1.20.1.392");
            return client;
        }

        private static string TryReadExplicitWindowsProxy()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return null;
                    object enabledObj = key.GetValue("ProxyEnable");
                    int enabled = enabledObj is int ? (int)enabledObj : 0;
                    if (enabled != 1) return null;
                    string server = key.GetValue("ProxyServer") as string;
                    if (string.IsNullOrWhiteSpace(server)) return null;
                    if (server.Contains("="))
                    {
                        foreach (string part in server.Split(';'))
                        {
                            string p = part.Trim();
                            if (p.StartsWith("https=", StringComparison.OrdinalIgnoreCase))
                                return p.Substring(6).Trim();
                            if (p.StartsWith("http=", StringComparison.OrdinalIgnoreCase))
                                return p.Substring(5).Trim();
                        }
                        return null;
                    }
                    return server.Trim();
                }
            }
            catch
            {
                return null;
            }
        }

        private static readonly Dictionary<string, OfficialGameManifest> _manifestCache = new Dictionary<string, OfficialGameManifest>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _cacheLock = new object();

        public static Task<OfficialGameManifest> FetchOfficialManifestAsync(string region)
        {
            return FetchOfficialManifestAsync(region, false);
        }

        public static async Task<OfficialGameManifest> FetchOfficialManifestAsync(string region, bool forceRefresh)
        {
            bool isGlobal = string.Equals(region, "Global", StringComparison.OrdinalIgnoreCase);
            string cacheKey = isGlobal ? "Global" : "CN";
            if (!forceRefresh)
            {
                lock (_cacheLock)
                {
                    OfficialGameManifest cached;
                    if (_manifestCache.TryGetValue(cacheKey, out cached) && cached != null && cached.Success)
                        return cached;
                }
            }

            OfficialGameManifest manifest = new OfficialGameManifest();
            manifest.Region = cacheKey;
            manifest.RegionDisplay = isGlobal
                ? L10n.T("国际服官方源 (HoYoverse Sophon)", "Global Official CDN (HoYoverse Sophon)")
                : L10n.T("国服官方源 (米哈游 Sophon)", "CN Official CDN (miHoYo Sophon)");

            string targetBiz = isGlobal ? "hk4e_global" : "hk4e_cn";

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                using (HttpClient client = CreateFastHttpClient(!isGlobal, TimeSpan.FromSeconds(15)))
                {
                    // 1. Primary path: HoYoPlay Sophon getGameBranches -> getBuild (serves latest 7.3.0+)
                    OfficialGameManifest sophon = await TryFetchSophonManifestAsync(client, isGlobal, targetBiz).ConfigureAwait(false);
                    if (sophon != null && sophon.Success)
                    {
                        lock (_cacheLock) { _manifestCache[cacheKey] = sophon; }
                        return sophon;
                    }

                    // 2. Fallback: legacy getGamePackages
                    OfficialGameManifest legacy = await FetchLegacyManifestAsync(client, isGlobal, targetBiz).ConfigureAwait(false);
                    if (legacy != null && legacy.Success)
                    {
                        lock (_cacheLock) { _manifestCache[cacheKey] = legacy; }
                    }
                    return legacy;
                }
            }
            catch (Exception ex)
            {
                manifest.Success = false;
                manifest.ErrorMessage = "连接米哈游官方分发接口失败：" + ex.Message;
                return manifest;
            }
        }

        private static async Task<OfficialGameManifest> TryFetchSophonManifestAsync(HttpClient client, bool isGlobal, string targetBiz)
        {
            OfficialGameManifest manifest = new OfficialGameManifest();
            manifest.Region = isGlobal ? "Global" : "CN";
            manifest.RegionDisplay = isGlobal
                ? L10n.T("国际服官方源 (HoYoverse Sophon)", "Global Official CDN (HoYoverse Sophon)")
                : L10n.T("国服官方源 (米哈游 Sophon)", "CN Official CDN (miHoYo Sophon)");
            manifest.IsSophonBuild = true;

            try
            {
                string branchUrl = isGlobal ? GlobalBranchesUrl : CnBranchesUrl;
                string branchJson = await client.GetStringAsync(branchUrl);

                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> root = js.DeserializeObject(branchJson) as Dictionary<string, object>;
                Dictionary<string, object> data = GetDict(root, "data");
                object[] branches = GetArray(data, "game_branches");
                if (branches == null) return null;

                Dictionary<string, object> targetBranchEntry = null;
                foreach (object obj in branches)
                {
                    Dictionary<string, object> entry = obj as Dictionary<string, object>;
                    Dictionary<string, object> gameInfo = GetDict(entry, "game");
                    string biz = GetString(gameInfo, "biz");
                    if (string.Equals(biz, targetBiz, StringComparison.OrdinalIgnoreCase))
                    {
                        targetBranchEntry = entry;
                        break;
                    }
                }
                if (targetBranchEntry == null) return null;

                Dictionary<string, object> mainNode = GetDict(targetBranchEntry, "main");
                if (mainNode == null) return null;

                string packageId = GetString(mainNode, "package_id");
                string branch = GetString(mainNode, "branch");
                string password = GetString(mainNode, "password");
                string tag = GetString(mainNode, "tag");
                if (string.IsNullOrWhiteSpace(packageId)) return null;

                string buildBase = isGlobal ? GlobalSophonBuildBase : CnSophonBuildBase;
                string buildUrl = string.Format("{0}?branch={1}&package_id={2}&password={3}",
                    buildBase,
                    Uri.EscapeDataString(branch),
                    Uri.EscapeDataString(packageId),
                    Uri.EscapeDataString(password));

                string buildJson = await client.GetStringAsync(buildUrl);
                Dictionary<string, object> bRoot = js.DeserializeObject(buildJson) as Dictionary<string, object>;
                Dictionary<string, object> bData = GetDict(bRoot, "data");
                object[] manifestsArr = GetArray(bData, "manifests");
                if (manifestsArr == null || manifestsArr.Length == 0) return null;

                string version = GetString(bData, "tag");
                if (string.IsNullOrWhiteSpace(version)) version = tag;
                manifest.Version = version;

                foreach (object mo in manifestsArr)
                {
                    Dictionary<string, object> md = mo as Dictionary<string, object>;
                    if (md == null) continue;

                    string matchField = GetString(md, "matching_field");
                    Dictionary<string, object> manifestMeta = GetDict(md, "manifest");
                    Dictionary<string, object> manifestDl = GetDict(md, "manifest_download");
                    Dictionary<string, object> chunkDl = GetDict(md, "chunk_download");
                    Dictionary<string, object> stats = GetDict(md, "stats");

                    string manifestId = GetString(manifestMeta, "id");
                    string manifestPrefix = GetString(manifestDl, "url_prefix");
                    string chunkPrefix = GetString(chunkDl, "url_prefix");
                    if (string.IsNullOrWhiteSpace(manifestId) || string.IsNullOrWhiteSpace(manifestPrefix) || string.IsNullOrWhiteSpace(chunkPrefix))
                        continue;

                    OfficialPackageFile f = new OfficialPackageFile();
                    f.IsSophonManifest = true;
                    f.ManifestUrl = manifestPrefix.TrimEnd('/') + "/" + manifestId;
                    f.Url = f.ManifestUrl;
                    f.ChunkUrlPrefix = chunkPrefix;
                    f.ManifestCompression = (int)GetLong(manifestDl, "compression");
                    f.ChunkCompression = (int)GetLong(chunkDl, "compression");
                    f.Size = GetLong(stats, "compressed_size");
                    f.DecompressedSize = GetLong(stats, "uncompressed_size");
                    f.ChunkCount = GetLong(stats, "chunk_count");
                    f.BuildVersion = version;
                    f.RegionTag = manifest.Region;

                    if (string.Equals(matchField, "game", StringComparison.OrdinalIgnoreCase))
                    {
                        f.Language = string.Empty;
                        f.DisplayLabel = L10n.Tf("官方主程序 v{0}", "Official Game Client v{0}", version);
                        manifest.GamePackages.Add(f);
                    }
                    else
                    {
                        f.Language = matchField;
                        f.DisplayLabel = L10n.Tf("官方语音包 ({0})", "Official Voice-Over ({0})", FormatLangName(matchField));
                        manifest.AudioPackages.Add(f);
                    }
                }

                manifest.Success = manifest.GamePackages.Count > 0;
                return manifest;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<OfficialGameManifest> FetchLegacyManifestAsync(HttpClient client, bool isGlobal, string targetBiz)
        {
            OfficialGameManifest manifest = new OfficialGameManifest();
            manifest.Region = isGlobal ? "Global" : "CN";
            manifest.RegionDisplay = isGlobal ? "国际服官方源 (旧分卷备用)" : "国服官方源 (旧分卷备用)";
            manifest.IsSophonBuild = false;

            string url = isGlobal ? GlobalLegacyApiUrl : CnLegacyApiUrl;
            string json = await client.GetStringAsync(url);

            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null)
            {
                manifest.ErrorMessage = "官方接口返回数据格式异常。";
                return manifest;
            }

            Dictionary<string, object> data = GetDict(root, "data");
            object[] gamePackages = GetArray(data, "game_packages");
            if (gamePackages == null)
            {
                manifest.ErrorMessage = "官方接口未包含 game_packages 列表。";
                return manifest;
            }

            Dictionary<string, object> targetEntry = null;
            foreach (object obj in gamePackages)
            {
                Dictionary<string, object> pkgEntry = obj as Dictionary<string, object>;
                Dictionary<string, object> gameInfo = GetDict(pkgEntry, "game");
                string biz = GetString(gameInfo, "biz");
                if (string.Equals(biz, targetBiz, StringComparison.OrdinalIgnoreCase))
                {
                    targetEntry = pkgEntry;
                    break;
                }
            }

            if (targetEntry == null)
            {
                manifest.ErrorMessage = string.Format("官方接口中未找到 {0} 客户端包信息。", targetBiz);
                return manifest;
            }

            Dictionary<string, object> mainNode = GetDict(targetEntry, "main");
            Dictionary<string, object> majorNode = GetDict(mainNode, "major");
            if (majorNode == null)
            {
                manifest.ErrorMessage = "官方接口缺少 major 主版本资源节点。";
                return manifest;
            }

            manifest.Version = GetString(majorNode, "version");

            object[] gPkgs = GetArray(majorNode, "game_pkgs");
            if (gPkgs != null)
            {
                int idx = 0;
                foreach (object po in gPkgs)
                {
                    idx++;
                    Dictionary<string, object> pd = po as Dictionary<string, object>;
                    if (pd == null) continue;
                    OfficialPackageFile f = new OfficialPackageFile();
                    f.Url = GetString(pd, "url");
                    f.Md5 = GetString(pd, "md5");
                    f.Size = GetLong(pd, "size");
                    f.DecompressedSize = GetLong(pd, "decompressed_size");
                    f.Language = string.Empty;
                    f.DisplayLabel = string.Format("官方客户端分卷 {0}/{1}", idx, gPkgs.Length);
                    if (!string.IsNullOrWhiteSpace(f.Url))
                        manifest.GamePackages.Add(f);
                }
            }

            object[] aPkgs = GetArray(majorNode, "audio_pkgs");
            if (aPkgs != null)
            {
                foreach (object ao in aPkgs)
                {
                    Dictionary<string, object> ad = ao as Dictionary<string, object>;
                    if (ad == null) continue;
                    OfficialPackageFile f = new OfficialPackageFile();
                    f.Url = GetString(ad, "url");
                    f.Md5 = GetString(ad, "md5");
                    f.Size = GetLong(ad, "size");
                    f.DecompressedSize = GetLong(ad, "decompressed_size");
                    f.Language = GetString(ad, "language");
                    f.DisplayLabel = "官方语音包 (" + FormatLangName(f.Language) + ")";
                    if (!string.IsNullOrWhiteSpace(f.Url))
                        manifest.AudioPackages.Add(f);
                }
            }

            manifest.Success = manifest.GamePackages.Count > 0;
            if (!manifest.Success)
                manifest.ErrorMessage = "官方接口返回的分卷下载列表为空。";
            return manifest;
        }

        public static string FormatLangName(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return L10n.T("未知", "Unknown");
            string l = lang.ToLowerInvariant();
            if (l == "zh-cn") return L10n.T("中文语音", "Chinese");
            if (l == "en-us") return L10n.T("英语语音", "English");
            if (l == "ja-jp") return L10n.T("日语语音", "Japanese");
            if (l == "ko-kr") return L10n.T("韩语语音", "Korean");
            return lang;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L)
                return string.Format("{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
            if (bytes >= 1024L * 1024L)
                return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
            if (bytes >= 1024L)
                return string.Format("{0:0.0} KB", bytes / 1024.0);
            return string.Format("{0} B", bytes);
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.ContainsKey(key)) return null;
            return parent[key] as Dictionary<string, object>;
        }

        private static object[] GetArray(Dictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.ContainsKey(key)) return null;
            object val = parent[key];
            if (val is object[]) return (object[])val;
            ArrayList al = val as ArrayList;
            if (al != null) return al.ToArray();
            return null;
        }

        private static string GetString(Dictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.ContainsKey(key) || parent[key] == null) return string.Empty;
            return parent[key].ToString();
        }

        private static long GetLong(Dictionary<string, object> parent, string key)
        {
            string s = GetString(parent, key);
            long v;
            return long.TryParse(s, out v) ? v : 0L;
        }
    }
}
