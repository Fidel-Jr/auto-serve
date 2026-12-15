namespace AutoServe.Entities.System;

public class BackupLog
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string FileName { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int? TriggeredByUserId { get; set; }
}
