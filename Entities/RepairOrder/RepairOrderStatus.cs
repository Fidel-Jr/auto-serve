namespace AutoServe.Entities.RepairOrder;

public enum RepairOrderStatus
{
    PendingInspection = 1,
    Diagnosing = 2,
    EstimateSent = 3,
    AwaitingParts = 4,
    InProgress = 5,
    Completed = 6,
    Cancelled = 7,
    AwaitingEstimate = 8,
    Approved = 9,
    OnHold = 10,
    Declined = 11,
    Invoiced = 12
}

public static class RepairOrderStatusExtensions
{
    public static string ToDisplayText(this int status) =>
        Enum.IsDefined(typeof(RepairOrderStatus), status)
            ? ((RepairOrderStatus)status) switch
            {
                RepairOrderStatus.PendingInspection => "Pending Inspection",
                RepairOrderStatus.Diagnosing => "Diagnosing",
                RepairOrderStatus.EstimateSent => "Estimate Sent",
                RepairOrderStatus.AwaitingParts => "Awaiting Parts",
                RepairOrderStatus.InProgress => "In Progress",
                RepairOrderStatus.Completed => "Completed",
                RepairOrderStatus.Cancelled => "Cancelled",
                RepairOrderStatus.AwaitingEstimate => "Awaiting Estimate",
                RepairOrderStatus.Approved => "Approved",
                RepairOrderStatus.OnHold => "On Hold",
                RepairOrderStatus.Declined => "Declined",
                RepairOrderStatus.Invoiced => "Invoiced",
                _ => "Unknown"
            }
            : "Unknown";

    public static bool IsClosed(this int status) =>
        (RepairOrderStatus)status is RepairOrderStatus.Declined
            or RepairOrderStatus.Cancelled
            or RepairOrderStatus.Completed
            or RepairOrderStatus.Invoiced;

    public static bool IsOpen(this int status) => !status.IsClosed();

    public static bool IsClosed(this RepairOrderStatus status) => ((int)status).IsClosed();

    public static bool IsOpen(this RepairOrderStatus status) => !status.IsClosed();
}
