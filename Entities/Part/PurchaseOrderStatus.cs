namespace AutoServe.Entities.Part;

public enum PurchaseOrderStatus
{
    PendingApproval = 1,
    Approved = 2,
    Rejected = 3,
    Ordered = 4,
    PartiallyReceived = 5,
    Received = 6
}

public static class PurchaseOrderStatusExtensions
{
    public static string ToPurchaseOrderStatusText(this int status) =>
        Enum.IsDefined(typeof(PurchaseOrderStatus), status)
            ? ((PurchaseOrderStatus)status) switch
            {
                PurchaseOrderStatus.PendingApproval => "Pending approval",
                PurchaseOrderStatus.Approved => "Approved",
                PurchaseOrderStatus.Rejected => "Rejected",
                PurchaseOrderStatus.Ordered => "Ordered",
                PurchaseOrderStatus.PartiallyReceived => "Partially received",
                PurchaseOrderStatus.Received => "Received",
                _ => "Unknown"
            }
            : "Unknown";

    public static bool CanReceive(this int status) =>
        status is (int)PurchaseOrderStatus.Ordered or (int)PurchaseOrderStatus.PartiallyReceived;
}
