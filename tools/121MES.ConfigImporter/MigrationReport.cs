namespace Mes121.ConfigImporter;

internal sealed class MigrationReport
{
    public int SchemaVersion { get; init; } = 1;

    public string GeneratedAt { get; init; } =
        DateTimeOffset.Now.ToString("O");

    public bool Succeeded { get; set; }

    public bool SourceIntegrityVerified { get; set; }

    public string LegacyConfigDirectory { get; init; } = string.Empty;

    public string NewConfigFilePath { get; init; } = string.Empty;

    public string EvidenceDirectory { get; init; } = string.Empty;

    public string SourceBackupDirectory { get; init; } = string.Empty;

    public string? PreviousNewConfigBackupPath { get; set; }

    public MigrationSummary Summary { get; init; } = new();

    public List<ConvertedFieldReport> ConvertedFields { get; } = new();

    public List<FieldReferenceReport> IgnoredFields { get; } = new();

    public List<string> FailedFields { get; } = new();

    public List<FieldReferenceReport> DefaultedFields { get; } = new();

    public List<FieldReferenceReport> PendingFields { get; } = new();

    public List<string> Warnings { get; } = new();

    public List<SourceFileManifestEntry> SourceFiles { get; } = new();
}

internal sealed class MigrationSummary
{
    public int Converted { get; set; }

    public int Ignored { get; set; }

    public int Failed { get; set; }

    public int Defaulted { get; set; }

    public int Pending { get; set; }

    public int Verified { get; set; }
}

internal sealed record ConvertedFieldReport(
    string SourceFile,
    string TargetKey,
    string ExpectedValueHash,
    string ActualValueHash,
    bool Verified);

internal sealed record FieldReferenceReport(
    string SourceFile,
    string Field,
    string Reason);

internal sealed record SourceFileManifestEntry(
    string Path,
    string Sha256,
    long Length,
    bool CopiedToBackup,
    string? BackupPath,
    string? Note);
