namespace AutoServe.Entities.RepairOrder;

public enum RepairOrderStatus
{
    PendingInspection = 1,
    Diagnosing = 2,
    AwaitingEstimateApproval = 3,
    AwaitingParts = 4,
    InProgress = 5,
    Completed = 6,
    Cancelled = 7
}

public static class RepairOrderStatusExtensions
{
    public static string ToDisplayText(this int status) =>
        Enum.IsDefined(typeof(RepairOrderStatus), status)
            ? ((RepairOrderStatus)status) switch
            {
                RepairOrderStatus.PendingInspection => "Pending Inspection",
                RepairOrderStatus.Diagnosing => "Diagnosing",
                RepairOrderStatus.AwaitingEstimateApproval => "Awaiting Estimate Approval",
                RepairOrderStatus.AwaitingParts => "Awaiting Parts",
                RepairOrderStatus.InProgress => "In Progress",
                RepairOrderStatus.Completed => "Completed",
                RepairOrderStatus.Cancelled => "Cancelled",
                _ => "Unknown"
            }
            : "Unknown";
}
