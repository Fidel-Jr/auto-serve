using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Catalog;
using AutoServe.Services.CheckIn;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Check-In, Repair Orders, Job Card, and Estimates module.
/// </summary>
public sealed class RepairOrdersController
{
    private readonly ICheckInService _checkInService;
    private readonly IRepairOrderService _repairOrderService;
    private readonly IStatusWorkflowService _statusWorkflowService;
    private readonly IJobCardPdfService _jobCardPdfService;
    private readonly IEstimateService _estimateService;
    private readonly IEstimatePdfService _estimatePdfService;
    private readonly IServiceCatalogService _serviceCatalog;
    private readonly IPartsCatalogService _partsCatalog;

    public RepairOrdersController(
        ICheckInService checkInService,
        IRepairOrderService repairOrderService,
        IStatusWorkflowService statusWorkflowService,
        IJobCardPdfService jobCardPdfService,
        IEstimateService estimateService,
        IEstimatePdfService estimatePdfService,
        IServiceCatalogService serviceCatalog,
        IPartsCatalogService partsCatalog)
    {
        _checkInService = checkInService;
        _repairOrderService = repairOrderService;
        _statusWorkflowService = statusWorkflowService;
        _jobCardPdfService = jobCardPdfService;
        _estimateService = estimateService;
        _estimatePdfService = estimatePdfService;
        _serviceCatalog = serviceCatalog;
        _partsCatalog = partsCatalog;
    }

    // --- Check-In ---
    public Task<IReadOnlyList<CheckInCustomerOption>> GetRecentCustomersAsync() =>
        _checkInService.GetRecentCustomersAsync();

    public Task<CheckInSearchResult> SearchCheckInAsync(string query) =>
        _checkInService.SearchAsync(query);

    public Task<IReadOnlyList<CheckInVehicleOption>> GetCustomerVehiclesAsync(int customerId) =>
        _checkInService.GetCustomerVehiclesAsync(customerId);

    public Task<CheckInRepairOrderContext?> GetCheckInContextAsync(int customerId, int vehicleId) =>
        _repairOrderService.GetCheckInContextAsync(customerId, vehicleId);

    // --- Repair Orders ---
    public Task<RepairOrderListContext> GetListContextAsync(int? branchId = null) =>
        _repairOrderService.GetListContextAsync(branchId);

    public Task<RepairOrderPage> GetPageAsync(RepairOrderListFilter filter) =>
        _repairOrderService.GetPageAsync(filter);

    public Task<RepairOrder> CreateRepairOrderAsync(CreateRepairOrderRequest request) =>
        _repairOrderService.CreateAsync(request);

    public Task UpdateRepairOrderAsync(UpdateRepairOrderRequest request) =>
        _repairOrderService.UpdateAsync(request);

    public Task CancelRepairOrderAsync(CancelRepairOrderRequest request) =>
        _repairOrderService.CancelAsync(request);

    public Task EncodeJobCardAsync(EncodeJobCardRequest request) =>
        _repairOrderService.EncodeJobCardAsync(request);

    public Task StartWorkAsync(int id) =>
        _repairOrderService.StartWorkAsync(id);

    public Task MarkAwaitingPartsAsync(MarkAwaitingPartsRequest request) =>
        _repairOrderService.MarkAwaitingPartsAsync(request);

    public Task<RepairOrderJobCard?> GetJobCardAsync(int id) =>
        _repairOrderService.GetJobCardAsync(id);

    public Task<JobCardEncodingContext?> GetJobCardEncodingAsync(int id) =>
        _repairOrderService.GetJobCardEncodingAsync(id);

    public Task<RepairOrderCompletionContext?> GetCompletionContextAsync(int id) =>
        _repairOrderService.GetCompletionContextAsync(id);

    public Task CompleteRepairOrderAsync(CompleteRepairOrderRequest request) =>
        _repairOrderService.CompleteAsync(request);

    public Task ChangeStatusAsync(ChangeRepairOrderStatusRequest request) =>
        _statusWorkflowService.ChangeStatusAsync(request);

    public byte[] GenerateJobCardPdf(RepairOrderJobCard jobCard) =>
        _jobCardPdfService.Generate(jobCard);

    // --- Estimates ---
    public Task<EstimateListContext> GetEstimateListContextAsync(int? branchId = null) =>
        _estimateService.GetListContextAsync(branchId);

    public Task<EstimateQueuePage> GetEstimateQueuePageAsync(EstimateListFilter filter) =>
        _estimateService.GetQueuePageAsync(filter);

    public Task<EstimateContext?> GetEstimateContextAsync(int repairOrderId) =>
        _estimateService.GetContextAsync(repairOrderId);

    public Task<SaveEstimateResult> SaveEstimateDraftAsync(SaveEstimateRequest request) =>
        _estimateService.SaveDraftAsync(request);

    public Task<Estimate> SendEstimateAsync(SaveEstimateRequest request) =>
        _estimateService.SendAsync(request);

    public Task RecordEstimateDecisionAsync(RecordEstimateDecisionRequest request) =>
        _estimateService.RecordDecisionAsync(request);

    public Task CreateEstimateRevisionAsync(int repairOrderId, string reason) =>
        _estimateService.CreateRevisionAsync(repairOrderId, reason);

    public Task DiscardEstimateDraftAsync(int repairOrderId) =>
        _estimateService.DiscardDraftAsync(repairOrderId);

    public Task<EstimateVersionDiff?> GetEstimateVersionDiffAsync(int repairOrderId, int version) =>
        _estimateService.GetVersionDiffAsync(repairOrderId, version);

    public byte[] GenerateEstimatePdf(EstimateContext context) =>
        _estimatePdfService.Generate(context);

    public Task<ServicePage> GetServiceCatalogPageAsync(ServiceListFilter filter) =>
        _serviceCatalog.GetPageAsync(filter);

    public Task<PartPage> GetPartsCatalogPageAsync(PartListFilter filter) =>
        _partsCatalog.GetPageAsync(filter);
}
