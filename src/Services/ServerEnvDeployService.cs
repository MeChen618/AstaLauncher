using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using AstaPSLauncher.Models;

namespace AstaPSLauncher.Services
{
    public class GitHubJarRelease
    {
        public string TagName { get; set; }
        public string ReleaseName { get; set; }
        public string AssetName { get; set; }
        public string DownloadUrl { get; set; }
        public long SizeBytes { get; set; }
        public string PublishedAt { get; set; }
        public bool IsPrerelease { get; set; }

        public string DisplayText
        {
            get
            {
                string sizeStr = SizeBytes > 0 ? ServerEnvDeployService.FormatBytes(SizeBytes) : "?";
                string pre = IsPrerelease ? " [Pre]" : string.Empty;
                string datePart = string.IsNullOrEmpty(PublishedAt) ? string.Empty : "  ·  " + PublishedAt;
                return string.Format("{0}{1}  ·  {2} ({3}){4}", TagName, pre, AssetName, sizeStr, datePart);
            }
        }
    }

    public class EnvComponentStatus
    {
        public bool Ready { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string ResolvedPath { get; set; }
        public string VersionText { get; set; }
    }

    public class ServerEnvSnapshot
    {
        public EnvComponentStatus Java { get; set; }
        public EnvComponentStatus Mongo { get; set; }
        public EnvComponentStatus ServerJar { get; set; }
        public EnvComponentStatus Resources { get; set; }
        public EnvComponentStatus ConfigJson { get; set; }

        public bool AllCoreReady
        {
            get
            {
                return Java != null && Java.Ready &&
                       Mongo != null && Mongo.Ready &&
                       ServerJar != null && ServerJar.Ready &&
                       Resources != null && Resources.Ready &&
                       ConfigJson != null && ConfigJson.Ready;
            }
        }
    }

    public class DeployProgressInfo
    {
        public int Percent { get; set; }
        public string StageTitle { get; set; }
        public string DetailText { get; set; }
        public string LogLine { get; set; }
    }

    public class DeployOperationResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Handles GitHub AstaPS pre-compiled JAR fetching, portable Java 21 (Adoptium Temurin),
    /// portable MongoDB Community installation, AstaPS-Resource 7.3.0 downloading, and config.json setup.
    /// </summary>
    public static class ServerEnvDeployService
    {
        public const string DefaultAstaPSRepo = "MeChen618/AstaPS";
        public const string DefaultResourceRepo = "MeChen618/AstaPS-Resource";

        private const string FallbackJava21Tag = "jdk-21.0.13.1+2";
        private const string FallbackJava21Url = "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.zip";
        public const string FallbackMongoVersion = "7.0.50";
        public const string FallbackMongoUrl = "https://fastdl.mongodb.org/windows/mongodb-windows-x86_64-7.0.50.zip";

        private static HttpClient CreateApiClient(TimeSpan timeout)
        {
            HttpClient client = OfficialPackageService.CreateFastHttpClient(false, timeout);
            client.DefaultRequestHeaders.UserAgent.Clear();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AstaLauncher/1.0");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            return client;
        }

        public static string ApplyGitHubMirror(string url, string mirrorPrefix)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(mirrorPrefix))
                return url;

            string trimmedUrl = url.Trim();
            string lower = trimmedUrl.ToLowerInvariant();
            bool isGitHubDownload = lower.StartsWith("https://github.com/") ||
                                    lower.StartsWith("https://codeload.github.com/") ||
                                    lower.StartsWith("https://raw.githubusercontent.com/") ||
                                    lower.StartsWith("https://objects.githubusercontent.com/");
            if (!isGitHubDownload)
                return trimmedUrl;

            string prefix = mirrorPrefix.Trim();
            if (!prefix.EndsWith("/"))
                prefix += "/";
            return prefix + trimmedUrl;
        }

        public static string ResolveServerDirectory(LauncherConfig config, string appBaseDir)
        {
            if (config != null && !string.IsNullOrWhiteSpace(config.ServerDirectory))
                return config.ServerDirectory.Trim();
            return Path.Combine(appBaseDir, "server");
        }

        // ======================== 1. Environment Health Inspection ========================

        public static ServerEnvSnapshot InspectEnvironment(LauncherConfig config, string appBaseDir)
        {
            ServerEnvSnapshot snap = new ServerEnvSnapshot();
            string serverDir = ResolveServerDirectory(config, appBaseDir);

            snap.Java = InspectJava(config, appBaseDir);
            snap.Mongo = InspectMongo(config, appBaseDir);
            snap.ServerJar = InspectServerJar(config, serverDir);
            snap.Resources = InspectResources(serverDir);
            snap.ConfigJson = InspectConfigJson(serverDir);
            return snap;
        }

        private static EnvComponentStatus InspectJava(LauncherConfig config, string appBaseDir)
        {
            EnvComponentStatus st = new EnvComponentStatus { Title = "Java 21 (JRE)" };
            List<string> candidates = new List<string>();

            string portableJava = Path.Combine(appBaseDir, "runtime", "java", "bin", "java.exe");
            if (config != null && !string.IsNullOrWhiteSpace(config.JavaPath))
                candidates.Add(config.JavaPath.Trim());
            if (!candidates.Contains(portableJava))
                candidates.Add(portableJava);
            if (!candidates.Contains("java"))
                candidates.Add("java");

            string detectedVer = null;
            int major = 0;
            string foundPath = null;

            foreach (string cand in candidates)
            {
                bool isBare = string.Equals(cand, "java", StringComparison.OrdinalIgnoreCase);
                if (!isBare && !File.Exists(cand)) continue;

                string verLine;
                int parsedMajor = ProbeJavaMajorVersion(cand, out verLine);
                if (parsedMajor > 0)
                {
                    foundPath = cand;
                    detectedVer = verLine;
                    major = parsedMajor;
                    if (parsedMajor >= 21) break;
                }
            }

            if (major >= 21)
            {
                st.Ready = true;
                st.ResolvedPath = foundPath;
                st.VersionText = detectedVer;
                bool isPortable = !string.IsNullOrEmpty(foundPath) &&
                                  foundPath.IndexOf(Path.Combine("runtime", "java"), StringComparison.OrdinalIgnoreCase) >= 0;
                st.Detail = isPortable
                    ? L10n.Tf("已就绪 · 便携版 Java {0} ({1})", "Ready · Portable Java {0} ({1})", major, detectedVer)
                    : L10n.Tf("已就绪 · Java {0} ({1})", "Ready · Java {0} ({1})", major, detectedVer);
            }
            else if (major > 0)
            {
                st.Ready = false;
                st.ResolvedPath = foundPath;
                st.VersionText = detectedVer;
                st.Detail = L10n.Tf("版本过低 (检测到 Java {0}，AstaPS 需要 Java 21+)", "Outdated (found Java {0}, AstaPS requires Java 21+)", major);
            }
            else
            {
                st.Ready = false;
                st.Detail = L10n.T("未安装 · 可一键自动下载配置 Adoptium JRE 21", "Missing · One-click portable Adoptium JRE 21 install");
            }
            return st;
        }

