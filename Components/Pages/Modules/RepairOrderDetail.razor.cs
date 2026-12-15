using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class RepairOrderDetail
{
    [Parameter] public int Id { get; set; }

    private RepairOrderJobCard? jobCard;
    private EstimateContext? estimateContext;
    private JobCardEncodingContext? encodingContext;
    private bool isLoading = true;
    private bool isSaving;
    private bool isRevising;
    private bool isDownloading;
    private bool isEditing;
    private bool isCancelling;
    private bool showRevision;
    private bool showAwaitingParts;
    private readonly HashSet<int> selectedMissingLineIds = new();
    private string? awaitingPartsError;
    private bool canViewCosts;
    private string revisionReason = string.Empty;
    private string? errorMessage;
    private string? successMessage;
    private string editComplaint = string.Empty;
    private string editRequestedService = string.Empty;
    private int editMileage;
    private int? editTechnicianId;
    private string cancelReason = string.Empty;
    private IReadOnlyList<TechnicianAssignmentOption> technicians = Array.Empty<TechnicianAssignmentOption>();

    private Diagnosis? Diagnosis => encodingContext?.Diagnosis;
    private IReadOnlyList<JobCardStatusHistoryRow> StatusHistory =>
        encodingContext?.StatusHistory ?? Array.Empty<JobCardStatusHistoryRow>();
    private JobCardStatusHistoryRow? PrintedEntry =>
        StatusHistory.LastOrDefault(entry => entry.Status == (int)RepairOrderStatus.Diagnosing);
    private JobCardStatusHistoryRow? EncodedEntry =>
        StatusHistory.LastOrDefault(entry => entry.Status == (int)RepairOrderStatus.AwaitingEstimate);
    private bool IsCompany => estimateContext?.Approval.IsCompany == true;
    private bool IsOpen => jobCard is not null
        && ((RepairOrderStatus)jobCard.RepairOrder.Status).IsOpen();
    private bool IsCompleted => jobCard is not null
        && (RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.Completed;
    private int NextVersion => (estimateContext?.Estimate?.VersionNo ?? 1) + 1;

    private bool CanCreateRevision =>
        jobCard is not null &&
        (RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.EstimateSent &&
        estimateContext?.Estimate is { Status: (int)EstimateStatus.Sent };

    private bool CanStartWork =>
        jobCard is not null &&
        (RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.Approved;

    private bool CanMarkAwaitingParts =>
        jobCard is not null &&
        (RepairOrderStatus)jobCard.RepairOrder.Status is
            RepairOrderStatus.Approved or RepairOrderStatus.InProgress;

    private IReadOnlyList<RepairOrderPart> MissingPartLines =>
        (encodingContext?.PartLines ?? Array.Empty<RepairOrderPart>())
            .Where(line =>
                line.Status == (int)RepairOrderLineStatus.Approved &&
                line.QuantityIssued < line.Quantity)
            .ToList();

    private bool PartsArrived =>
        jobCard is not null &&
        (RepairOrderStatus)jobCard.RepairOrder.Status == RepairOrderStatus.InProgress &&
        StatusHistory.Count >= 2 &&
        StatusHistory[0].Status == (int)RepairOrderStatus.InProgress &&
        StatusHistory[1].Status == (int)RepairOrderStatus.AwaitingParts;

    private string EncodedByText => EncodedEntry is null
        ? "—"
        : $"{EncodedEntry.ChangedByName}, {FormatDateTime(EncodedEntry.CreatedAt)}";

    private string VehicleLine
    {
        get
        {
            if (jobCard is null)
            {
                return "—";
            }

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(jobCard.VehicleDescription))
            {
                parts.Add(jobCard.VehicleDescription);
            }
            if (jobCard.ModelYear > 0)
            {
                parts.Add(jobCard.ModelYear.ToString());
            }

            var line = string.Join(", ", parts);
            if (!string.IsNullOrWhiteSpace(jobCard.VehicleColor))
            {
                line = string.IsNullOrWhiteSpace(line)
                    ? jobCard.VehicleColor
                    : $"{line} · {jobCard.VehicleColor}";
            }

            return string.IsNullOrWhiteSpace(line) ? "—" : line;
        }
    }

    private NextStepInfo NextStep => BuildNextStep();

    protected override void OnInitialized()
    {
        canViewCosts = CurrentUser.HasPermission(Permissions.RepairOrdersViewCosts)
            || CurrentUser.HasPermission(Permissions.EstimatesViewCosts);
    }

    protected override async Task OnParametersSetAsync() => await LoadAsync(resetMessages: true);

    private async Task LoadAsync(bool resetMessages)
    {
        isLoading = true;
        if (resetMessages)
        {
            errorMessage = null;
            successMessage = null;
            isEditing = false;
            isCancelling = false;
            showRevision = false;
            showAwaitingParts = false;
            awaitingPartsError = null;
            selectedMissingLineIds.Clear();
        }

        try
        {
            jobCard = await Controller.GetJobCardAsync(Id);
            estimateContext = await Controller.GetEstimateContextAsync(Id);
            encodingContext = await Controller.GetJobCardEncodingAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The repair order could not be loaded. Please try again.";
            jobCard = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task ToggleEditAsync()
    {
        if (isEditing)
        {
            isEditing = false;
            return;
        }

        await StartEditAsync();
    }

    private async Task StartEditAsync()
    {
        if (jobCard is null)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        editComplaint = jobCard.RepairOrder.Complaint;
        editRequestedService = jobCard.RepairOrder.RequestedService;
        editMileage = jobCard.RepairOrder.MileageIn;
        editTechnicianId = jobCard.RepairOrder.TechnicianId;

        var context = await Controller.GetCheckInContextAsync(
            jobCard.RepairOrder.CustomerId,
            jobCard.RepairOrder.VehicleId);
        technicians = context?.Technicians ?? Array.Empty<TechnicianAssignmentOption>();

        if (editTechnicianId is null && technicians.Count > 0)
        {
            editTechnicianId = technicians[0].Id;
        }

        isCancelling = false;
        isEditing = true;
    }

    private async Task SaveEditAsync()
    {
        if (jobCard is null)
        {
            return;
        }

        isSaving = true;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.UpdateRepairOrderAsync(new UpdateRepairOrderRequest(
                Id,
                editComplaint,
                editRequestedService,
                editMileage,
                editTechnicianId));
            successMessage = "Repair order details saved.";
            isEditing = false;
            await LoadAsync(resetMessages: false);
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

    private async Task CreateRevisionAsync()
    {
        isRevising = true;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.CreateEstimateRevisionAsync(Id, revisionReason);
            revisionReason = string.Empty;
            showRevision = false;
            successMessage = "A new draft estimate version was created. Price and send it to supersede the previous version.";
            await LoadAsync(resetMessages: false);
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isRevising = false;
        }
    }

    private async Task CancelAsync()
    {
        isSaving = true;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.CancelRepairOrderAsync(new CancelRepairOrderRequest(Id, cancelReason));
            cancelReason = string.Empty;
            isCancelling = false;
            successMessage = "Repair order cancelled.";
            await LoadAsync(resetMessages: false);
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

    private async Task StartWorkAsync()
    {
        if (jobCard is null)
        {
            return;
        }

        isSaving = true;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.StartWorkAsync(Id);
            successMessage = "Work started. The repair order is now in progress.";
            await LoadAsync(resetMessages: false);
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

    private void OpenAwaitingPartsDialog()
    {
        selectedMissingLineIds.Clear();
        awaitingPartsError = null;
        showAwaitingParts = true;
    }

    private void CloseAwaitingPartsDialog()
    {
        showAwaitingParts = false;
        awaitingPartsError = null;
        selectedMissingLineIds.Clear();
    }

    private void ToggleMissingLine(int lineId, bool isChecked)
    {
        if (isChecked)
        {
            selectedMissingLineIds.Add(lineId);
        }
        else
        {
            selectedMissingLineIds.Remove(lineId);
        }

        awaitingPartsError = null;
    }

    private async Task ConfirmAwaitingPartsAsync()
    {
        if (selectedMissingLineIds.Count == 0)
        {
            awaitingPartsError = "Choose at least one missing part line.";
            return;
        }

        isSaving = true;
        awaitingPartsError = null;
        errorMessage = null;
        successMessage = null;
        try
        {
            await Controller.MarkAwaitingPartsAsync(
                new MarkAwaitingPartsRequest(Id, selectedMissingLineIds.ToList()));
            showAwaitingParts = false;
            selectedMissingLineIds.Clear();
            successMessage = "Repair order marked as awaiting parts.";
            await LoadAsync(resetMessages: false);
        }
        catch (Exception exception)
        {
            awaitingPartsError = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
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
            var bytes = Controller.GenerateJobCardPdf(jobCard);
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

    private NextStepInfo BuildNextStep()
    {
        if (jobCard is null)
        {
            return new NextStepInfo("Repair order", "Continue working on this repair order.", null, null, null, false);
        }

        var repairOrder = jobCard.RepairOrder;
        var status = (RepairOrderStatus)repairOrder.Status;
        var jobCardHref = $"/repair-orders/{Id}/job-card";
        var estimateHref = $"/estimates/{Id}";

        return status switch
        {
            RepairOrderStatus.PendingInspection => new NextStepInfo(
                "Waiting for the job card",
                "Print the job card and hand it to the technician. Encode the returned card after inspection.",
                "Print job card",
                jobCardHref,
                Permissions.RepairOrdersRecordWork,
                false),
            RepairOrderStatus.Diagnosing => new NextStepInfo(
                "Encoding the job card",
                "The job card has been printed. Encode the technician's findings and requested work when the card comes back.",
                "Encode job card",
                jobCardHref,
                Permissions.RepairOrdersRecordWork,
                false),
            RepairOrderStatus.AwaitingEstimate => new NextStepInfo(
                "Needs an estimate",
                "The job card is encoded. Price the lines and send the estimate to the customer.",
                "Price estimate",
                estimateHref,
                Permissions.EstimatesPrice,
                false),
            RepairOrderStatus.EstimateSent => new NextStepInfo(
                "Waiting for the customer",
                EstimateSentDescription(),
                "Record customer response",
                estimateHref,
                Permissions.EstimatesApprove,
                CanCreateRevision),
            RepairOrderStatus.OnHold => new NextStepInfo(
                "On hold",
                "This repair order is on hold. Record the customer's answer or resume work when ready.",
                "Record customer response",
                estimateHref,
                Permissions.EstimatesApprove,
                false),
            RepairOrderStatus.Approved => new NextStepInfo(
                "Work approved",
                "The customer approved the estimate. Start the work, or mark the repair order as awaiting parts if something is still missing.",
                null,
                null,
                null,
                false),
            RepairOrderStatus.AwaitingParts => new NextStepInfo(
                "Waiting for parts",
                "Work is paused until the missing parts are issued. The repair order returns to In Progress automatically once every approved part line is issued.",
                null,
                null,
                null,
                false),
            RepairOrderStatus.InProgress => new NextStepInfo(
                "Work in progress",
                "The technician is working on the vehicle. Mark awaiting parts if a part line is still missing, or complete the repair order when the work is done.",
                "Complete repair order",
                $"/repair-orders/{Id}/complete",
                Permissions.RepairOrdersComplete,
                false),
            RepairOrderStatus.Declined => new NextStepInfo(
                "Estimate declined",
                "The customer declined the estimate. Create a revised estimate if the scope changes.",
                null,
                null,
                null,
                false),
            RepairOrderStatus.Completed => new NextStepInfo(
                "Repair completed",
                "This repair order is complete.",
                null,
                null,
                null,
                false),
            RepairOrderStatus.Cancelled => new NextStepInfo(
                "Repair order cancelled",
                string.IsNullOrWhiteSpace(repairOrder.CancelReason)
                    ? "This repair order was cancelled."
                    : $"This repair order was cancelled. Reason: {repairOrder.CancelReason}",
                null,
                null,
                null,
                false),
            _ => new NextStepInfo(
                jobCard.StatusText,
                "Continue working on this repair order.",
                null,
                null,
                null,
                false)
        };
    }

    private string EstimateSentDescription()
    {
        var estimate = estimateContext?.Estimate;
        if (estimate?.SentAt is not { } sentAt)
        {
            return "The estimate was sent. Record the customer's answer when they reply.";
        }

        var answerRecorded = estimateContext?.Approval.LatestApproval is not null;
        var sent = FormatDate(sentAt);

        return answerRecorded
            ? $"Estimate {estimate.EstimateNo} version {estimate.VersionNo} was sent on {sent}. The customer's answer has been recorded."
            : $"Estimate {estimate.EstimateNo} version {estimate.VersionNo} was sent on {sent} and has no answer yet. Record the answer when the customer replies.";
    }

    private string ServiceMeta(RepairOrderLabor line)
    {
        if (line.ServiceId is null || line.IsCustom)
        {
            return "Custom service";
        }

        var option = encodingContext?.Services
            .FirstOrDefault(candidate => candidate.Service.Id == line.ServiceId.Value);
        return option?.Service.Category?.Name ?? "Catalog service";
    }

    private JobCardPartOption? FindPartOption(RepairOrderPart line) =>
        line.PartId is null
            ? null
            : encodingContext?.Parts.FirstOrDefault(candidate => candidate.Part.Id == line.PartId.Value);

    private string PartMeta(RepairOrderPart line)
    {
        if (line.PartId is null || line.IsSpecialOrder)
        {
            return "Special order";
        }

        var option = FindPartOption(line);
        return option is null
            ? "Catalog part"
            : $"{option.Part.PartNo} · {option.Part.Category?.Name}";
    }

    private string PartAvailability(RepairOrderPart line)
    {
        if (line.PartId is null || line.IsSpecialOrder)
        {
            return "Special order";
        }

        var option = FindPartOption(line);
        if (option is null)
        {
            return "—";
        }

        if (option.QuantityOnHand <= 0)
        {
            return "Out of stock";
        }

        return option.QuantityOnHand <= option.ReorderLevel
            ? $"Low stock ({option.QuantityOnHand})"
            : $"In stock ({option.QuantityOnHand})";
    }

    private bool PartAvailabilityWarning(RepairOrderPart line)
    {
        if (line.PartId is null || line.IsSpecialOrder)
        {
            return true;
        }

        var option = FindPartOption(line);
        return option is null || option.QuantityOnHand <= option.ReorderLevel;
    }

    private static string PartIssueStatus(RepairOrderPart line)
    {
        if (line.PartId is null)
        {
            return "Not in catalog";
        }

        if (line.QuantityIssued <= 0)
        {
            return "Not issued";
        }

        return line.QuantityIssued >= line.Quantity
            ? "Issued"
            : $"Partially issued ({line.QuantityIssued} of {line.Quantity})";
    }

    private static string PartIssueBadgeClass(RepairOrderPart line) =>
        line.PartId is null || line.QuantityIssued < line.Quantity
            ? "rod-badge-warn"
            : "rod-badge-ok";

    private static string FormatDateTime(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy, h:mm tt");

    private static string FormatDate(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy");

    private static string FormatCurrency(decimal value) => $"₱{value.ToString("N2")}";

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(character =>
            invalid.Contains(character) ? '-' : character).ToArray());

        return string.IsNullOrWhiteSpace(cleaned) ? "repair-order" : cleaned;
    }

    private sealed record NextStepInfo(
        string Title,
        string Description,
        string? PrimaryLabel,
        string? PrimaryHref,
        string? PrimaryPermission,
        bool ShowRevision);
}
