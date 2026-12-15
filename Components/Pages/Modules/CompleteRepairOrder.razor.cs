using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class CompleteRepairOrder
{
    [Parameter] public int Id { get; set; }

    private RepairOrderCompletionContext? context;
    private bool isLoading = true;
    private bool isSaving;
    private string? loadError;
    private string? formError;
    private string completionNote = string.Empty;
    private readonly Dictionary<int, decimal> actualHours = new();
    private readonly Dictionary<int, int> usedQuantities = new();

    private bool IsInProgress =>
        context is not null && context.Status == (int)RepairOrderStatus.InProgress;

    private bool IsCompleted =>
        context is not null && context.Status == (int)RepairOrderStatus.Completed;

    private bool IsBlocked => context is not null && !IsInProgress && !IsCompleted;

    private IReadOnlyList<RepairOrderCompletionPartRow> MissingPartLines =>
        context?.PartLines
            .Where(line => line.QuantityIssued < line.QuantityApproved)
            .ToList()
        ?? new List<RepairOrderCompletionPartRow>();

    private IReadOnlyList<RepairOrderCompletionPartRow> ReturningLines =>
        context?.PartLines
            .Where(line => ReturnedFor(line) > 0)
            .ToList()
        ?? new List<RepairOrderCompletionPartRow>();

    private bool AllHoursEntered =>
        context is not null &&
        context.LaborLines.All(line =>
            actualHours.TryGetValue(line.Id, out var hours) &&
            hours > 0 &&
            hours <= 999.99m);

    private bool AllUsesValid =>
        context is not null &&
        context.PartLines.All(line =>
            usedQuantities.TryGetValue(line.Id, out var used) &&
            used >= 0 &&
            used <= line.QuantityIssued);

    private bool CanComplete =>
        IsInProgress &&
        !isSaving &&
        MissingPartLines.Count == 0 &&
        AllHoursEntered &&
        AllUsesValid;

    private string CompletedSummary
    {
        get
        {
            if (context is null)
            {
                return "This repair order is now read-only.";
            }

            var summary = "Completed";
            if (context.CompletedAt is { } completedAt)
            {
                summary += $" on {FormatDateTime(completedAt)}";
            }
            if (!string.IsNullOrWhiteSpace(context.CompletedByName))
            {
                summary += $" by {context.CompletedByName}";
            }

            return summary + ". This repair order is now read-only.";
        }
    }

    private string VehicleLine
    {
        get
        {
            if (context is null)
            {
                return "—";
            }

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(context.VehicleDescription))
            {
                parts.Add(context.VehicleDescription);
            }
            if (context.VehicleModelYear > 0)
            {
                parts.Add(context.VehicleModelYear.ToString());
            }

            return parts.Count == 0 ? "—" : string.Join(", ", parts);
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        loadError = null;
        formError = null;

        try
        {
            context = await Controller.GetCompletionContextAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            loadError = exception.Message;
            context = null;
        }
        finally
        {
            isLoading = false;
        }

        actualHours.Clear();
        usedQuantities.Clear();

        if (context is null)
        {
            return;
        }

        completionNote = context.CompletionNote ?? string.Empty;

        foreach (var line in context.LaborLines)
        {
            actualHours[line.Id] = line.ActualHours is > 0
                ? line.ActualHours.Value
                : line.EstimatedHours;
        }

        foreach (var line in context.PartLines)
        {
            usedQuantities[line.Id] = IsInProgress
                ? line.QuantityUsed > 0 ? line.QuantityUsed : line.QuantityIssued
                : line.QuantityUsed;
        }
    }

    private decimal HoursFor(RepairOrderCompletionLaborRow line) =>
        actualHours.TryGetValue(line.Id, out var hours)
            ? hours
            : line.EstimatedHours;

    private int UsedFor(RepairOrderCompletionPartRow line) =>
        usedQuantities.TryGetValue(line.Id, out var used)
            ? used
            : line.QuantityUsed;

    private int ReturnedFor(RepairOrderCompletionPartRow line) =>
        Math.Max(0, line.QuantityIssued - UsedFor(line));

    private void UpdateHours(int lineId, ChangeEventArgs change)
    {
        if (decimal.TryParse(
            change.Value?.ToString(),
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var hours))
        {
            actualHours[lineId] = hours;
        }
        else
        {
            actualHours[lineId] = 0;
        }
    }

    private void UpdateUsed(int lineId, ChangeEventArgs change)
    {
        if (int.TryParse(change.Value?.ToString(), out var used))
        {
            usedQuantities[lineId] = used;
        }
        else
        {
            usedQuantities[lineId] = 0;
        }
    }

    private async Task CompleteAsync()
    {
        if (!CanComplete || context is null)
        {
            return;
        }

        isSaving = true;
        formError = null;

        try
        {
            await Controller.CompleteRepairOrderAsync(new CompleteRepairOrderRequest(
                Id,
                context.LaborLines
                    .Select(line => new CompleteRepairOrderLaborInput(line.Id, HoursFor(line)))
                    .ToList(),
                context.PartLines
                    .Select(line => new CompleteRepairOrderPartInput(line.Id, UsedFor(line)))
                    .ToList(),
                completionNote));

            await LoadAsync();
        }
        catch (Exception exception)
        {
            formError = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string FormatDateTime(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy, h:mm tt");

    private static string FormatDate(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy");
}
