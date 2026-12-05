namespace AutoServe.Entities.Billing;

public enum PaymentMethod
{
    Cash = 1,
    GCash = 2,
    Card = 3,
    OnAccount = 4
}

public static class PaymentMethodExtensions
{
    public static string ToPaymentMethodText(this int method) =>
        Enum.IsDefined(typeof(PaymentMethod), method)
            ? ((PaymentMethod)method) switch
            {
                PaymentMethod.Cash => "Cash",
                PaymentMethod.GCash => "GCash",
                PaymentMethod.Card => "Card",
                PaymentMethod.OnAccount => "On Account",
                _ => "Unknown"
            }
            : "Unknown";
}
