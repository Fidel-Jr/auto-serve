using AutoServe.Entities.Technician;
using AutoServe.Services.Technicians;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class Technicians
{
    [Parameter] public int? Id { get; set; }

    private IReadOnlyList<BranchOption> branches = Array.Empty<BranchOption>();
    private int branchId;
    private string technicianNumberPreview = "—";
    private string firstName = string.Empty;
    private string lastName = string.Empty;
    private string contactNumber = string.Empty;
    private string dateHired = string.Empty;
    private string specialization = string.Empty;
    private TechnicianStatus technicianStatus = TechnicianStatus.Active;
    private int defaultBranchId;
    private bool isBranchLocked;
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();
    private string? successMessage;

    private bool IsEdit => Id is > 0;

    private string SummaryName
    {
        get
        {
            var name = $"{firstName.Trim()} {lastName.Trim()}".Trim();
            return string.IsNullOrWhiteSpace(name) ? "—" : name;
        }
    }

    private string SummarySpecialization =>
        string.IsNullOrWhiteSpace(specialization) ? "General" : specialization.Trim();

    private string BranchName =>
        branches.FirstOrDefault(branch => branch.Id == branchId)?.Name
        ?? (branches.Count > 0 ? branches[0].Name : "—");

    private string StatusName => technicianStatus switch
    {
        TechnicianStatus.Active => "Available",
        TechnicianStatus.OnLeave => "On leave",
        TechnicianStatus.Inactive => "Inactive",
        _ => "Available"
    };

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        isBranchLocked = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out defaultBranchId) && defaultBranchId > 0;

        try
        {
            branches = await Controller.GetBranchOptionsAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        if (branches.Count > 0 && defaultBranchId <= 0)
        {
            defaultBranchId = branches[0].Id;
        }

        if (IsEdit)
        {
            await LoadTechnicianAsync();
            return;
        }

        branchId = defaultBranchId;

        try
        {
            technicianNumberPreview = await Controller.PeekNextTechnicianNumberAsync();
        }
        catch
        {
            technicianNumberPreview = "—";
        }
    }

    private async Task LoadTechnicianAsync()
    {
        errorMessage = null;

        try
        {
            var technician = await Controller.GetByIdAsync(Id!.Value);

            if (technician is null)
            {
                errorMessage = "That technician could not be found. It may have been removed.";
                return;
            }

            technicianNumberPreview = technician.TechnicianNo;
            firstName = technician.FirstName;
            lastName = technician.LastName;
            contactNumber = technician.ContactNumber;
            specialization = technician.Specialization;
            branchId = technician.BranchId;
            technicianStatus = technician.Status;
            dateHired = technician.DateHired.Year < 1900
                ? string.Empty
                : technician.DateHired.ToString("yyyy-MM-dd");
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The technician could not be loaded. Please try again.";
        }
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        errors = Controller.ValidateTechnician(firstName, lastName, branchId, dateHired);

        if (errors.Count > 0)
        {
            return;
        }

        if (branchId <= 0)
        {
            errorMessage = "Select a branch for this technician.";
            return;
        }

        isSaving = true;

        try
        {
            var dateHiredValue = string.IsNullOrWhiteSpace(dateHired)
                ? DateOnly.FromDateTime(DateTime.Today)
                : DateOnly.Parse(dateHired);

            var technician = new Technician
            {
                BranchId = branchId,
                FirstName = firstName.Trim(),
                LastName = lastName.Trim(),
                ContactNumber = contactNumber.Trim(),
                Specialization = specialization.Trim(),
                DateHired = dateHiredValue,
                Status = technicianStatus
            };

            if (IsEdit)
            {
                var updated = await Controller.UpdateAsync(Id!.Value, technician);
                successMessage = $"Technician {updated.TechnicianNo} saved.";
                Navigation.NavigateTo($"/technicians/{updated.Id}");
                return;
            }

            var created = await Controller.CreateAsync(technician, branchId);
            successMessage = $"Technician {created.TechnicianNo} ({created.FirstName} {created.LastName}) saved.";
            Navigation.NavigateTo($"/technicians/{created.Id}");
        }
        catch (InvalidOperationException exception)
        {
            errorMessage = exception.Message;
        }
        catch (FormatException)
        {
            errorMessage = "Enter a valid date hired.";
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The technician could not be saved. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
