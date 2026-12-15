using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Documents;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class JobCard
{
    [Parameter] public int Id { get; set; }
    [Inject] private IPdfExportService PdfExportService { get; set; } = default!;
    [SupplyParameterFromQuery(Name = "print")] public bool? Print { get; set; }
    private RepairOrderJobCard? jobCard;
    private JobCardEncodingContext? context;
    private readonly List<LaborDraft> laborLines = new();
    private readonly List<PartDraft> partLines = new();
    private string findings = string.Empty;
    private string? notes;
    private DateTime diagnosedAt = DateTime.Now;
    private bool isLoading = true;
    private bool isSaving;
    private bool isDownloading;
    private bool hasPrinted;
    private bool showEncoder;
    private string? errorMessage;
    private string? printMessage;
    private string? successMessage;
    private int? newServiceId;
    private decimal newServiceHours = 1m;
    private string newCustomServiceDescription = string.Empty;
    private decimal newCustomServiceHours = 1m;
    private int? newPartId;
    private int newPartQuantity = 1;
    private string newSpecialPartDescription = string.Empty;
    private int newSpecialPartQuantity = 1;

    private bool CanEncode => hasPrinted ||
        (jobCard is not null &&
         (RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.Diagnosing);

    private decimal EstimatedHoursTotal => laborLines.Sum(line => line.EstimatedHours);
    private int LinesNeedingPricing => laborLines.Count(line => line.IsCustom) + partLines.Count(line => line.IsSpecialOrder);
    private bool FindingsEntered => !string.IsNullOrWhiteSpace(findings);
    private bool HasCardDate => diagnosedAt != default;
    private bool HasAnyLine => laborLines.Count > 0 || partLines.Count > 0;
    private bool CanSubmit =>
        context is not null &&
        FindingsEntered &&
        HasCardDate &&
        HasAnyLine &&
        laborLines.All(line => line.EstimatedHours > 0) &&
        partLines.All(line => line.Quantity > 0);

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;
        try
        {
            jobCard = await Controller.GetJobCardAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The job card could not be loaded. Please try again.";
            jobCard = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || hasPrinted || Print != true || jobCard is null)
        {
            return;
        }

        await PrintAsync();
    }

    private async Task PrintAsync()
    {
        if (jobCard is null)
        {
            return;
        }

        await JS.InvokeVoidAsync("autoServePrint");

        // Persist the print-first milestone so a later component instance can
        // enable encoding after the technician returns the completed card.
        if ((RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.PendingInspection)
        {
            await Controller.ChangeStatusAsync(
                new ChangeRepairOrderStatusRequest(
                    Id,
                    RepairOrderStatus.Diagnosing,
                    "Job card printed and handed to the technician."));

            jobCard = await Controller.GetJobCardAsync(Id) ?? jobCard;
        }

        hasPrinted = true;
        printMessage = "Job card sent to the printer.";
        StateHasChanged();
    }

    private async Task DownloadPdfAsync()
    {
        if (jobCard is null || isDownloading)
        {
            return;
        }

        isDownloading = true;
        errorMessage = null;

        try
        {
            var bytes = PdfExportService.GenerateJobCardPdf(jobCard);
            await JS.InvokeVoidAsync(
                "autoServeDownloadFile",
                $"{SanitizeFileName(jobCard.RepairOrder.RoNumber)}-job-card.pdf",
                "application/pdf",
                Convert.ToBase64String(bytes));
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The PDF could not be generated. Please try again.";
        }
        finally
        {
            isDownloading = false;
        }
    }

    private async Task BeginEncodingAsync()
    {
        if (!CanEncode)
        {
            return;
        }

        isLoading = true;
        errorMessage = null;
        context = await Controller.GetJobCardEncodingAsync(Id);
        if (context is not null)
        {
            findings = context.Diagnosis?.Findings ?? string.Empty;
            notes = context.Diagnosis?.Notes;
            diagnosedAt = context.Diagnosis?.DiagnosedAt?.ToLocalTime() ?? DateTime.Now;
            laborLines.Clear();
            laborLines.AddRange(context.LaborLines.Select(line => new LaborDraft
            {
                ServiceId = line.ServiceId,
                Description = line.Description,
                IsCustom = line.IsCustom || line.ServiceId is null,
                EstimatedHours = line.EstimatedHours
            }));
            partLines.Clear();
            partLines.AddRange(context.PartLines.Select(line => new PartDraft
            {
                PartId = line.PartId,
                Description = line.Description,
                IsSpecialOrder = line.IsSpecialOrder || line.PartId is null,
                Quantity = line.Quantity
            }));
        }

        showEncoder = true;
        isLoading = false;
    }

    private void AddCatalogService()
    {
        var option = FindService(newServiceId);
        if (option is null)
        {
            errorMessage = "Select a service from the catalog.";
            return;
        }

        if (newServiceHours <= 0)
        {
            errorMessage = "Enter hours greater than zero.";
            return;
        }

        laborLines.Add(new LaborDraft
        {
            ServiceId = option.Service.Id,
            Description = option.Service.Name,
            IsCustom = false,
            EstimatedHours = Math.Round(newServiceHours, 2)
        });
        newServiceId = null;
        newServiceHours = 1m;
        errorMessage = null;
    }

    private void AddCustomService()
    {
        var description = newCustomServiceDescription?.Trim() ?? string.Empty;
        if (description.Length == 0)
        {
            errorMessage = "Enter a description for the custom service.";
            return;
        }

        if (newCustomServiceHours <= 0)
        {
            errorMessage = "Enter hours greater than zero.";
            return;
        }

        laborLines.Add(new LaborDraft
        {
            ServiceId = null,
            Description = description,
            IsCustom = true,
            EstimatedHours = Math.Round(newCustomServiceHours, 2)
        });
        newCustomServiceDescription = string.Empty;
        newCustomServiceHours = 1m;
        errorMessage = null;
    }

    private void AddCatalogPart()
    {
        var option = FindPart(newPartId);
        if (option is null)
        {
            errorMessage = "Select a part from the catalog.";
            return;
        }

        if (newPartQuantity <= 0)
        {
            errorMessage = "Enter a quantity greater than zero.";
            return;
        }

        partLines.Add(new PartDraft
        {
            PartId = option.Part.Id,
            Description = option.Part.Name,
            IsSpecialOrder = false,
            Quantity = newPartQuantity
        });
        newPartId = null;
        newPartQuantity = 1;
        errorMessage = null;
    }

    private void AddSpecialPart()
    {
        var description = newSpecialPartDescription?.Trim() ?? string.Empty;
        if (description.Length == 0)
        {
            errorMessage = "Enter a description for the special-order part.";
            return;
        }

        if (newSpecialPartQuantity <= 0)
        {
            errorMessage = "Enter a quantity greater than zero.";
            return;
        }

        partLines.Add(new PartDraft
        {
            PartId = null,
            Description = description,
            IsSpecialOrder = true,
            Quantity = newSpecialPartQuantity
        });
        newSpecialPartDescription = string.Empty;
        newSpecialPartQuantity = 1;
        errorMessage = null;
    }

    private void RemoveLabor(LaborDraft line) => laborLines.Remove(line);
    private void RemovePart(PartDraft line) => partLines.Remove(line);

    private JobCardServiceOption? FindService(int? serviceId) =>
        serviceId is null ? null : context?.Services.FirstOrDefault(option => option.Service.Id == serviceId.Value);

    private JobCardPartOption? FindPart(int? partId) =>
        partId is null ? null : context?.Parts.FirstOrDefault(option => option.Part.Id == partId.Value);

    private string LaborName(LaborDraft line) =>
        line.IsCustom ? line.Description : FindService(line.ServiceId)?.Service.Name ?? line.Description;

    private string LaborMeta(LaborDraft line) =>
        line.IsCustom ? "Custom service" : FindService(line.ServiceId)?.Service.Category?.Name ?? "Catalog service";

    private string PartName(PartDraft line) =>
        line.IsSpecialOrder ? line.Description : FindPart(line.PartId)?.Part.Name ?? line.Description;

    private string PartMeta(PartDraft line)
    {
        if (line.IsSpecialOrder)
        {
            return "Special order";
        }

        var part = FindPart(line.PartId)?.Part;
        if (part is null)
        {
            return "Catalog part";
        }

        return string.IsNullOrWhiteSpace(part.Category?.Name)
            ? part.PartNo
            : $"{part.PartNo} · {part.Category.Name}";
    }

    private string PartStockText(PartDraft line)
    {
        if (line.IsSpecialOrder)
        {
            return "To be ordered";
        }

        var option = FindPart(line.PartId);
        if (option is null)
        {
            return "—";
        }

        return option.QuantityOnHand <= option.ReorderLevel
            ? $"{option.QuantityOnHand} in stock, low"
            : $"{option.QuantityOnHand} in stock";
    }

    private bool PartStockIsWarning(PartDraft line)
    {
        if (line.IsSpecialOrder)
        {
            return true;
        }

        return FindPart(line.PartId) is { } option && option.QuantityOnHand <= option.ReorderLevel;
    }

    private async Task SubmitAsync()
    {
        if (context == null) return;
        isSaving = true;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.EncodeJobCardAsync(new EncodeJobCardRequest(
                Id,
                findings,
                notes,
                diagnosedAt.ToUniversalTime(),
                laborLines.Select(line => new JobCardLaborInput(line.IsCustom ? null : line.ServiceId, line.Description, line.IsCustom, line.EstimatedHours)).ToList(),
                partLines.Select(line => new JobCardPartInput(line.IsSpecialOrder ? null : line.PartId, line.Description, line.IsSpecialOrder, line.Quantity)).ToList()));

            var status = (RepairOrderStatus)context.JobCard.RepairOrder.Status;
            if (status == RepairOrderStatus.PendingInspection)
            {
                await Controller.ChangeStatusAsync(new ChangeRepairOrderStatusRequest(Id, RepairOrderStatus.Diagnosing, "Job card encoding started."));
            }
            await Controller.ChangeStatusAsync(new ChangeRepairOrderStatusRequest(Id, RepairOrderStatus.AwaitingEstimate, "Job card encoded and submitted for estimate."));
            Navigation.NavigateTo(CurrentUser.HasPermission(Permissions.EstimatesView)
                ? $"/estimates/{Id}"
                : $"/repair-orders/{Id}");
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(character =>
            invalid.Contains(character) ? '-' : character).ToArray());

        return string.IsNullOrWhiteSpace(cleaned) ? "repair-order" : cleaned;
    }

    private sealed class LaborDraft
    {
        public int? ServiceId { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsCustom { get; set; }
        public decimal EstimatedHours { get; set; }
    }

    private sealed class PartDraft
    {
        public int? PartId { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsSpecialOrder { get; set; }
        public int Quantity { get; set; } = 1;
    }
}
