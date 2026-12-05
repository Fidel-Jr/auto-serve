namespace AutoServe.Entities.Billing;

public enum InvoicePaymentStatus
{
    Unpaid = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Voided = 4
}

public static class InvoicePaymentStatusExtensions
{
    public static string ToPaymentStatusText(this int status) =>
        Enum.IsDefined(typeof(InvoicePaymentStatus), status)
            ? ((InvoicePaymentStatus)status) switch
            {
                InvoicePaymentStatus.Unpaid => "Unpaid",
                InvoicePaymentStatus.PartiallyPaid => "Partially paid",
                InvoicePaymentStatus.Paid => "Paid",
                InvoicePaymentStatus.Voided => "Voided",
                _ => "Unknown"
            }
            : "Unknown";
}
