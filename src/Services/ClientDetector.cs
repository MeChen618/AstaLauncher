using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AstaPSLauncher.Services
{
    public class ClientMatchResult
    {
        public bool Success { get; set; }
        public string ClientDirectory { get; set; }
        public string ExeName { get; set; }
        public string ExeFullPath { get; set; }
        public string Version { get; set; }
        public string Region { get; set; }
        public string Message { get; set; }
    }

    public static class ClientDetector
    {
        private static readonly string[] KnownExes = new string[]
        {
            "YuanShen.exe",
            "GenshinImpact.exe"
        };

        public static ClientMatchResult MatchDirectory(string selectedFolder)
        {
            ClientMatchResult result = new ClientMatchResult();
            if (string.IsNullOrWhiteSpace(selectedFolder) || !Directory.Exists(selectedFolder))
            {
                result.Success = false;
                result.Message = L10n.T("所选目录不存在，请重新选择。", "Selected folder does not exist. Please choose another folder.");
                return result;
            }

            string foundExe = SearchForClientExe(selectedFolder, 4);
            if (string.IsNullOrEmpty(foundExe))
            {
                result.Success = false;
                result.Message = L10n.T("在所选目录及其子目录中未找到 YuanShen.exe 或 GenshinImpact.exe。", "Could not find YuanShen.exe or GenshinImpact.exe in the selected folder.");
                return result;
            }

            string clientDir = Path.GetDirectoryName(foundExe);
            string exeName = Path.GetFileName(foundExe);
            bool isCn = string.Equals(exeName, "YuanShen.exe", StringComparison.OrdinalIgnoreCase);
            string expectedDataDir = Path.Combine(clientDir, isCn ? "YuanShen_Data" : "GenshinImpact_Data");
            if (!Directory.Exists(expectedDataDir))
            {
                result.Success = false;
                result.Message = L10n.Tf("找到了 {0}，但同目录下缺少 {1} 数据目录。", "Found {0}, but {1} data folder is missing beside it.", exeName, Path.GetFileName(expectedDataDir));
                return result;
            }

            string version = ReadGameVersionFromIni(Path.Combine(clientDir, "config.ini"));
            result.Success = true;
            result.ClientDirectory = clientDir;
            result.ExeName = exeName;
            result.ExeFullPath = foundExe;
            result.Region = isCn ? L10n.T("国服 (CN)", "China (CN)") : L10n.T("国际服 (OS)", "Global (OS)");
            result.Version = string.IsNullOrWhiteSpace(version) ? L10n.T("未知版本", "Unknown") : version;
            result.Message = L10n.Tf("匹配成功：{0} · {1}", "Matched client: {0} · {1}", result.Region, result.Version);
            return result;
        }

        private static string SearchForClientExe(string rootDir, int maxDepth)
        {
            Queue<KeyValuePair<string, int>> queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(rootDir, 0));

            while (queue.Count > 0)
            {
                KeyValuePair<string, int> current = queue.Dequeue();
                string dir = current.Key;
                int depth = current.Value;

                foreach (string exe in KnownExes)
                {
                    string candidate = Path.Combine(dir, exe);
                    if (File.Exists(candidate))
                        return candidate;
                }

                if (depth >= maxDepth)
                    continue;

                try
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    foreach (string sub in subDirs)
                    {
                        string folderName = Path.GetFileName(sub);
                        if (string.Equals(folderName, "YuanShen_Data", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(folderName, "GenshinImpact_Data", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(folderName, "ScreenShot", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(folderName, "logs", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        queue.Enqueue(new KeyValuePair<string, int>(sub, depth + 1));
                    }
                }
                catch
                {
                    // Skip inaccessible directories
                }
            }

            return null;
        }

        public static string ReadGameVersionFromIni(string iniPath)
        {
            if (!File.Exists(iniPath))
                return string.Empty;

            try
            {
                string[] lines = File.ReadAllLines(iniPath, Encoding.UTF8);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("game_version=", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring("game_version=".Length).Trim();
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }
    }
}
