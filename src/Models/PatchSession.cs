using System;
using System.Collections.Generic;

namespace AstaPSLauncher.Models
{
    public class PatchedFileRecord
    {
        public string RelativePath { get; set; }
        public string TargetFullPath { get; set; }
        public string SourcePatchPath { get; set; }
        public bool IsBuiltInResource { get; set; }
        public string BackupFullPath { get; set; }
        public string Action { get; set; } // "Replaced" | "Added"
        public string OriginalSha256 { get; set; }
        public long OriginalSize { get; set; }
        public string PatchSha256 { get; set; }

        public PatchedFileRecord()
        {
            RelativePath = string.Empty;
            TargetFullPath = string.Empty;
            SourcePatchPath = string.Empty;
            IsBuiltInResource = false;
            BackupFullPath = string.Empty;
            Action = "Replaced";
            OriginalSha256 = string.Empty;
            PatchSha256 = string.Empty;
        }
    }

    public class PatchSession
    {
        public string SessionId { get; set; }
        public string CreatedAtUtc { get; set; }
        public string ClientDirectory { get; set; }
        public string ClientExePath { get; set; }
        public bool IsActive { get; set; }
        public List<PatchedFileRecord> Files { get; set; }

        public PatchSession()
        {
            SessionId = Guid.NewGuid().ToString("N");
            CreatedAtUtc = DateTime.UtcNow.ToString("o");
            ClientDirectory = string.Empty;
            ClientExePath = string.Empty;
            IsActive = false;
            Files = new List<PatchedFileRecord>();
        }
    }

    public class PatchPlanItem
    {
        public string RelativePath { get; set; }
        public string SourcePath { get; set; }
        public bool IsBuiltInResource { get; set; }
        public string TargetPath { get; set; }
        public bool TargetExistsCurrently { get; set; }
        public long SourceSize { get; set; }
    }
}
