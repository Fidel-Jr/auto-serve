using System.Net.Mail;
using AutoServe.Entities.Customer;
using AutoServe.Services.Customers;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Customers module, coordinating between the Blazor views and customer services.
/// </summary>
public sealed class CustomersController
{
    private readonly ICustomerService _customerService;

    public CustomersController(ICustomerService customerService)
    {
        _customerService = customerService;
    }

    public Task<CustomerListStats> GetStatsAsync() =>
        _customerService.GetStatsAsync();

    public Task<IReadOnlyList<CustomerBranchOption>> GetBranchesAsync() =>
        _customerService.GetBranchesAsync();

    public Task<CustomerPage> GetPageAsync(CustomerListFilter filter) =>
        _customerService.GetPageAsync(filter);

    public Task<CustomerProfile?> GetDetailAsync(int id) =>
        _customerService.GetDetailAsync(id);

    public Task<string> PeekNextCustomerNumberAsync() =>
        _customerService.PeekNextCustomerNumberAsync();

    public Task<Customer> CreateAsync(Customer customer, IReadOnlyList<CustomerContacts> contacts, int branchId) =>
        _customerService.CreateAsync(customer, contacts, branchId);

    public Task<Customer> UpdateAsync(int id, Customer customer, IReadOnlyList<CustomerContacts> contacts) =>
        _customerService.UpdateAsync(id, customer, contacts);

    public List<string> ValidateCustomer(
        string fullName,
        string contactNumber,
        string email,
        bool isCompany,
        bool companyAccount,
        bool allowAccount,
        int paymentTermsDays,
        decimal? creditLimit,
        IReadOnlyList<(string FullName, string ContactNumber, string Email)> contacts)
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
}
