using System.Globalization;
using AutoServe.Entities.Billing;
using AutoServe.Services.Billing;
using AutoServe.Services.Dashboard;

namespace AutoServe.Components.Pages.Modules;

public partial class CashDesk
{
    private CashDeskDashboard? dashboard;
    private bool isLoading = true;
    private string? errorMessage;
    private DateOnly fromDate = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly toDate = DateOnly.FromDateTime(DateTime.Today);
    private string activePreset = "today";

    private sealed record MethodBar(string Key, string Label, decimal Amount, int Percent);

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;
        try
        {
            dashboard = await Controller.GetCashDeskAsync(fromDate, toDate);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The cash desk could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task ApplyPresetAsync(string preset)
    {
        activePreset = preset;
        var today = DateOnly.FromDateTime(DateTime.Today);
        (fromDate, toDate) = preset switch
        {
            "yesterday" => (today.AddDays(-1), today.AddDays(-1)),
            "7days" => (today.AddDays(-6), today),
            "month" => (new DateOnly(today.Year, today.Month, 1), today),
            _ => (today, today)
        };
        await LoadAsync();
    }

    private async Task ApplyCustomRangeAsync()
    {
        activePreset = "custom";
        await LoadAsync();
    }

    private IReadOnlyList<MethodBar> MethodBars(CashDeskDashboard value)
    {
        var total = value.Collected.Total;

        return new[]
        {
            new MethodBar("cash", "Cash", value.Collected.Cash, Percent(value.Collected.Cash, total)),
            new MethodBar("gcash", "GCash", value.Collected.GCash, Percent(value.Collected.GCash, total)),
            new MethodBar("card", "Card", value.Collected.Card, Percent(value.Collected.Card, total))
        };
    }

    private static int Percent(decimal amount, decimal total) =>
        total <= 0m ? 0 : (int)Math.Round(amount * 100m / total);

    private static string Peso(decimal value) =>
        $"\u20B1{value.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    private static string LocalTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("h:mm tt", CultureInfo.InvariantCulture);
    }

    private static string RelativeTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        var delta = DateTime.Now - local;

        if (delta < TimeSpan.Zero)
        {
            delta = TimeSpan.Zero;
        }

        if (delta.TotalMinutes < 1)
        {
            return "just now";
        }

        if (delta.TotalMinutes < 60)
        {
            var minutes = (int)delta.TotalMinutes;
            return minutes == 1 ? "1 minute ago" : $"{minutes} minutes ago";
        }

        if (delta.TotalHours < 24)
        {
            var hours = (int)delta.TotalHours;
            return hours == 1 ? "1 hour ago" : $"{hours} hours ago";
        }

        if (delta.TotalDays < 2)
        {
            return "yesterday";
        }

        return $"{(int)delta.TotalDays} days ago";
    }
}
