using System.Net.Mail;
using System.Security.Claims;
using AutoServe.Entities.Customer;
using AutoServe.Services.Auth;
using Permissions = AutoServe.Services.Auth.Permissions;
using AutoServe.Services.Customers;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class Customers
{
    [Parameter] public int? Id { get; set; }

    private bool isCompany;
    private bool paysAfterService = true;
    private bool companyAccount;
    private bool canManageAccount;
    private string fullName = string.Empty;
    private string contactNumber = string.Empty;
    private string email = string.Empty;
    private string address = string.Empty;
    private string note = string.Empty;
    private CustomerStatus status = CustomerStatus.Active;

    // Company account fields
    private bool allowAccount = false;
    private int paymentTermsDays = 15;
    private decimal? creditLimit = null;

    private readonly List<ContactPerson> contacts = new() { new ContactPerson() };
    private int primaryContactIndex;

    private int branchId;
    private string customerNumberPreview = "—";
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();
    private string? successMessage;

    private bool IsEdit => Id is > 0;

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        _ = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out branchId);
        canManageAccount = authState.User.HasClaim(PermissionClaims.Type, Permissions.CompanyAccountsManage);

        var requiredPermission = IsEdit ? Permissions.CustomersEdit : Permissions.CustomersCreate;

        if (!authState.User.HasClaim(PermissionClaims.Type, requiredPermission))
        {
            Navigation.NavigateTo("/customers");
            return;
        }

        if (IsEdit)
        {
            await LoadCustomerAsync();
            return;
        }

        await RefreshPreviewAsync();
    }

    private async Task LoadCustomerAsync()
    {
        errorMessage = null;

        try
        {
            var detail = await Controller.GetDetailAsync(Id!.Value);

            if (detail is null)
            {
                errorMessage = "That customer could not be found. It may have been removed.";
                return;
            }

            var customer = detail.Customer;

            customerNumberPreview = customer.CustomerNo;
            isCompany = customer.CustomerType == CustomerType.Company;
            companyAccount = customer.PaymentTerm == PaymentTerms.CompanyAccount;
            paysAfterService = !companyAccount;
            fullName = customer.Name;
            contactNumber = customer.ContactNumber;
            email = customer.Email;
            address = customer.Address;
            note = customer.Note;
            status = customer.Status;
            allowAccount = customer.AllowAccount;
            paymentTermsDays = customer.PaymentTermsDays;
            creditLimit = customer.CreditLimit;

            contacts.Clear();

            foreach (var contact in detail.Contacts)
            {
                contacts.Add(new ContactPerson
                {
                    Id = contact.Id,
                    FullName = contact.FullName,
                    Position = contact.Position,
                    ContactNumber = contact.ContactNumber,
                    Email = contact.Email,
                    CanApproveRepairs = contact.CanApproveRepairs
                });
            }

            if (contacts.Count == 0)
            {
                contacts.Add(new ContactPerson());
            }

            primaryContactIndex = Math.Max(0,
                detail.Contacts.ToList().FindIndex(contact => contact.IsPrimary));

            if (primaryContactIndex < 0 || primaryContactIndex >= contacts.Count)
            {
                primaryContactIndex = 0;
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The customer could not be loaded. Please try again.";
        }
    }

    private async Task RefreshPreviewAsync()
    {
        if (branchId <= 0)
        {
            customerNumberPreview = "—";
            return;
        }

        try
        {
            customerNumberPreview = await Controller.PeekNextCustomerNumberAsync();
        }
        catch
        {
            customerNumberPreview = "—";
        }
    }

    private void AddContact()
    {
        contacts.Add(new ContactPerson());
    }

    private void RemoveContact(int index)
    {
        if (contacts.Count <= 1)
        {
            return;
        }

        contacts.RemoveAt(index);

        if (primaryContactIndex == index)
        {
            primaryContactIndex = 0;
        }
        else if (primaryContactIndex > index)
        {
            primaryContactIndex--;
        }
    }

    private void SetPrimaryContact(int index)
    {
        primaryContactIndex = index;
    }

    private void OnCustomerTypeChanged(ChangeEventArgs args)
    {
        isCompany = string.Equals(args.Value?.ToString(), "company", StringComparison.OrdinalIgnoreCase);

        if (isCompany)
        {
            paysAfterService = false;
            companyAccount = true;
        }
        else
        {
            companyAccount = false;
            paysAfterService = true;
        }
    }

    private void OnPaymentTermsChanged(ChangeEventArgs args)
    {
        var isCompanyAccount = string.Equals(
            args.Value?.ToString(), "company-account", StringComparison.OrdinalIgnoreCase);

        if (isCompanyAccount && !isCompany)
        {
            return;
        }

        companyAccount = isCompanyAccount;
        paysAfterService = !isCompanyAccount;
    }

    private async Task CancelAsync()
    {
        successMessage = null;

        if (IsEdit)
        {
            Navigation.NavigateTo($"/customers/{Id}");
            return;
        }

        ResetForm();
        await RefreshPreviewAsync();
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        errors = Controller.ValidateCustomer(
            fullName,
            contactNumber,
            email,
            isCompany,
            companyAccount,
            allowAccount,
            paymentTermsDays,
            creditLimit,
            contacts.Select(c => (c.FullName, c.ContactNumber, c.Email)).ToList());

        if (errors.Count > 0)
        {
            return;
        }

        if (!IsEdit && branchId <= 0)
        {
            errorMessage = "Cannot determine your branch. Sign in again and retry.";
            return;
        }

        // Account fields (enable, terms, credit limit) are only editable with CompanyAccounts.Manage;
        // the service enforces this, so non-managers simply submit the loaded (unchanged) values.
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        canManageAccount = authState.User.HasClaim(PermissionClaims.Type, Permissions.CompanyAccountsManage);

        isSaving = true;

        try
        {
            var customer = new Customer
            {
                CustomerType = isCompany ? CustomerType.Company : CustomerType.Individual,
                Name = fullName.Trim(),
                ContactNumber = contactNumber.Trim(),
                Email = Clean(email),
                Address = Clean(address),
                PaymentTerm = isCompany && companyAccount
                    ? PaymentTerms.CompanyAccount
                    : PaymentTerms.PaysAfterService,
                Note = Clean(note),
                Status = status,
                AllowAccount = isCompany && companyAccount && allowAccount,
                PaymentTermsDays = paymentTermsDays,
                CreditLimit = creditLimit
            };

            var contactEntities = BuildContacts();

            if (IsEdit)
            {
                var updated = await Controller.UpdateAsync(Id!.Value, customer, contactEntities);
                successMessage = $"Customer {updated.CustomerNo} saved.";
                Navigation.NavigateTo($"/customers/{updated.Id}");
                return;
            }

            var created = await Controller.CreateAsync(customer, contactEntities, branchId);

            successMessage = $"Customer {created.CustomerNo} ({created.Name}) saved.";
            ResetForm();
            await RefreshPreviewAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The customer could not be saved. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }

    private IReadOnlyList<CustomerContacts> BuildContacts()
    {
        if (!isCompany)
        {
            return Array.Empty<CustomerContacts>();
        }

        var primaryIndex = primaryContactIndex >= 0 && primaryContactIndex < contacts.Count
            ? primaryContactIndex
            : 0;

        return contacts
            .Select((contact, index) => new CustomerContacts
            {
                Id = contact.Id,
                FullName = contact.FullName.Trim(),
                Position = Clean(contact.Position),
                ContactNumber = contact.ContactNumber.Trim(),
                Email = Clean(contact.Email),
                CanApproveRepairs = contact.CanApproveRepairs,
                IsPrimary = index == primaryIndex
            })
            .ToList();
    }

    private List<string> Validate()
    {
        var results = new List<string>();

        if (string.IsNullOrWhiteSpace(fullName))
        {
            results.Add("Full name is required.");
        }

        if (string.IsNullOrWhiteSpace(contactNumber))
        {
            results.Add("Contact number is required.");
        }

        if (!string.IsNullOrWhiteSpace(email) && !IsValidEmail(email))
        {
            results.Add("Enter a valid customer email address.");
        }

        if (isCompany && contacts.Count == 0)
        {
            results.Add("Add at least one contact person for a company customer.");
        }

        if (isCompany)
        {
            for (var i = 0; i < contacts.Count; i++)
            {
                var contact = contacts[i];
                var label = $"Contact person {i + 1}";

                if (string.IsNullOrWhiteSpace(contact.FullName))
                {
                    results.Add($"{label}: full name is required.");
                }

                if (string.IsNullOrWhiteSpace(contact.ContactNumber))
                {
                    results.Add($"{label}: contact number is required.");
                }

                if (!string.IsNullOrWhiteSpace(contact.Email) && !IsValidEmail(contact.Email))
                {
                    results.Add($"{label}: enter a valid email address.");
                }
            }
        }

        if (isCompany && companyAccount && allowAccount)
        {
            if (paymentTermsDays < 0)
            {
                results.Add("Payment terms (days) cannot be negative.");
            }

            if (creditLimit.HasValue && creditLimit.Value < 0)
            {
                results.Add("Credit limit cannot be negative.");
            }
        }

        return results;
    }

    private static bool IsValidEmail(string value) =>
        MailAddress.TryCreate(value.Trim(), out _);

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;

    private void ResetForm()
    {
        isCompany = false;
        paysAfterService = true;
        companyAccount = false;
        fullName = string.Empty;
        contactNumber = string.Empty;
        email = string.Empty;
        address = string.Empty;
        note = string.Empty;
        status = CustomerStatus.Active;
        allowAccount = false;
        paymentTermsDays = 15;
        creditLimit = null;
        contacts.Clear();
        contacts.Add(new ContactPerson());
        primaryContactIndex = 0;
        errors = Array.Empty<string>();
        errorMessage = null;
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string BranchSuffix(ClaimsPrincipal user)
    {
        var branch = user.FindFirst("branch")?.Value;
        return string.IsNullOrWhiteSpace(branch) ? string.Empty : $", {branch}";
    }

    private sealed class ContactPerson
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Position { get; set; } = string.Empty;
        public string ContactNumber { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool CanApproveRepairs { get; set; }
    }
}
