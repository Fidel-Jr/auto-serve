namespace AutoServe.Entities.RepairOrder;

public enum EstimateStatus
{
    Draft = 1,
    Sent = 2,
    Approved = 3,
    Declined = 4,
    Superseded = 5,
    PartiallyApproved = 6,
    NeedsTime = 7
}

public static class EstimateDecision
{
    public const string Approved = "Approved";
    public const string PartiallyApproved = "Partially Approved";
    public const string Declined = "Declined";
    public const string NeedsTime = "Needs Time";
}

public static class EstimateStatusExtensions
{
    public static string ToEstimateStatusText(this int status) =>
        Enum.IsDefined(typeof(EstimateStatus), status)
            ? ((EstimateStatus)status) switch
            {
                EstimateStatus.Draft => "Draft",
                EstimateStatus.Sent => "Sent",
                EstimateStatus.Approved => "Approved",
                EstimateStatus.Declined => "Declined",
                EstimateStatus.Superseded => "Superseded",
                EstimateStatus.PartiallyApproved => "Partially Approved",
                EstimateStatus.NeedsTime => "Needs Time",
                _ => "Unknown"
            }
            : "Unknown";
}
