namespace AutoServe.Entities.RepairOrder;

public enum RepairOrderLineStatus
{
    Pending = 1,
    Approved = 2,
    Declined = 3
}

public static class RepairOrderLineStatusExtensions
{
    public static string ToLineStatusText(this int status) =>
        Enum.IsDefined(typeof(RepairOrderLineStatus), status)
            ? ((RepairOrderLineStatus)status) switch
            {
                RepairOrderLineStatus.Pending => "Pending",
                RepairOrderLineStatus.Approved => "Approved",
                RepairOrderLineStatus.Declined => "Declined",
                _ => "Unknown"
            }
            : "Unknown";
}
