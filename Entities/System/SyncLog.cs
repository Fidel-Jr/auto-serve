namespace AutoServe.Entities.System;

public class SyncLog
{
    public int Id { get; set; }
    public DateTime SyncedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = string.Empty;
    public int RecordsSynced { get; set; }
    public string TargetServer { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int? TriggeredByUserId { get; set; }
}
