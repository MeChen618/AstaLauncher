using System;
using System.Collections.Generic;
using System.IO;

namespace AstaPSLauncher.Models
{
    public class PatchFileMapping
    {
        public bool Enabled { get; set; }
        public string SourceFile { get; set; }
        public string TargetRelativePath { get; set; }

        public PatchFileMapping()
        {
            Enabled = true;
            SourceFile = string.Empty;
            TargetRelativePath = string.Empty;
        }
    }

    public class LauncherConfig
    {
        // UI Language ("zh-CN" | "en-US") & first-run prompt state
        public string Language { get; set; }
        public bool LanguageSelected { get; set; }

        // Brand & Header
        public string LauncherTitle { get; set; }
        public string LauncherSubtitle { get; set; }
        public string CustomVersionTag { get; set; }

        // Client
        public string ClientDirectory { get; set; }
        public string ClientExecutable { get; set; }
        public string DetectedVersion { get; set; }
        public string DetectedRegion { get; set; }
        public string GameDisplayMode { get; set; } // "Default" | "Fullscreen" | "Borderless" | "Windowed"
        public string GameLaunchArgs { get; set; }
        public bool RunGameAsAdmin { get; set; }

        // Patch & Backup
        public bool EnablePatchOnLaunch { get; set; }
        public bool EnableBuiltInAstrolabePatch { get; set; }
        public bool AutoRestoreOnExit { get; set; }
        public string PatchMode { get; set; } // "Directory" | "Mappings" | "Both"
        public string PatchDirectory { get; set; }
        public List<PatchFileMapping> FileMappings { get; set; }

        // Server (AstaPS + GitHub Releases & Runtime Deployment)
        public string ServerStartMode { get; set; } // "Jar" | "ScriptOrExe"
        public string ServerDirectory { get; set; }
        public string ServerJarPath { get; set; }
        public string ServerScriptPath { get; set; }
        public string JavaPath { get; set; }
        public string JvmArgs { get; set; }
        public string ServerArgs { get; set; }
        public bool EnableMongoAutoStart { get; set; }
        public string MongoExePath { get; set; }
        public string MongoArgs { get; set; }
        public int ServerWaitSecondsBeforeGame { get; set; }
        public string ServerStatusUrl { get; set; }
        public string GitHubServerRepo { get; set; }
        public string GitHubResourceRepo { get; set; }
        public string GitHubMirrorPrefix { get; set; }
        public string InstalledServerTag { get; set; }

        // Background & Right-side Animation
        public string BackgroundMediaPath { get; set; }
        public string BackgroundFitMode { get; set; } // "RightFocus" | "Fill"
        public bool EnableAmbientParticles { get; set; }
        public bool AnimationPaused { get; set; }
        public double LeftVignetteOpacity { get; set; }
        public string BuiltinThemeStyle { get; set; } // "FrostStar" | "CelestialGold" | "AbyssViolet"
        public bool StartInFullscreen { get; set; }

        // Resource Download (Official miHoYo / HoYoverse + Custom URL)
        public string OfficialRegion { get; set; } // "CN" | "Global" | "Custom"
        public bool DownloadAudioZhCn { get; set; }
        public bool DownloadAudioEnUs { get; set; }
        public bool DownloadAudioJaJp { get; set; }
        public bool DownloadAudioKoKr { get; set; }
        public string ResourceDownloadUrl { get; set; }
        public string ResourceDownloadDirectory { get; set; }
        public bool AutoExtractZipAfterDownload { get; set; }

        public LauncherConfig()
        {
            Language = "zh-CN";
            LanguageSelected = false;

            LauncherTitle = "星夜启程";
            LauncherSubtitle = "AstaPS 7.3.0 服务端 · 内置 CN/OS 双补丁与运行环境一键部署";
            CustomVersionTag = string.Empty;

            ClientDirectory = string.Empty;
            ClientExecutable = string.Empty;
            DetectedVersion = string.Empty;
            DetectedRegion = string.Empty;
            GameDisplayMode = "Default";
            GameLaunchArgs = string.Empty;
            RunGameAsAdmin = false;

            EnablePatchOnLaunch = true;
            EnableBuiltInAstrolabePatch = true;
            AutoRestoreOnExit = true;
            PatchMode = "Both";
            PatchDirectory = string.Empty;
            FileMappings = new List<PatchFileMapping>();

            ServerStartMode = "Jar";
            ServerDirectory = string.Empty;
            ServerJarPath = string.Empty;
            ServerScriptPath = string.Empty;
            JavaPath = "java";
            JvmArgs = "-Xms1G -Xmx4G";
            ServerArgs = string.Empty;
            EnableMongoAutoStart = false;
            MongoExePath = string.Empty;
            MongoArgs = string.Empty;
            ServerWaitSecondsBeforeGame = 6;
            ServerStatusUrl = "http://127.0.0.1:8088/api/status";
            GitHubServerRepo = "MeChen618/AstaPS";
            GitHubResourceRepo = "MeChen618/AstaPS-Resource";
            GitHubMirrorPrefix = string.Empty;
            InstalledServerTag = string.Empty;

            BackgroundMediaPath = string.Empty;
            BackgroundFitMode = "RightFocus";
            EnableAmbientParticles = true;
            AnimationPaused = false;
            LeftVignetteOpacity = 0.42;
            BuiltinThemeStyle = "FrostStar";
            StartInFullscreen = false;

            OfficialRegion = "CN";
            DownloadAudioZhCn = true;
            DownloadAudioEnUs = false;
            DownloadAudioJaJp = false;
            DownloadAudioKoKr = false;
            ResourceDownloadUrl = string.Empty;
            ResourceDownloadDirectory = string.Empty;
            AutoExtractZipAfterDownload = true;
        }

        public bool HasValidClient()
        {
            if (string.IsNullOrWhiteSpace(ClientDirectory) || string.IsNullOrWhiteSpace(ClientExecutable))
                return false;
            string fullExe = Path.IsPathRooted(ClientExecutable)
                ? ClientExecutable
                : Path.Combine(ClientDirectory, ClientExecutable);
            return Directory.Exists(ClientDirectory) && File.Exists(fullExe);
        }

        public string GetFullClientExePath()
        {
            if (string.IsNullOrWhiteSpace(ClientExecutable)) return string.Empty;
            return Path.IsPathRooted(ClientExecutable)
                ? ClientExecutable
                : Path.Combine(ClientDirectory ?? string.Empty, ClientExecutable);
        }

        public bool IsGlobalClient()
        {
            if (!string.IsNullOrWhiteSpace(ClientExecutable) &&
                ClientExecutable.IndexOf("GenshinImpact", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrWhiteSpace(ClientDirectory) &&
                Directory.Exists(Path.Combine(ClientDirectory, "GenshinImpact_Data")) &&
                !Directory.Exists(Path.Combine(ClientDirectory, "YuanShen_Data")))
                return true;
            return false;
        }

        public string GetBuiltInAstrolabeRelativePath()
        {
            bool isGlobal = IsGlobalClient();
            string dataDirName = isGlobal ? "GenshinImpact_Data" : "YuanShen_Data";
            return Path.Combine(dataDirName, "Plugins", "Astrolabe.dll");
        }
    }
}
