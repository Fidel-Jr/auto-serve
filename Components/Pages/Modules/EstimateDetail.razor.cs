using System.Globalization;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Service;
using AutoServe.Services.Auth;
using AutoServe.Services.Catalog;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class EstimateDetail
{
    [Parameter] public int Id { get; set; }

    private EstimateContext? estimateContext;
    private readonly List<EstimateLineInput> editableLines = new();
    private readonly List<EstimateLineSnapshot> originalLines = new();
    private readonly Dictionary<string, int> lineStatuses = new();
    private static string LineKey(EstimateLineView line) => $"{(line.IsLabor ? "L" : "P")}-{line.Id}";
    private decimal discount;
    private decimal originalDiscount;
    private string discountReason = string.Empty;
    private string revisionReason = string.Empty;
    private string decision = EstimateDecision.Approved;
    private string approverName = string.Empty;
    private string approverRole = string.Empty;
    private int? contactId;
    private string decisionRemarks = string.Empty;
    private DateTime? followUpDate;
    private int selectedDiffId;
    private EstimateVersionDiff? versionDiff;
    private bool isLoading = true;
    private bool isSaving;
    private bool isSending;
    private bool isDownloading;
    private bool isRevising;
    private bool isRecording;
    private bool isDiscarding;
    private bool showRevision;
    private bool printAfterRender;
    private bool showCatalogPicker;
    private bool pickerIsLabor;
    private EstimateLineInput? pickerTargetLine;
    private string pickerSearch = string.Empty;
    private IReadOnlyList<ServiceListRow> servicePickerResults = Array.Empty<ServiceListRow>();
    private IReadOnlyList<PartListRow> partPickerResults = Array.Empty<PartListRow>();
    private bool isPickerLoading;
    private int pickerSearchVersion;
    private string? errorMessage;
    private string? successMessage;
    private string? warningMessage;

    private decimal LaborSubtotal =>
        editableLines.Where(line => line.IsLabor && !line.IsDeleted)
            .Sum(line => Round(line.Quantity * (line.UnitPrice ?? 0m)));

    private decimal PartsSubtotal =>
        editableLines.Where(line => !line.IsLabor && !line.IsDeleted)
            .Sum(line => Round(line.Quantity * (line.UnitPrice ?? 0m)));

    private decimal Subtotal => LaborSubtotal + PartsSubtotal;
    private decimal DiscountThreshold => Round(Subtotal * EstimatePolicy.DiscountApprovalPercent / 100m);
    private bool DiscountNeedsApproval => discount > DiscountThreshold;
    private decimal AppliedDiscount => Math.Min(discount, Subtotal);
    private decimal VatAmount => Round((Subtotal - AppliedDiscount) * EstimatePolicy.VatRate / 100m);
    private decimal Total => Subtotal - AppliedDiscount + VatAmount;
    private int PreviewNeedsPricingCount =>
        estimateContext is null
            ? 0
            : estimateContext.LaborLines.Count(PreviewNeedsPricing) + estimateContext.PartLines.Count(PreviewNeedsPricing);

    private int PendingPricingCount =>
        estimateContext?.CanEdit == true
            ? editableLines.Count(line => !line.IsDeleted && EditableNeedsPricing(line))
            : PreviewNeedsPricingCount;

    private IEnumerable<EstimateLineInput> EditableLaborLines =>
        editableLines.Where(line => line.IsLabor && !line.IsDeleted);

    private IEnumerable<EstimateLineInput> EditablePartLines =>
        editableLines.Where(line => !line.IsLabor && !line.IsDeleted);

    private bool IsRevision =>
        estimateContext?.Estimate is { } estimate && estimate.VersionNo > 1;

    private bool IsRevisionDraft =>
        estimateContext?.Estimate is { } estimate &&
        estimate.Status == (int)EstimateStatus.Draft &&
        estimate.VersionNo > 1;

    private EstimateVersionRow? PreviousVersion =>
        versionDiff is null
            ? null
            : estimateContext?.Versions.FirstOrDefault(version => version.VersionNo == versionDiff.FromVersion);

    private int LineChangeCount => ChangeRows().Count();

    private bool HasLocalChanges =>
        discount != originalDiscount ||
        editableLines.Count != originalLines.Count ||
        editableLines.Zip(originalLines).Any(pair => !LineMatches(pair.First, pair.Second));

    private bool HasRevisionChanges =>
        HasLocalChanges ||
        versionDiff?.Rows.Any(row =>
            !string.Equals(row.ChangeType, "Status changed", StringComparison.OrdinalIgnoreCase)) == true;

    private bool CanSend =>
        estimateContext?.CanEdit == true &&
        !isSending &&
        !isSaving &&
        PendingPricingCount == 0 &&
        (!IsRevision || (!string.IsNullOrWhiteSpace(revisionReason) && HasRevisionChanges)) &&
        (discount <= 0 || !string.IsNullOrWhiteSpace(discountReason));

    private bool CanSubmitDecision
    {
        get
        {
            if (estimateContext is null || isRecording)
            {
                return false;
            }

            var approval = estimateContext.Approval;

            if (approval.IsCompany &&
                (string.IsNullOrWhiteSpace(approverName) ||
                 string.IsNullOrWhiteSpace(approverRole) ||
                 contactId is null or <= 0))
            {
                return false;
            }

            if (decision == EstimateDecision.Declined && string.IsNullOrWhiteSpace(decisionRemarks))
            {
                return false;
            }

            if (decision == EstimateDecision.NeedsTime && followUpDate is null)
            {
                return false;
            }

            if (decision == EstimateDecision.PartiallyApproved)
            {
                var statuses = lineStatuses.Values.ToList();

                if (!statuses.Contains((int)RepairOrderLineStatus.Approved))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private string FollowUpDateValue => followUpDate?.ToString("yyyy-MM-dd") ?? string.Empty;

    private string DecisionRemarksPlaceholder =>
        decision == EstimateDecision.Declined
            ? "Required reason for declining."
            : "Optional note about the customer's answer.";

    private string VersionClass(EstimateVersionRow version) =>
        estimateContext?.Estimate?.Id == version.Id ? "current" : string.Empty;

    private void OnFollowUpDateChanged(ChangeEventArgs args)
    {
        var value = args.Value?.ToString();
        followUpDate = string.IsNullOrWhiteSpace(value) ? null : DateTime.TryParse(value, out var parsed) ? parsed : null;
    }

    protected override async Task OnParametersSetAsync()
    {
        await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (printAfterRender)
        {
            printAfterRender = false;
            await JS.InvokeVoidAsync("autoServePrint");
        }
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        editableLines.Clear();
        versionDiff = null;

        try
        {
            estimateContext = await Controller.GetEstimateContextAsync(Id);

            if (estimateContext is not null)
            {
                foreach (var line in estimateContext.LaborLines)
                {
                    editableLines.Add(new EstimateLineInput(
                        line.Id,
                        true,
                        line.Description,
                        line.IsCustomOrSpecial,
                        line.Quantity,
                        line.UnitPrice,
                        line.Status,
                        false,
                        line.ServiceId,
                        null,
                        line.CatalogPrice));
                }

                foreach (var line in estimateContext.PartLines)
                {
                    editableLines.Add(new EstimateLineInput(
                        line.Id,
                        false,
                        line.Description,
                        line.IsCustomOrSpecial,
                        line.Quantity,
                        line.UnitPrice,
                        line.Status,
                        false,
                        null,
                        line.PartId,
                        line.CatalogPrice));
                }

                discount = estimateContext.DiscountAmount;
                discountReason = estimateContext.DiscountReason ?? string.Empty;
                revisionReason = estimateContext.Estimate?.RevisionReason ?? string.Empty;

                originalDiscount = discount;
                originalLines.Clear();
                originalLines.AddRange(editableLines.Select(line => new EstimateLineSnapshot(
                    line.LineId,
                    line.IsLabor,
                    line.Description,
                    line.IsCustomOrSpecial,
                    line.Quantity,
                    line.UnitPrice,
                    line.IsDeleted)));

                var approval = estimateContext.Approval;
                decision = approval.LatestApproval?.Decision ?? EstimateDecision.Approved;
                approverName = approval.LatestApproval?.ApprovedByName ?? string.Empty;
                approverRole = approval.LatestApproval?.ApprovedByRole ?? string.Empty;
                decisionRemarks = approval.LatestApproval?.Remarks ?? string.Empty;
                followUpDate = approval.LatestApproval?.FollowUpDate;
                var currentVersionId = estimateContext.Estimate?.Id;
                selectedDiffId = currentVersionId is null
                    ? 0
                    : estimateContext.Versions
                        .Where(version => version.Id != currentVersionId.Value)
                        .Select(version => version.Id)
                        .FirstOrDefault();

                var preferredContactId = approval.LatestApproval?.ContactId ?? approval.DefaultContactId;
                contactId = preferredContactId is not null &&
                            approval.Contacts.Any(contact => contact.Id == preferredContactId)
                    ? preferredContactId
                    : null;

                lineStatuses.Clear();
                foreach (var line in AllLines())
                {
                    lineStatuses[LineKey(line)] =
                        line.Status == (int)RepairOrderLineStatus.Approved ||
                        line.Status == (int)RepairOrderLineStatus.Declined
                            ? line.Status
                            : (int)RepairOrderLineStatus.Approved;
                }

                if (selectedDiffId > 0)
                {
                    await LoadDiffAsync();
                }
            }
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
            estimateContext = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    private IEnumerable<EstimateLineView> AllLines() =>
        (estimateContext?.LaborLines ?? Array.Empty<EstimateLineView>())
            .Concat(estimateContext?.PartLines ?? Array.Empty<EstimateLineView>());

    private decimal LaborPrice(EstimateLineView line) =>
        editableLines.FirstOrDefault(editable => editable.IsLabor && editable.LineId == line.Id)?.UnitPrice ?? line.UnitPrice ?? 0m;

    private decimal PartPrice(EstimateLineView line) =>
        editableLines.FirstOrDefault(editable => !editable.IsLabor && editable.LineId == line.Id)?.UnitPrice ?? line.UnitPrice ?? 0m;

    private decimal LaborTotal(EstimateLineView line) => Round(line.Quantity * LaborPrice(line));
    private decimal PartTotal(EstimateLineView line) => Round(line.Quantity * PartPrice(line));

    private bool PreviewNeedsPricing(EstimateLineView line) =>
        (line.IsLabor ? LaborPrice(line) <= 0 : PartPrice(line) <= 0);

    private static bool EditableNeedsPricing(EstimateLineInput line) =>
        line.UnitPrice is null or <= 0;

    private static string PricingLabel(bool isCustom, bool needsPricing) =>
        needsPricing ? "Needs pricing" : isCustom ? "Custom price" : "From catalog";

    private IEnumerable<EstimateVersionDiffRow> ChangeRows() =>
        versionDiff?.Rows.Where(row =>
            !row.ChangeType.StartsWith("Total", StringComparison.OrdinalIgnoreCase) &&
            row.ChangeType != "Status changed")
        ?? Enumerable.Empty<EstimateVersionDiffRow>();

    private static string ChangeTitle(EstimateVersionDiffRow row) => row.ChangeType switch
    {
        "Added" => LineDescription(row.To),
        "Removed" => LineDescription(row.From),
        _ => row.Target
    };

    private static string ChangeDetail(EstimateVersionDiffRow row) => row.ChangeType switch
    {
        "Added" => $"{row.Target} · {LineDetail(row.To)}",
        "Removed" => $"{row.Target} · {LineDetail(row.From)}",
        _ => $"{row.ChangeType.Replace(" changed", string.Empty)}: {row.From} → {row.To}"
    };

    private static string ChangeTagClass(string changeType) => changeType switch
    {
        "Added" => "is-added",
        "Removed" => "is-removed",
        _ => "is-changed"
    };

    private static string LineDescription(string? value)
    {
        var text = value ?? string.Empty;
        var separator = text.IndexOf(" · ", StringComparison.Ordinal);
        return separator > 0 ? text[..separator] : text;
    }

    private static string LineDetail(string? value)
    {
        var text = value ?? string.Empty;
        var separator = text.IndexOf(" · ", StringComparison.Ordinal);
        return separator > 0 ? text[(separator + 3)..] : "—";
    }

    private static string DeltaMoney(decimal? value)
    {
        if (value is null)
        {
            return "—";
        }

        var sign = value.Value > 0 ? "+" : value.Value < 0 ? "-" : string.Empty;
        return sign + "₱" + Math.Abs(value.Value).ToString("N2", CultureInfo.InvariantCulture);
    }

    private async Task OpenAddPickerAsync(bool isLabor)
    {
        pickerTargetLine = null;
        pickerIsLabor = isLabor;
        pickerSearch = string.Empty;
        showCatalogPicker = true;
        await LoadPickerResultsAsync();
    }

    private async Task OpenChangePickerAsync(EstimateLineInput line)
    {
        pickerTargetLine = line;
        pickerIsLabor = line.IsLabor;
        pickerSearch = string.Empty;
        showCatalogPicker = true;
        await LoadPickerResultsAsync();
    }

    private void ClosePicker()
    {
        showCatalogPicker = false;
        pickerTargetLine = null;
        pickerSearch = string.Empty;
    }

    private async Task OnPickerSearchInput(ChangeEventArgs args)
    {
        pickerSearch = args.Value?.ToString() ?? string.Empty;
        var version = ++pickerSearchVersion;
        await Task.Delay(250);
        if (version != pickerSearchVersion || !showCatalogPicker)
        {
            return;
        }

        await LoadPickerResultsAsync();
    }

    private async Task LoadPickerResultsAsync()
    {
        isPickerLoading = true;
        errorMessage = null;

        try
        {
            if (pickerIsLabor)
            {
                var page = await Controller.GetServiceCatalogPageAsync(new ServiceListFilter(
                    pickerSearch,
                    null,
                    ServiceStatus.Active,
                    1,
                    50));
                servicePickerResults = page.Items;
            }
            else
            {
                var page = await Controller.GetPartsCatalogPageAsync(new PartListFilter(
                    CurrentUser.BranchId ?? 0,
                    pickerSearch,
                    null,
                    null,
                    PartStatus.Active,
                    1,
                    50));
                partPickerResults = page.Items;
            }
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isPickerLoading = false;
        }
    }

    private void SelectService(ServiceListRow row)
    {
        var service = row.Service;
        var target = pickerTargetLine;

        if (target is null)
        {
            editableLines.Add(new EstimateLineInput(
                0,
                true,
                service.Name,
                false,
                service.StandardHours > 0 ? service.StandardHours : 1m,
                service.LaborRate,
                (int)RepairOrderLineStatus.Pending,
                false,
                service.Id,
                null,
                service.LaborRate));
        }
        else
        {
            target.IsLabor = true;
            target.IsCustomOrSpecial = false;
            target.Description = service.Name;
            target.Quantity = service.StandardHours > 0 ? service.StandardHours : target.Quantity;
            target.UnitPrice = service.LaborRate;
            target.ServiceId = service.Id;
            target.PartId = null;
            target.CatalogPrice = service.LaborRate;
        }

        ClosePicker();
    }

    private void SelectPart(PartListRow row)
    {
        var part = row.Part;
        var target = pickerTargetLine;

        if (target is null)
        {
            editableLines.Add(new EstimateLineInput(
                0,
                false,
                part.Name,
                false,
                1m,
                part.SellingPrice,
                (int)RepairOrderLineStatus.Pending,
                false,
                null,
                part.Id,
                part.SellingPrice));
        }
        else
        {
            target.IsLabor = false;
            target.IsCustomOrSpecial = false;
            target.Description = part.Name;
            target.UnitPrice = part.SellingPrice;
            target.ServiceId = null;
            target.PartId = part.Id;
            target.CatalogPrice = part.SellingPrice;
        }

        ClosePicker();
    }

    private void SelectCustom()
    {
        var target = pickerTargetLine;

        if (target is null)
        {
            editableLines.Add(new EstimateLineInput(
                0,
                pickerIsLabor,
                string.Empty,
                true,
                1m,
                null,
                (int)RepairOrderLineStatus.Pending,
                false));
        }
        else
        {
            target.IsCustomOrSpecial = true;
            target.ServiceId = null;
            target.PartId = null;
            target.CatalogPrice = null;
        }

        ClosePicker();
    }

    private static string StockLabel(PartListRow row) =>
        row.QuantityOnHand <= 0
            ? "Out of stock"
            : row.QuantityOnHand <= row.ReorderLevel
                ? $"Low stock · {row.QuantityOnHand} on hand"
                : $"In stock · {row.QuantityOnHand} on hand";

    private static string StockClass(PartListRow row) =>
        row.QuantityOnHand <= 0
            ? "is-out"
            : row.QuantityOnHand <= row.ReorderLevel
                ? "is-low"
                : "is-in";

    private static bool PriceChanged(EstimateLineInput line) =>
        !line.IsCustomOrSpecial &&
        line.CatalogPrice is not null &&
        line.UnitPrice is not null &&
        line.UnitPrice != line.CatalogPrice;

    private static bool PriceChanged(EstimateLineView line) =>
        !line.IsCustomOrSpecial &&
        line.CatalogPrice is not null &&
        line.UnitPrice is not null &&
        line.UnitPrice != line.CatalogPrice;

    private void RemoveLine(EstimateLineInput line) => line.IsDeleted = true;

    private SaveEstimateRequest BuildRequest() =>
        new(
            Id,
            discount,
            editableLines
                .Where(line => line.IsLabor && !line.IsDeleted)
                .Select(line => new EstimateLinePriceInput(line.LineId, line.UnitPrice))
                .ToList(),
            editableLines
                .Where(line => !line.IsLabor && !line.IsDeleted)
                .Select(line => new EstimateLinePriceInput(line.LineId, line.UnitPrice))
                .ToList(),
            discountReason,
            editableLines
                .Where(line => line.LineId > 0 || !line.IsDeleted)
                .ToList(),
            revisionReason);

    private async Task SaveAsync()
    {
        if (estimateContext is null)
        {
            return;
        }

        isSaving = true;
        errorMessage = null;
        successMessage = null;
        warningMessage = null;

        try
        {
            var result = await Controller.SaveEstimateDraftAsync(BuildRequest());
            successMessage = result.Message;
            warningMessage = result.DiscountApprovalRequested ? result.Message : null;
            if (result.DiscountApprovalRequested)
            {
                successMessage = null;
            }

            await LoadAsync();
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

    private async Task SendAsync()
    {
        if (estimateContext is null)
        {
            return;
        }

        if (IsRevision && string.IsNullOrWhiteSpace(revisionReason))
        {
            errorMessage = "Enter the reason for the revision before sending the revised estimate.";
            return;
        }

        isSending = true;
        errorMessage = null;
        successMessage = null;
        warningMessage = null;

        try
        {
            var estimate = await Controller.SendEstimateAsync(BuildRequest());
            successMessage = $"Estimate {estimate.EstimateNo} version {estimate.VersionNo} sent. Use the print dialog to give the customer a copy.";
            await LoadAsync();
            printAfterRender = true;
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isSending = false;
        }
    }

    private async Task RecordDecisionAsync()
    {
        if (estimateContext is null || !CanSubmitDecision)
        {
            return;
        }

        var recordedDecision = decision;
        isRecording = true;
        errorMessage = null;
        successMessage = null;
        warningMessage = null;

        try
        {
            var request = new RecordEstimateDecisionRequest(
                Id,
                recordedDecision,
                estimateContext.LaborLines
                    .Select(line => new EstimateLineDecisionInput(
                        line.Id,
                        lineStatuses.TryGetValue(LineKey(line), out var status)
                            ? status
                            : (int)RepairOrderLineStatus.Approved))
                    .ToList(),
                estimateContext.PartLines
                    .Select(line => new EstimateLineDecisionInput(
                        line.Id,
                        lineStatuses.TryGetValue(LineKey(line), out var status)
                            ? status
                            : (int)RepairOrderLineStatus.Approved))
                    .ToList(),
                estimateContext.Approval.IsCompany ? approverName : null,
                estimateContext.Approval.IsCompany ? approverRole : null,
                estimateContext.Approval.IsCompany ? contactId : null,
                decisionRemarks,
                decision == EstimateDecision.NeedsTime ? followUpDate : null);

            await Controller.RecordEstimateDecisionAsync(request);

            successMessage = recordedDecision switch
            {
                EstimateDecision.Approved =>
                    "Customer approved the estimate. The repair order moved to Approved.",
                EstimateDecision.PartiallyApproved =>
                    "Customer partially approved the estimate. The repair order moved to Approved.",
                EstimateDecision.Declined =>
                    "Customer declined the estimate. The repair order moved to Declined.",
                EstimateDecision.NeedsTime =>
                    $"Customer needs more time. The repair order moved to On Hold with a follow-up date of {followUpDate!.Value:yyyy-MM-dd}.",
                _ => "Customer answer recorded."
            };

            await LoadAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isRecording = false;
        }
    }

    private async Task DownloadPdfAsync()
    {
        if (estimateContext?.Estimate is null)
        {
            return;
        }

        isDownloading = true;
        errorMessage = null;

        try
        {
            var bytes = Controller.GenerateEstimatePdf(estimateContext);
            await JS.InvokeVoidAsync(
                "autoServeDownloadFile",
                $"{SanitizeFileName(estimateContext.Estimate.EstimateNo)}-estimate.pdf",
                "application/pdf",
                Convert.ToBase64String(bytes));
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isDownloading = false;
        }
    }

    private async Task PrintAsync() => await JS.InvokeVoidAsync("autoServePrint");

    private async Task CreateRevisionAsync()
    {
        isRevising = true;
        errorMessage = null;
        successMessage = null;
        warningMessage = null;

        try
        {
            await Controller.CreateEstimateRevisionAsync(Id, revisionReason);
            revisionReason = string.Empty;
            showRevision = false;
            successMessage = "A new draft estimate version was created. The previous version will be superseded when this draft is sent.";
            await LoadAsync();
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

    private async Task DiscardDraftAsync()
    {
        isDiscarding = true;
        errorMessage = null;
        successMessage = null;
        warningMessage = null;

        try
        {
            await Controller.DiscardEstimateDraftAsync(Id);
            successMessage = "The draft revision was discarded. The last sent version remains active.";
            await LoadAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isDiscarding = false;
        }
    }

    private async Task LoadDiffAsync()
    {
        if (estimateContext?.Estimate is null || selectedDiffId <= 0)
        {
            return;
        }

        errorMessage = null;
        try
        {
            versionDiff = await Controller.GetEstimateVersionDiffAsync(
                selectedDiffId,
                estimateContext.Estimate.Id);
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
    }

    private static string Money(decimal? value) =>
        value is null ? "—" : "₱" + value.Value.ToString("N2", CultureInfo.InvariantCulture);

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string StatusClass(int status) => status switch
    {
        (int)EstimateStatus.Draft => "est-draft",
        (int)EstimateStatus.Sent => "est-sent",
        (int)EstimateStatus.Approved => "est-approved",
        (int)EstimateStatus.Declined => "est-declined",
        (int)EstimateStatus.Superseded => "est-superseded",
        (int)EstimateStatus.PartiallyApproved => "est-partial",
        (int)EstimateStatus.NeedsTime => "est-needs-time",
        _ => "est-none"
    };

    private static string LineStatusClass(int status) => status switch
    {
        (int)RepairOrderLineStatus.Approved => "est-line-approved",
        (int)RepairOrderLineStatus.Declined => "est-line-declined",
        _ => "est-line-pending"
    };

    private static bool LineMatches(EstimateLineInput line, EstimateLineSnapshot snapshot) =>
        line.LineId == snapshot.LineId &&
        line.IsLabor == snapshot.IsLabor &&
        string.Equals(line.Description, snapshot.Description, StringComparison.Ordinal) &&
        line.IsCustomOrSpecial == snapshot.IsCustomOrSpecial &&
        line.Quantity == snapshot.Quantity &&
        line.UnitPrice == snapshot.UnitPrice &&
        line.IsDeleted == snapshot.IsDeleted;

    private sealed record EstimateLineSnapshot(
        int LineId,
        bool IsLabor,
        string Description,
        bool IsCustomOrSpecial,
        decimal Quantity,
        decimal? UnitPrice,
        bool IsDeleted);

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(character =>
            invalid.Contains(character) ? '-' : character).ToArray());

        return string.IsNullOrWhiteSpace(cleaned) ? "estimate" : cleaned;
    }
}