        private static int ProbeJavaMajorVersion(string javaExe, out string versionStr)
        {
            versionStr = string.Empty;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = javaExe;
                psi.Arguments = "-version";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardOutput = true;

                using (Process p = Process.Start(psi))
                {
                    if (p == null) return 0;
                    string err = p.StandardError.ReadToEnd();
                    string std = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2500);

                    string text = string.IsNullOrWhiteSpace(err) ? std : err;
                    Match m = Regex.Match(text, "version\\s+\"([0-9]+)(?:\\.([0-9]+))?(?:\\.([0-9_\\.]+))?\"");
                    if (m.Success)
                    {
                        int first = 0;
                        int second = 0;
                        int.TryParse(m.Groups[1].Value, out first);
                        int.TryParse(m.Groups[2].Value, out second);
                        versionStr = m.Groups[1].Value +
                                     (m.Groups[2].Success ? "." + m.Groups[2].Value : string.Empty) +
                                     (m.Groups[3].Success ? "." + m.Groups[3].Value : string.Empty);
                        return first == 1 ? second : first;
                    }
                }
            }
            catch { }
            return 0;
        }

        public static string ResolveMongoExecutable(LauncherConfig config, string appBaseDir)
        {
            if (config != null && !string.IsNullOrWhiteSpace(config.MongoExePath) && File.Exists(config.MongoExePath))
                return config.MongoExePath;

            if (!string.IsNullOrWhiteSpace(appBaseDir))
            {
                string portableMongo = Path.Combine(appBaseDir, "runtime", "mongodb", "bin", "mongod.exe");
                if (File.Exists(portableMongo))
                    return portableMongo;
            }

            // Probe common Windows MongoDB installation paths (newest version first)
            string[] roots = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MongoDB", "Server"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MongoDB", "Server")
            };
            foreach (string mongoRoot in roots)
            {
                if (string.IsNullOrWhiteSpace(mongoRoot) || !Directory.Exists(mongoRoot))
                    continue;
                try
                {
                    string[] vers = Directory.GetDirectories(mongoRoot);
                    Array.Sort(vers, CompareMongoVersionDirsDesc);
                    foreach (string verDir in vers)
                    {
                        string candidate = Path.Combine(verDir, "bin", "mongod.exe");
                        if (File.Exists(candidate))
                            return candidate;
                    }
                }
                catch { }
            }

            // Fallback: check PATH for mongod.exe
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrWhiteSpace(pathEnv))
                {
                    foreach (string rawDir in pathEnv.Split(Path.PathSeparator))
                    {
                        string dir = (rawDir ?? string.Empty).Trim().Trim('"');
                        if (string.IsNullOrEmpty(dir)) continue;
                        string candidate = Path.Combine(dir, "mongod.exe");
                        if (File.Exists(candidate))
                            return candidate;
                    }
                }
            }
            catch { }

            return null;
        }

        private static int CompareMongoVersionDirsDesc(string a, string b)
        {
            string na = Path.GetFileName(a) ?? string.Empty;
            string nb = Path.GetFileName(b) ?? string.Empty;
            Version va;
            Version vb;
            bool okA = Version.TryParse(na, out va);
            bool okB = Version.TryParse(nb, out vb);
            if (okA && okB) return vb.CompareTo(va);
            if (okA) return -1;
            if (okB) return 1;
            return string.Compare(nb, na, StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildDefaultMongoArgs(string appBaseDir)
        {
            string baseDir = string.IsNullOrWhiteSpace(appBaseDir) ? AppDomain.CurrentDomain.BaseDirectory : appBaseDir;
            string mongoDataDir = Path.Combine(baseDir, "runtime", "mongodb", "data").TrimEnd('\\', '/');
            try { Directory.CreateDirectory(mongoDataDir); } catch { }
            return string.Format("--dbpath \"{0}\" --bind_ip 127.0.0.1 --port 27017", mongoDataDir);
        }

        public static bool TryAutoWireMongo(LauncherConfig config, string appBaseDir)
        {
            if (config == null) return false;
            bool changed = false;

            bool hasValidConfiguredExe = !string.IsNullOrWhiteSpace(config.MongoExePath) && File.Exists(config.MongoExePath);
            if (!hasValidConfiguredExe)
            {
                string resolved = ResolveMongoExecutable(config, appBaseDir);
                if (!string.IsNullOrEmpty(resolved))
                {
                    config.MongoExePath = resolved;
                    config.EnableMongoAutoStart = true;
                    if (string.IsNullOrWhiteSpace(config.MongoArgs))
                        config.MongoArgs = BuildDefaultMongoArgs(appBaseDir);
                    changed = true;
                }
            }
            else if (config.EnableMongoAutoStart && string.IsNullOrWhiteSpace(config.MongoArgs))
            {
                config.MongoArgs = BuildDefaultMongoArgs(appBaseDir);
                changed = true;
            }

            return changed;
        }

        private static EnvComponentStatus InspectMongo(LauncherConfig config, string appBaseDir)
        {
            EnvComponentStatus st = new EnvComponentStatus { Title = "MongoDB" };
            string resolved = ResolveMongoExecutable(config, appBaseDir);
            string mongoHost;
            int mongoPort;
            ServerManager.ResolveMongoEndpoint(config != null ? config.MongoArgs : null, resolved, appBaseDir, out mongoHost, out mongoPort);
            string mongoEndpoint = ServerManager.FormatHostPort(mongoHost, mongoPort);
            bool portOpen = ServerManager.IsTcpPortOpen(mongoHost, mongoPort, 150);

            if (!string.IsNullOrEmpty(resolved))
            {
                st.Ready = true;
                st.ResolvedPath = resolved;
                bool isPortable = resolved.IndexOf(Path.Combine("runtime", "mongodb"), StringComparison.OrdinalIgnoreCase) >= 0;
                bool explicitlyDisabled = config != null && !config.EnableMongoAutoStart &&
                                          !string.IsNullOrWhiteSpace(config.MongoExePath) && File.Exists(config.MongoExePath);
                string runSuffix;
                if (portOpen)
                    runSuffix = L10n.Tf(" · {0} 运行中", " · {0} running", mongoPort);
                else if (explicitlyDisabled)
                    runSuffix = L10n.T(" · 自动拉起已关闭", " · auto-start disabled");
                else
                    runSuffix = L10n.T(" · 启动服务端时自动拉起", " · auto-starts with server");

                st.Detail = (isPortable ? L10n.T("已就绪 · 便携版 MongoDB", "Ready · Portable MongoDB") : L10n.T("已就绪 · 本机 MongoDB", "Ready · Local MongoDB")) + runSuffix;
            }
            else if (portOpen)
            {
                st.Ready = true;
                st.Detail = L10n.Tf("已就绪 · 外部 MongoDB 正在监听 {0}", "Ready · External MongoDB listening on {0}", mongoEndpoint);
            }
            else
            {
                st.Ready = false;
                st.Detail = L10n.T("未安装 · 可一键下载便携版 MongoDB 7.0 LTS 并自动配置", "Missing · One-click portable MongoDB 7.0 LTS setup");
            }
            return st;
        }

        private static EnvComponentStatus InspectServerJar(LauncherConfig config, string serverDir)
        {
            EnvComponentStatus st = new EnvComponentStatus { Title = L10n.T("AstaPS 服务端 JAR", "AstaPS Server JAR") };
            string jarPath = null;

            if (config != null && !string.IsNullOrWhiteSpace(config.ServerJarPath) && File.Exists(config.ServerJarPath))
            {
                jarPath = config.ServerJarPath;
            }
            else if (Directory.Exists(serverDir))
            {
                string[] jars = Directory.GetFiles(serverDir, "*.jar");
                if (jars.Length > 0)
                {
                    // Pick most recently modified jar
                    DateTime newest = DateTime.MinValue;
                    foreach (string j in jars)
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(j);
                        if (wt > newest)
                        {
                            newest = wt;
                            jarPath = j;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(jarPath) && File.Exists(jarPath))
            {
                FileInfo fi = new FileInfo(jarPath);
                st.Ready = true;
                st.ResolvedPath = jarPath;
                string tag = (config != null && !string.IsNullOrWhiteSpace(config.InstalledServerTag))
                    ? " [" + config.InstalledServerTag + "]"
                    : string.Empty;
                st.VersionText = tag.Trim();
                st.Detail = L10n.Tf("已就绪 · {0}{1} ({2})", "Ready · {0}{1} ({2})", fi.Name, tag, FormatBytes(fi.Length));
            }
            else
            {
                st.Ready = false;
                st.Detail = L10n.T("未安装 · 请从上方 GitHub 发行版列表一键拉取编译好的 JAR", "Missing · Pull a compiled JAR from GitHub Releases above");
            }
            return st;
        }

        private static EnvComponentStatus InspectResources(string serverDir)
        {
            EnvComponentStatus st = new EnvComponentStatus { Title = L10n.T("7.3.0 资源包 (Resources)", "7.3.0 Resources") };
            string resZip = Path.Combine(serverDir, "resources.zip");
            string resBinDir = Path.Combine(serverDir, "resources", "BinOutput");

            if (File.Exists(resZip) && new FileInfo(resZip).Length > 10 * 1024 * 1024)
            {
                FileInfo fi = new FileInfo(resZip);
                st.Ready = true;
                st.ResolvedPath = resZip;
                st.Detail = L10n.Tf("已就绪 · resources.zip ({0})", "Ready · resources.zip ({0})", FormatBytes(fi.Length));
            }
            else if (Directory.Exists(resBinDir))
            {
                st.Ready = true;
                st.ResolvedPath = Path.Combine(serverDir, "resources");
                st.Detail = L10n.T("已就绪 · 已解压 resources/ 目录", "Ready · Extracted resources/ folder");
            }
            else
            {
                st.Ready = false;
                st.Detail = L10n.T("未下载 · 可直接从 GitHub 拉取 AstaPS-Resource 7.3.0", "Missing · Download AstaPS-Resource 7.3.0 from GitHub");
            }
            return st;
        }

        private static EnvComponentStatus InspectConfigJson(string serverDir)
        {
            EnvComponentStatus st = new EnvComponentStatus { Title = L10n.T("服务端配置 (config.json)", "Server Config (config.json)") };
            string cfgPath = Path.Combine(serverDir, "config.json");
            if (File.Exists(cfgPath))
            {
                st.Ready = true;
                st.ResolvedPath = cfgPath;
                st.Detail = L10n.T("已就绪 · 端口 8088 / 22101 · 自动注册与权限就绪", "Ready · Ports 8088 / 22101 · Auto-register & permissions ready");
            }
            else
            {
                st.Ready = false;
                st.Detail = L10n.T("未初始化 · 点击「一键配置环境」自动生成开箱即用配置", "Not initialized · Click Auto-Configure to generate ready-to-run config");
            }
            return st;
        }

        // ======================== 2. Live API Queries ========================

        public static async Task<List<GitHubJarRelease>> FetchAstaPSReleasesAsync(string repoSlug, CancellationToken ct)
        {
            string slug = string.IsNullOrWhiteSpace(repoSlug) ? DefaultAstaPSRepo : repoSlug.Trim().Trim('/');
            string apiUrl = string.Format("https://api.github.com/repos/{0}/releases?per_page=15", slug);

            List<GitHubJarRelease> list = new List<GitHubJarRelease>();
            using (HttpClient client = CreateApiClient(TimeSpan.FromSeconds(20)))
            {
                using (HttpResponseMessage resp = await client.GetAsync(apiUrl, ct).ConfigureAwait(false))
                {
                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(string.Format("GitHub API HTTP {0}: {1}", (int)resp.StatusCode, resp.ReasonPhrase));
                    }

                    JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
                    object parsed = ser.DeserializeObject(json);
                    object[] releases = parsed as object[];
                    if (releases == null) return list;

                    foreach (object itemObj in releases)
                    {
                        Dictionary<string, object> rel = itemObj as Dictionary<string, object>;
                        if (rel == null) continue;

                        string tag = GetStr(rel, "tag_name");
                        string name = GetStr(rel, "name");
                        bool pre = GetBool(rel, "prerelease");
                        string pubRaw = GetStr(rel, "published_at");
                        string pubFmt = FormatIsoDate(pubRaw);

                        object[] assets = rel.ContainsKey("assets") ? rel["assets"] as object[] : null;
                        if (assets == null || assets.Length == 0) continue;

                        Dictionary<string, object> bestAsset = null;
                        foreach (object aObj in assets)
                        {
                            Dictionary<string, object> a = aObj as Dictionary<string, object>;
                            if (a == null) continue;
                            string aName = GetStr(a, "name");
                            if (!aName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) continue;
                            if (aName.IndexOf("sources", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                aName.IndexOf("javadoc", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                            if (bestAsset == null)
                            {
                                bestAsset = a;
                            }
                            else if (aName.Equals("grasscutter.jar", StringComparison.OrdinalIgnoreCase) ||
                                     aName.IndexOf("astaps", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                bestAsset = a;
                            }
                        }

                        if (bestAsset != null)
                        {
                            GitHubJarRelease entry = new GitHubJarRelease();
                            entry.TagName = string.IsNullOrEmpty(tag) ? name : tag;
                            entry.ReleaseName = string.IsNullOrEmpty(name) ? tag : name;
                            entry.AssetName = GetStr(bestAsset, "name");
                            entry.DownloadUrl = GetStr(bestAsset, "browser_download_url");
                            entry.SizeBytes = GetLong(bestAsset, "size");
                            entry.PublishedAt = pubFmt;
                            entry.IsPrerelease = pre;
                            list.Add(entry);
                        }
                    }
                }
            }
            return list;
        }

        public static async Task<Tuple<string, string, long>> ResolveLatestJava21Async(CancellationToken ct)
        {
            const string apiUrl = "https://api.adoptium.net/v3/assets/latest/21/hotspot?architecture=x64&image_type=jre&os=windows";
            try
            {
                using (HttpClient client = CreateApiClient(TimeSpan.FromSeconds(15)))
                {
                    string json = await client.GetStringAsync(apiUrl).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();

                    JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                    object[] items = ser.DeserializeObject(json) as object[];
                    if (items != null)
                    {
                        foreach (object obj in items)
                        {
                            Dictionary<string, object> d = obj as Dictionary<string, object>;
                            if (d == null) continue;
                            string relName = GetStr(d, "release_name");
                            Dictionary<string, object> bin = d.ContainsKey("binary") ? d["binary"] as Dictionary<string, object> : null;
                            Dictionary<string, object> pkg = (bin != null && bin.ContainsKey("package")) ? bin["package"] as Dictionary<string, object> : null;
                            if (pkg != null)
                            {
                                string link = GetStr(pkg, "link");
                                long size = GetLong(pkg, "size");
                                if (!string.IsNullOrEmpty(link) && link.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    return Tuple.Create(relName, link, size);
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            return Tuple.Create(FallbackJava21Tag, FallbackJava21Url, 49108427L);
        }

        public static Tuple<string, string> SelectCompatibleMongoRelease(string currentJson)
        {
            if (string.IsNullOrWhiteSpace(currentJson))
                return Tuple.Create(FallbackMongoVersion, FallbackMongoUrl);

            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
                Dictionary<string, object> root = ser.DeserializeObject(currentJson) as Dictionary<string, object>;
                object[] versions = (root != null && root.ContainsKey("versions")) ? root["versions"] as object[] : null;
                if (versions != null)
                {
                    Version bestVersion = null;
                    string bestVerStr = null;
                    string bestUrl = null;

                    foreach (object vObj in versions)
                    {
                        Dictionary<string, object> v = vObj as Dictionary<string, object>;
                        if (v == null || !GetBool(v, "production_release")) continue;

                        string verStr = GetStr(v, "version").Trim();
                        Version parsedVer;
                        if (!TryParseStableMongoVersion(verStr, out parsedVer)) continue;
                        if (parsedVer.Major != 7 || parsedVer.Minor != 0) continue;

                        object[] downloads = v.ContainsKey("downloads") ? v["downloads"] as object[] : null;
                        if (downloads == null) continue;

                        foreach (object dObj in downloads)
                        {
                            Dictionary<string, object> dl = dObj as Dictionary<string, object>;
                            if (dl == null) continue;
                            string target = GetStr(dl, "target");
                            string arch = GetStr(dl, "arch");
                            string edition = GetStr(dl, "edition");
                            if (!target.Equals("windows", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!arch.Equals("x86_64", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!edition.Equals("base", StringComparison.OrdinalIgnoreCase)) continue;

                            Dictionary<string, object> archive = dl.ContainsKey("archive") ? dl["archive"] as Dictionary<string, object> : null;
                            string zipUrl = archive != null ? GetStr(archive, "url").Trim() : string.Empty;
                            if (string.IsNullOrEmpty(zipUrl) || !zipUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;

                            if (bestVersion == null || parsedVer.CompareTo(bestVersion) > 0)
                            {
                                bestVersion = parsedVer;
                                bestVerStr = verStr;
                                bestUrl = zipUrl;
                            }
                            break;
                        }
                    }

                    if (!string.IsNullOrEmpty(bestUrl))
                        return Tuple.Create(bestVerStr, bestUrl);
                }
            }
            catch { }

            return Tuple.Create(FallbackMongoVersion, FallbackMongoUrl);
        }

        private static bool TryParseStableMongoVersion(string versionStr, out Version version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(versionStr))
                return false;

            Match m = Regex.Match(versionStr.Trim(), "^([0-9]+)\\.([0-9]+)\\.([0-9]+)$");
            if (!m.Success)
                return false;

            return Version.TryParse(m.Value, out version);
        }

        public static Version ParseMongodVersionOutput(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
                return null;

            Match m = Regex.Match(output, "db\\s+version\\s+v?([0-9]+\\.[0-9]+\\.[0-9]+)", RegexOptions.IgnoreCase);
            if (!m.Success)
                return null;

            Version parsed;
            return Version.TryParse(m.Groups[1].Value, out parsed) ? parsed : null;
        }

        private static async Task<Version> ProbeMongodVersionAsync(string mongodExe, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(mongodExe) || !File.Exists(mongodExe))
                return null;

            Process p = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = mongodExe;
                psi.Arguments = "--version";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                p = Process.Start(psi);
                if (p == null) return null;

                Task<string> stdTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();
                Task readBoth = Task.WhenAll(stdTask, errTask);

                using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    Task delayTask = Task.Delay(2500, linked.Token);
                    Task completed = await Task.WhenAny(readBoth, delayTask).ConfigureAwait(false);
                    if (completed != readBoth)
                    {
                        try { if (!p.HasExited) p.Kill(); } catch { }
                        ct.ThrowIfCancellationRequested();
                        return null;
                    }
                    linked.Cancel();
                }

                string std = stdTask.Result;
                string err = errTask.Result;
                return ParseMongodVersionOutput(string.IsNullOrWhiteSpace(std) ? err : std);
            }
            catch (OperationCanceledException)
            {
                try { if (p != null && !p.HasExited) p.Kill(); } catch { }
                ct.ThrowIfCancellationRequested();
                return null;
            }
            catch
            {
                try { if (p != null && !p.HasExited) p.Kill(); } catch { }
                return null;
            }
            finally
            {
                if (p != null)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        public static bool HasInitializedMongoData(string dataDir)
        {
            if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
                return false;

            try
            {
                if (File.Exists(Path.Combine(dataDir, "WiredTiger")) ||
                    File.Exists(Path.Combine(dataDir, "storage.bson")))
                {
                    return true;
                }
                string[] wtFiles = Directory.GetFiles(dataDir, "*.wt");
                return wtFiles != null && wtFiles.Length > 0;
            }
            catch { }

            return false;
        }

        public static bool IsUnsafeInPlaceMongoDowngrade(Version existingVersion, Version targetVersion, string dataDir)
        {
            if (!HasInitializedMongoData(dataDir))
                return false;
            if (existingVersion == null || targetVersion == null)
                return true;
            return existingVersion.Major > targetVersion.Major;
        }

        public static async Task<Tuple<string, string>> ResolveLatestMongoDbAsync(CancellationToken ct)
        {
            return await ResolveLatestMongoDbFromUrlAsync("https://downloads.mongodb.org/current.json", TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
        }

        public static async Task<Tuple<string, string>> ResolveLatestMongoDbFromUrlAsync(string apiUrl, TimeSpan timeout, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using (HttpClient client = CreateApiClient(timeout))
                using (HttpResponseMessage resp = await client.GetAsync(apiUrl, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    return SelectCompatibleMongoRelease(json);
                }
            }
            catch (OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
            }
            catch { }

            return Tuple.Create(FallbackMongoVersion, FallbackMongoUrl);
        }

        // ======================== 3. Component Installers ========================

        public static async Task<DeployOperationResult> DownloadAstaPSJarAsync(
            LauncherConfig config,
            string appBaseDir,
            GitHubJarRelease release,
            string mirrorPrefix,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            if (release == null || string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                return new DeployOperationResult { Success = false, Message = L10n.T("未选择有效的 GitHub 发行版。", "No valid GitHub release selected.") };
            }

            try
            {
                string serverDir = ResolveServerDirectory(config, appBaseDir);
                Directory.CreateDirectory(serverDir);

                string safeTag = Regex.Replace(release.TagName ?? "latest", "[^a-zA-Z0-9._-]", "_");
                string jarFileName = string.Format("AstaPS-{0}.jar", safeTag);
                string finalJarPath = Path.Combine(serverDir, jarFileName);
                string partPath = finalJarPath + ".part";

                string effectiveUrl = ApplyGitHubMirror(release.DownloadUrl, mirrorPrefix);
                Report(progress, 2, L10n.Tf("正在拉取 AstaPS {0}", "Pulling AstaPS {0}", release.TagName),
                    effectiveUrl,
                    L10n.Tf("[AstaPS] 开始下载 {0} ({1}) -> {2}", "[AstaPS] Downloading {0} ({1}) -> {2}", release.AssetName, release.TagName, jarFileName));

                await DownloadFileStreamingAsync(
                    effectiveUrl,
                    partPath,
                    release.SizeBytes,
                    L10n.Tf("下载 AstaPS {0} JAR", "Downloading AstaPS {0} JAR", release.TagName),
                    progress,
                    ct).ConfigureAwait(false);

                if (File.Exists(finalJarPath))
                {
                    try { File.Delete(finalJarPath); }
                    catch
                    {
                        string bak = finalJarPath + ".old";
                        if (File.Exists(bak)) File.Delete(bak);
                        File.Move(finalJarPath, bak);
                    }
                }
                File.Move(partPath, finalJarPath);

                config.ServerStartMode = "Jar";
                config.ServerDirectory = serverDir;
                config.ServerJarPath = finalJarPath;
                config.InstalledServerTag = release.TagName;

                string okMsg = L10n.Tf("已拉取 AstaPS {0} 并绑定至 {1}", "Pulled AstaPS {0} and bound to {1}", release.TagName, jarFileName);
                Report(progress, 100, L10n.T("AstaPS JAR 拉取完成", "AstaPS JAR Ready"), okMsg, "[AstaPS] " + okMsg);
                return new DeployOperationResult { Success = true, Message = okMsg };
            }
            catch (OperationCanceledException)
            {
                return new DeployOperationResult { Success = false, Cancelled = true, Message = L10n.T("已取消下载 AstaPS JAR。", "AstaPS JAR download cancelled.") };
            }
            catch (Exception ex)
            {
                return new DeployOperationResult { Success = false, Message = L10n.Tf("拉取 AstaPS JAR 失败：{0}", "Failed to pull AstaPS JAR: {0}", ex.Message) };
            }
        }

        public static async Task<DeployOperationResult> InstallPortableJava21Async(
            LauncherConfig config,
            string appBaseDir,
            string mirrorPrefix,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            string tempZip = Path.Combine(appBaseDir, "runtime", "_dl_java21.zip");
            string extractDir = Path.Combine(appBaseDir, "runtime", "java_new");
            string targetDir = Path.Combine(appBaseDir, "runtime", "java");

            try
            {
                Directory.CreateDirectory(Path.Combine(appBaseDir, "runtime"));
                Report(progress, 2, L10n.T("正在解析最新 Adoptium Java 21...", "Resolving latest Adoptium Java 21..."),
                    "api.adoptium.net",
                    L10n.T("[Java 21] 正在查询 Adoptium Temurin 21 (Windows x64 JRE) 最新版本...", "[Java 21] Querying latest Adoptium Temurin 21 (Windows x64 JRE)..."));

                Tuple<string, string, long> info = await ResolveLatestJava21Async(ct).ConfigureAwait(false);
                string url = ApplyGitHubMirror(info.Item2, mirrorPrefix);

                Report(progress, 5, L10n.Tf("正在下载 Java 21 ({0})", "Downloading Java 21 ({0})", info.Item1),
                    url,
                    L10n.Tf("[Java 21] 下载地址: {0}", "[Java 21] Download URL: {0}", url));

                await DownloadFileStreamingAsync(
                    url,
                    tempZip,
                    info.Item3,
                    L10n.Tf("下载便携版 Java 21 ({0})", "Downloading Portable Java 21 ({0})", info.Item1),
                    progress,
                    ct,
                    5,
                    80).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                Report(progress, 82, L10n.T("正在解压便携版 Java 21...", "Extracting Portable Java 21..."),
                    targetDir,
                    L10n.T("[Java 21] 下载完成，正在解压至 runtime\\java ...", "[Java 21] Download complete. Extracting to runtime\\java ..."));

                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                Directory.CreateDirectory(extractDir);
                ExtractZipFlattenTopDir(tempZip, extractDir, ct);

                string extractedJavaExe = Path.Combine(extractDir, "bin", "java.exe");
                if (!File.Exists(extractedJavaExe))
                    throw new InvalidOperationException(L10n.T("解压后的压缩包中未找到 bin\\java.exe。", "bin\\java.exe not found in extracted archive."));

                if (Directory.Exists(targetDir))
                {
                    try { Directory.Delete(targetDir, true); }
                    catch
                    {
                        string oldDir = targetDir + "_old_" + DateTime.Now.Ticks;
                        Directory.Move(targetDir, oldDir);
                    }
                }
                Directory.Move(extractDir, targetDir);
                TryDeleteFile(tempZip);

                string finalJavaExe = Path.Combine(targetDir, "bin", "java.exe");
                config.JavaPath = finalJavaExe;

                string okMsg = L10n.Tf("便携版 Java 21 ({0}) 已部署完成并自动写入启动器配置。", "Portable Java 21 ({0}) installed and configured.", info.Item1);
                Report(progress, 100, L10n.T("Java 21 部署完成", "Java 21 Ready"), finalJavaExe, "[Java 21] " + okMsg);
                return new DeployOperationResult { Success = true, Message = okMsg };
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(tempZip);
                return new DeployOperationResult { Success = false, Cancelled = true, Message = L10n.T("已取消安装 Java 21。", "Java 21 installation cancelled.") };
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempZip);
                return new DeployOperationResult { Success = false, Message = L10n.Tf("部署 Java 21 失败：{0}", "Failed to install Java 21: {0}", ex.Message) };
            }
        }

        public static async Task<DeployOperationResult> InstallPortableMongoDbAsync(
            LauncherConfig config,
            string appBaseDir,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            string tempZip = Path.Combine(appBaseDir, "runtime", "_dl_mongodb.zip");
            string mongoRoot = Path.Combine(appBaseDir, "runtime", "mongodb");
            string binDir = Path.Combine(mongoRoot, "bin");
            string dataDir = Path.Combine(mongoRoot, "data");

            try
            {
                Directory.CreateDirectory(binDir);
                Directory.CreateDirectory(dataDir);

                Report(progress, 2, L10n.T("正在解析最新 MongoDB 7.0 LTS 便携版...", "Resolving latest MongoDB 7.0 LTS..."),
                    "downloads.mongodb.org",
                    L10n.T("[MongoDB] 正在查询官方 Windows x64 7.0 LTS 便携压缩包版本...", "[MongoDB] Querying official Windows x64 7.0 LTS portable zip..."));

                Tuple<string, string> info = await ResolveLatestMongoDbAsync(ct).ConfigureAwait(false);

                string existingMongod = Path.Combine(binDir, "mongod.exe");
                if (HasInitializedMongoData(dataDir) && File.Exists(existingMongod))
                {
                    Version existingVer = await ProbeMongodVersionAsync(existingMongod, ct).ConfigureAwait(false);
                    Version targetVer;
                    TryParseStableMongoVersion(info.Item1, out targetVer);
                    if (IsUnsafeInPlaceMongoDowngrade(existingVer, targetVer, dataDir))
                    {
                        string blockMsg = existingVer != null
                            ? L10n.Tf(
                                "检测到现有便携版 MongoDB {0} 且数据目录 ({1}) 已有数据库文件，MongoDB {2} 无法直接降级打开高版本数据。已保留原版本与配置；如需改用 {2}，请先备份并移出或清空该数据目录后重试。",
                                "Detected existing portable MongoDB {0} with initialized database files in ({1}). MongoDB {2} cannot open newer-major data directories in place. Your existing installation was kept untouched; back up and move or clear that data directory first if you want a clean {2} install.",
                                existingVer.ToString(), dataDir, info.Item1)
                            : L10n.Tf(
                                "检测到数据目录 ({0}) 已有初始化的 MongoDB 数据库文件，但无法在超时内确认现有 mongod.exe 版本。为避免不兼容降级导致数据库无法启动，已保留原安装与配置；请确认现有版本，或先备份并移出该数据目录后重试。",
                                "Detected initialized MongoDB database files in ({0}), but could not verify the existing mongod.exe version before timeout. To avoid an incompatible downgrade, your existing installation was kept untouched; confirm your current version or back up and move that data directory first before installing MongoDB {1}.",
                                dataDir, info.Item1);
                        Report(progress, 0, L10n.T("已阻止不兼容的原地降级", "Blocked Unsafe In-Place Downgrade"), dataDir, "[MongoDB] " + blockMsg);
                        return new DeployOperationResult { Success = false, Message = blockMsg };
                    }
                }

                Report(progress, 5, L10n.Tf("正在下载 MongoDB {0}", "Downloading MongoDB {0}", info.Item1),
                    info.Item2,
                    L10n.Tf("[MongoDB] 开始下载 MongoDB {0}: {1}", "[MongoDB] Downloading MongoDB {0}: {1}", info.Item1, info.Item2));

                await DownloadFileStreamingAsync(
                    info.Item2,
                    tempZip,
                    0,
                    L10n.Tf("下载便携版 MongoDB {0}", "Downloading Portable MongoDB {0}", info.Item1),
                    progress,
                    ct,
                    5,
                    82).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                Report(progress, 84, L10n.T("正在提取 mongod.exe 及运行库...", "Extracting mongod.exe & runtime files..."),
                    binDir,
                    L10n.T("[MongoDB] 正在提取 bin\\ 核心文件至 runtime\\mongodb\\bin ...", "[MongoDB] Extracting bin\\ binaries to runtime\\mongodb\\bin ..."));

                int extracted = 0;
                using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string norm = entry.FullName.Replace('\\', '/');
                        int binIdx = norm.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase);
                        if (binIdx < 0) continue;

                        string fileName = Path.GetFileName(norm);
                        if (fileName.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) continue;

                        string dest = Path.Combine(binDir, fileName);
                        string tmpOut = dest + ".new";
                        entry.ExtractToFile(tmpOut, true);
                        try
                        {
                            if (File.Exists(dest)) File.Delete(dest);
                            File.Move(tmpOut, dest);
                        }
                        catch
                        {
                            TryDeleteFile(tmpOut);
                        }
                        extracted++;
                    }
                }
                TryDeleteFile(tempZip);

                string mongodExe = Path.Combine(binDir, "mongod.exe");
                if (!File.Exists(mongodExe))
                    throw new InvalidOperationException(L10n.T("压缩包中未找到 mongod.exe。", "mongod.exe not found in archive."));

                config.EnableMongoAutoStart = true;
                config.MongoExePath = mongodExe;
                config.MongoArgs = string.Format("--dbpath \"{0}\" --bind_ip 127.0.0.1 --port 27017", dataDir);

                string okMsg = L10n.Tf("MongoDB {0} 已便携部署 ({1} 个文件) 并开启随服务端自动拉起。", "MongoDB {0} installed ({1} files) with auto-start enabled.", info.Item1, extracted);
                Report(progress, 100, L10n.T("MongoDB 部署完成", "MongoDB Ready"), mongodExe, "[MongoDB] " + okMsg);
                return new DeployOperationResult { Success = true, Message = okMsg };
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(tempZip);
                return new DeployOperationResult { Success = false, Cancelled = true, Message = L10n.T("已取消安装 MongoDB。", "MongoDB installation cancelled.") };
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempZip);
                return new DeployOperationResult { Success = false, Message = L10n.Tf("部署 MongoDB 失败：{0}", "Failed to install MongoDB: {0}", ex.Message) };
            }
        }

        public static async Task<DeployOperationResult> DownloadAstaPSResourcesAsync(
            LauncherConfig config,
            string appBaseDir,
            string resourceRepoSlug,
            string mirrorPrefix,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            string serverDir = ResolveServerDirectory(config, appBaseDir);
            string targetZip = Path.Combine(serverDir, "resources.zip");
            string partPath = targetZip + ".part";

            try
            {
                Directory.CreateDirectory(serverDir);
                string slug = string.IsNullOrWhiteSpace(resourceRepoSlug) ? DefaultResourceRepo : resourceRepoSlug.Trim().Trim('/');
                string rawUrl = string.Format("https://github.com/{0}/archive/refs/heads/main.zip", slug);
                string url = ApplyGitHubMirror(rawUrl, mirrorPrefix);

                Report(progress, 2, L10n.T("正在拉取 7.3.0 资源包 (AstaPS-Resource)...", "Downloading 7.3.0 Resources (AstaPS-Resource)..."),
                    url,
                    L10n.Tf("[Resources] 正在流式下载 {0} -> server\\resources.zip (约 480 MB，支持直读无需解压)...", "[Resources] Streaming {0} -> server\\resources.zip (~480 MB, read directly without extraction)...", slug));

                await DownloadFileStreamingAsync(
                    url,
                    partPath,
                    500L * 1024 * 1024, // estimated size if GitHub omits Content-Length
                    L10n.T("下载 AstaPS-Resource 7.3.0 资源包", "Downloading AstaPS-Resource 7.3.0"),
                    progress,
                    ct,
                    2,
                    96).ConfigureAwait(false);

                if (File.Exists(targetZip)) File.Delete(targetZip);
                File.Move(partPath, targetZip);

                FileInfo fi = new FileInfo(targetZip);
                string okMsg = L10n.Tf("已拉取 7.3.0 资源包 resources.zip ({0})。", "Downloaded 7.3.0 resources.zip ({0}).", FormatBytes(fi.Length));
                Report(progress, 100, L10n.T("资源包下载完成", "Resources Ready"), okMsg, "[Resources] " + okMsg);
                return new DeployOperationResult { Success = true, Message = okMsg };
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(partPath);
                return new DeployOperationResult { Success = false, Cancelled = true, Message = L10n.T("已取消下载资源包。", "Resource pack download cancelled.") };
            }
            catch (Exception ex)
            {
                TryDeleteFile(partPath);
                return new DeployOperationResult { Success = false, Message = L10n.Tf("下载资源包失败：{0}", "Failed to download resources: {0}", ex.Message) };
            }
        }

        // ======================== 4. Server Environment & config.json Auto-Configuration ========================

        public static Task<DeployOperationResult> AutoConfigureServerEnvironmentAsync(
            LauncherConfig config,
            string appBaseDir,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            return Task.Run(() =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    string serverDir = ResolveServerDirectory(config, appBaseDir);
                    Directory.CreateDirectory(serverDir);
                    Directory.CreateDirectory(Path.Combine(serverDir, "data"));
                    Directory.CreateDirectory(Path.Combine(serverDir, "plugins"));
                    Directory.CreateDirectory(Path.Combine(serverDir, "cache"));

                    string mongoDataDir = Path.Combine(appBaseDir, "runtime", "mongodb", "data");
                    Directory.CreateDirectory(mongoDataDir);

                    config.ServerDirectory = serverDir;
                    config.ServerStartMode = "Jar";
                    if (string.IsNullOrWhiteSpace(config.ServerStatusUrl))
                        config.ServerStatusUrl = "http://127.0.0.1:8088/api/status";

                    // Auto-wire portable Java 21 if available
                    string portableJava = Path.Combine(appBaseDir, "runtime", "java", "bin", "java.exe");
                    if (File.Exists(portableJava) && (string.IsNullOrWhiteSpace(config.JavaPath) || config.JavaPath == "java" || !File.Exists(config.JavaPath)))
                    {
                        config.JavaPath = portableJava;
                    }

                    // Auto-wire portable or locally installed MongoDB if available
                    TryAutoWireMongo(config, appBaseDir);

                    // Auto-wire newest JAR in serverDir if missing
                    if (string.IsNullOrWhiteSpace(config.ServerJarPath) || !File.Exists(config.ServerJarPath))
                    {
                        string[] jars = Directory.GetFiles(serverDir, "*.jar");
                        if (jars.Length > 0)
                        {
                            Array.Sort(jars, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                            config.ServerJarPath = jars[0];
                        }
                    }

                    // Configure config.json
                    string cfgPath = Path.Combine(serverDir, "config.json");
                    bool hasResZip = File.Exists(Path.Combine(serverDir, "resources.zip"));
                    bool hasResDir = Directory.Exists(Path.Combine(serverDir, "resources", "BinOutput"));
                    string resSetting = hasResZip ? "./resources.zip" : (hasResDir ? "./resources/" : "./resources.zip");

                    if (!File.Exists(cfgPath))
                    {
                        string defaultJson = BuildReadyToRunConfigJson(resSetting, L10n.IsEnglish);
                        File.WriteAllText(cfgPath, defaultJson, new UTF8Encoding(false));
                        Report(progress, 90, L10n.T("已生成开箱即用 config.json", "Generated ready-to-run config.json"),
                            cfgPath,
                            L10n.Tf("[Config] 已生成 server\\config.json（资源={0}，自动注册=开启，默认权限=*，端口=8088/22101）。", "[Config] Generated server\\config.json (resources={0}, autoCreate=true, perms=*, ports=8088/22101).", resSetting));
                    }
                    else
                    {
                        string text = File.ReadAllText(cfgPath, Encoding.UTF8);
                        string updated = text;
                        if (hasResZip || hasResDir)
                        {
                            updated = Regex.Replace(updated, "\"resources\"\\s*:\\s*\"[^\"]*\"", "\"resources\": \"" + resSetting + "\"");
                        }
                        updated = Regex.Replace(updated, "\"autoCreate\"\\s*:\\s*false", "\"autoCreate\": true");
                        if (!string.Equals(text, updated, StringComparison.Ordinal))
                        {
                            File.WriteAllText(cfgPath, updated, new UTF8Encoding(false));
                        }
                        Report(progress, 90, L10n.T("已校验并同步 config.json", "Verified & synced config.json"),
                            cfgPath,
                            L10n.Tf("[Config] 已校验 server\\config.json 并绑定资源路径 ({0}) 与自动注册。", "[Config] Verified server\\config.json (resources={0}, autoCreate=true).", resSetting));
                    }

                    string msg = L10n.T("服务端目录、Java/MongoDB 路径与 config.json 已全部自动配置完成。", "Server folder, Java/MongoDB paths, and config.json configured successfully.");
                    Report(progress, 100, L10n.T("环境配置完成", "Environment Configured"), msg, "[Config] " + msg);
                    return new DeployOperationResult { Success = true, Message = msg };
                }
                catch (OperationCanceledException)
                {
                    return new DeployOperationResult { Success = false, Cancelled = true, Message = L10n.T("已取消配置。", "Configuration cancelled.") };
                }
                catch (Exception ex)
                {
                    return new DeployOperationResult { Success = false, Message = L10n.Tf("自动配置失败：{0}", "Auto-configuration failed: {0}", ex.Message) };
                }
            }, ct);
        }

        public static async Task<DeployOperationResult> DeployAllMissingAsync(
            LauncherConfig config,
            string appBaseDir,
            GitHubJarRelease selectedRelease,
            bool includeResources,
            string mirrorPrefix,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct)
        {
            ServerEnvSnapshot snap = InspectEnvironment(config, appBaseDir);
            int actionsRun = 0;

            if (!snap.Java.Ready)
            {
                DeployOperationResult r = await InstallPortableJava21Async(config, appBaseDir, mirrorPrefix, progress, ct).ConfigureAwait(false);
                if (!r.Success) return r;
                actionsRun++;
            }

            if (!snap.Mongo.Ready)
            {
                DeployOperationResult r = await InstallPortableMongoDbAsync(config, appBaseDir, progress, ct).ConfigureAwait(false);
                if (!r.Success) return r;
                actionsRun++;
            }

            if (!snap.ServerJar.Ready)
            {
                GitHubJarRelease rel = selectedRelease;
                if (rel == null)
                {
                    Report(progress, 10, L10n.T("正在获取 GitHub 最新 AstaPS 发行版...", "Fetching latest AstaPS release from GitHub..."),
                        config.GitHubServerRepo,
                        L10n.T("[Deploy] 正在查询 GitHub 最新编译版 JAR...", "[Deploy] Querying latest GitHub compiled JAR..."));
                    List<GitHubJarRelease> rels = await FetchAstaPSReleasesAsync(config.GitHubServerRepo, ct).ConfigureAwait(false);
                    if (rels == null || rels.Count == 0)
                        return new DeployOperationResult { Success = false, Message = L10n.T("未在 GitHub 仓库找到可用的编译版 .jar 发行包。", "No compiled .jar release found in the GitHub repository.") };
                    rel = rels[0];
                }
                DeployOperationResult r = await DownloadAstaPSJarAsync(config, appBaseDir, rel, mirrorPrefix, progress, ct).ConfigureAwait(false);
                if (!r.Success) return r;
                actionsRun++;
            }

            if (includeResources && !snap.Resources.Ready)
            {
                DeployOperationResult r = await DownloadAstaPSResourcesAsync(config, appBaseDir, config.GitHubResourceRepo, mirrorPrefix, progress, ct).ConfigureAwait(false);
                if (!r.Success) return r;
                actionsRun++;
            }

            DeployOperationResult cfgRes = await AutoConfigureServerEnvironmentAsync(config, appBaseDir, progress, ct).ConfigureAwait(false);
            if (!cfgRes.Success) return cfgRes;

            string summary = actionsRun > 0
                ? L10n.Tf("一键部署完成！已自动安装 {0} 个缺失组件并完成服务端环境配置。", "One-click deploy complete! Installed {0} component(s) and configured server environment.", actionsRun)
                : L10n.T("所有核心环境均已就绪，已自动刷新并校验服务端配置。", "All core components are already installed; server config verified.");
            return new DeployOperationResult { Success = true, Message = summary };
        }

        // ======================== Helpers ========================

        private static async Task DownloadFileStreamingAsync(
            string url,
            string destinationPath,
            long estimatedTotalBytes,
            string stageTitle,
            IProgress<DeployProgressInfo> progress,
            CancellationToken ct,
            int pctMin = 2,
            int pctMax = 96)
        {
            string dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (HttpClient client = CreateApiClient(Timeout.InfiniteTimeSpan))
            {
                using (HttpResponseMessage resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        throw new InvalidOperationException(string.Format("HTTP {0} ({1})", (int)resp.StatusCode, resp.ReasonPhrase));

                    long total = resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > 0
                        ? resp.Content.Headers.ContentLength.Value
                        : estimatedTotalBytes;

                    using (Stream netStream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (FileStream fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072, true))
                    {
                        byte[] buf = new byte[131072];
                        long downloaded = 0;
                        Stopwatch sw = Stopwatch.StartNew();
                        long lastReportMs = 0;

                        int read;
                        while ((read = await netStream.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await fs.WriteAsync(buf, 0, read, ct).ConfigureAwait(false);
                            downloaded += read;

                            long nowMs = sw.ElapsedMilliseconds;
                            if (nowMs - lastReportMs >= 180)
                            {
                                lastReportMs = nowMs;
                                double speed = nowMs > 0 ? downloaded / (nowMs / 1000.0) : 0;
                                int pct;
                                string detail;
                                if (total > 0)
                                {
                                    double ratio = Math.Min(1.0, (double)downloaded / total);
                                    pct = pctMin + (int)Math.Round(ratio * (pctMax - pctMin));
                                    detail = string.Format("{0} / {1}  ·  {2}/s",
                                        FormatBytes(downloaded),
                                        FormatBytes(total),
                                        FormatBytes((long)speed));
                                }
                                else
                                {
                                    pct = pctMin + (int)((nowMs / 250) % Math.Max(1, pctMax - pctMin));
                                    detail = string.Format("{0}  ·  {1}/s",
                                        FormatBytes(downloaded),
                                        FormatBytes((long)speed));
                                }
                                Report(progress, pct, stageTitle, detail, null);
                            }
                        }
                    }
                }
            }
        }

        private static void ExtractZipFlattenTopDir(string zipPath, string destDir, CancellationToken ct)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                string commonRoot = null;
                bool hasSingleRoot = true;

                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (string.IsNullOrEmpty(norm)) continue;
                    int slash = norm.IndexOf('/');
                    if (slash <= 0)
                    {
                        hasSingleRoot = false;
                        break;
                    }
                    string top = norm.Substring(0, slash + 1);
                    if (commonRoot == null) commonRoot = top;
                    else if (!string.Equals(commonRoot, top, StringComparison.OrdinalIgnoreCase))
                    {
                        hasSingleRoot = false;
                        break;
                    }
                }

                string fullDestRoot = Path.GetFullPath(destDir);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    string rel = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (hasSingleRoot && !string.IsNullOrEmpty(commonRoot) && rel.StartsWith(commonRoot, StringComparison.OrdinalIgnoreCase))
                        rel = rel.Substring(commonRoot.Length);
                    if (string.IsNullOrEmpty(rel)) continue;

                    string fullOut = Path.GetFullPath(Path.Combine(fullDestRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!fullOut.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase)) continue;

                    if (rel.EndsWith("/"))
                    {
                        Directory.CreateDirectory(fullOut);
                    }
                    else
                    {
                        string parent = Path.GetDirectoryName(fullOut);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        entry.ExtractToFile(fullOut, true);
                    }
                }
            }
        }

        private static string BuildReadyToRunConfigJson(string resourcesPath, bool english)
        {
            string langCode = english ? "en_US" : "zh_CN";
            string docLang = english ? "EN" : "ZH";
            string welcomeTitle = english ? "Welcome to AstaPS (AstaLauncher)" : "欢迎来到 AstaPS（AstaLauncher）";
            string welcomeBody = english
                ? "Auto-configured by AstaLauncher with auto-registration and full command permissions enabled."
                : "已由 AstaLauncher 自动完成环境初始化，开启自动注册与最高指令权限。";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"folderStructure\": {");
            sb.AppendLine("    \"resources\": \"" + resourcesPath + "\",");
            sb.AppendLine("    \"data\": \"./data/\",");
            sb.AppendLine("    \"packets\": \"./packets/\",");
            sb.AppendLine("    \"scripts\": \"resources:Scripts/\",");
            sb.AppendLine("    \"plugins\": \"./plugins/\",");
            sb.AppendLine("    \"cache\": \"./cache/\"");
            sb.AppendLine("  },");
            sb.AppendLine("  \"databaseInfo\": {");
            sb.AppendLine("    \"server\": { \"connectionUri\": \"mongodb://localhost:27017\", \"collection\": \"grasscutter\" },");
            sb.AppendLine("    \"game\": { \"connectionUri\": \"mongodb://localhost:27017\", \"collection\": \"grasscutter\" }");
            sb.AppendLine("  },");
            sb.AppendLine("  \"language\": {");
            sb.AppendLine("    \"language\": \"" + langCode + "\",");
            sb.AppendLine("    \"fallback\": \"en_US\",");
            sb.AppendLine("    \"document\": \"" + docLang + "\"");
            sb.AppendLine("  },");
            sb.AppendLine("  \"account\": {");
            sb.AppendLine("    \"autoCreate\": true,");
            sb.AppendLine("    \"EXPERIMENTAL_RealPassword\": false,");
            sb.AppendLine("    \"useIntegrationPassword\": false,");
            sb.AppendLine("    \"defaultPermissions\": [\"*\"],");
            sb.AppendLine("    \"maxPlayer\": -1");
            sb.AppendLine("  },");
            sb.AppendLine("  \"server\": {");
            sb.AppendLine("    \"runMode\": \"HYBRID\",");
            sb.AppendLine("    \"fastRequire\": true,");
            sb.AppendLine("    \"http\": {");
            sb.AppendLine("      \"bindAddress\": \"0.0.0.0\",");
            sb.AppendLine("      \"bindPort\": 8088,");
            sb.AppendLine("      \"accessAddress\": \"127.0.0.1\",");
            sb.AppendLine("      \"accessPort\": 0,");
            sb.AppendLine("      \"encryption\": { \"useEncryption\": false, \"useInRouting\": false },");
            sb.AppendLine("      \"policies\": { \"cors\": { \"enabled\": true, \"allowedOrigins\": [\"*\"] } }");
            sb.AppendLine("    },");
            sb.AppendLine("    \"game\": {");
            sb.AppendLine("      \"bindAddress\": \"0.0.0.0\",");
            sb.AppendLine("      \"bindPort\": 22101,");
            sb.AppendLine("      \"accessAddress\": \"127.0.0.1\",");
            sb.AppendLine("      \"accessPort\": 0,");
            sb.AppendLine("      \"useUniquePacketKey\": true,");
            sb.AppendLine("      \"useXorEncryption\": true,");
            sb.AppendLine("      \"enableScriptInBigWorld\": true,");
            sb.AppendLine("      \"enableConsole\": true,");
            sb.AppendLine("      \"asyncLogin\": true,");
            sb.AppendLine("      \"joinOptions\": {");
            sb.AppendLine("        \"welcomeMessage\": \"" + welcomeBody + "\",");
            sb.AppendLine("        \"welcomeMail\": {");
            sb.AppendLine("          \"title\": \"" + welcomeTitle + "\",");
            sb.AppendLine("          \"content\": \"" + welcomeBody + "\",");
            sb.AppendLine("          \"sender\": \"AstaLauncher\"");
            sb.AppendLine("        }");
            sb.AppendLine("      },");
            sb.AppendLine("      \"serverAccount\": {");
            sb.AppendLine("        \"avatarId\": 10000007,");
            sb.AppendLine("        \"nameCardId\": 210001,");
            sb.AppendLine("        \"adventureRank\": 60,");
            sb.AppendLine("        \"worldLevel\": 8,");
            sb.AppendLine("        \"nickName\": \"AstaPS\",");
            sb.AppendLine("        \"signature\": \"Welcome to AstaPS\"");
            sb.AppendLine("      },");
            sb.AppendLine("      \"gameOptions\": {");
            sb.AppendLine("        \"questing\": { \"enabled\": true, \"triggerAllOnLogin\": false }");
            sb.AppendLine("      }");
            sb.AppendLine("    },");
            sb.AppendLine("    \"dispatch\": {");
            sb.AppendLine("      \"defaultName\": \"AstaPS\"");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static void Report(IProgress<DeployProgressInfo> progress, int pct, string title, string detail, string logLine)
        {
            if (progress == null) return;
            progress.Report(new DeployProgressInfo
            {
                Percent = Math.Max(0, Math.Min(100, pct)),
                StageTitle = title ?? string.Empty,
                DetailText = detail ?? string.Empty,
                LogLine = logLine
            });
        }

        private static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return string.Empty;
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            try { return Convert.ToBoolean(d[key], CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes >= 1024L * 1024 * 1024)
                return string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
            if (bytes >= 1024L * 1024)
                return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
            if (bytes >= 1024L)
                return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024.0);
            return bytes + " B";
        }

        private static string FormatIsoDate(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return string.Empty;
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out dt))
                return dt.ToLocalTime().ToString("yyyy-MM-dd");
            return iso.Length >= 10 ? iso.Substring(0, 10) : iso;
        }
    }
}
