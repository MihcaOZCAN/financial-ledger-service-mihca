using FinancialLedger.Api.Contracts;
using FinancialLedger.Api.Data;
using FinancialLedger.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinancialLedger.Api.Controllers;

[ApiController]
[Route("api/customers")]
public sealed class CustomersController(EvaluationLedgerDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CustomerResponse>> Create(
        CreateCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var customer = new EvaluationCustomer
        {
            Id = Guid.NewGuid(),
            CustomerNumber = LedgerRules.NewCustomerNumber(),
            Name = request.Name.Trim(),
            Email = request.Email?.Trim(),
            Phone = request.Phone?.Trim(),
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { customerId = customer.Id }, ToResponse(customer));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CustomerResponse>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return BadRequest(new { error = "page must be positive and pageSize must be between 1 and 100." });

        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(customer =>
                customer.Name.Contains(term)
                || customer.CustomerNumber.Contains(term)
                || (customer.Email != null && customer.Email.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var customers = await query.OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var items = customers.Select(ToResponse).ToArray();
        return Ok(new PagedResponse<CustomerResponse>(items, page, pageSize, totalCount));
    }

    [HttpGet("{customerId:guid}")]
    public async Task<ActionResult<CustomerResponse>> Get(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken);
        return customer is null ? NotFound() : Ok(ToResponse(customer));
    }

    [HttpPut("{customerId:guid}")]
    public async Task<ActionResult<CustomerResponse>> Update(
        Guid customerId,
        UpdateCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();

        customer.Name = request.Name.Trim();
        customer.Email = request.Email?.Trim();
        customer.Phone = request.Phone?.Trim();
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(customer));
    }

    [HttpPatch("{customerId:guid}/status")]
    public async Task<ActionResult<CustomerResponse>> SetStatus(
        Guid customerId,
        SetStatusRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();

        customer.IsActive = request.IsActive;
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(customer));
    }

    [HttpPost("{customerId:guid}/accounts")]
    public async Task<ActionResult<AccountResponse>> OpenAccount(
        Guid customerId,
        OpenAccountRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();
        if (!customer.IsActive)
            return Conflict(new { error = "Accounts cannot be opened for inactive customers." });

        var account = new EvaluationAccount
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            AccountNumber = LedgerRules.NewAccountNumber(),
            CurrencyCode = request.CurrencyCode,
            Balance = 0m,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(
            nameof(AccountsController.Get),
            "Accounts",
            new { accountId = account.Id },
            ToResponse(account));
    }

    [HttpGet("{customerId:guid}/accounts")]
    public async Task<ActionResult<IReadOnlyList<AccountResponse>>> ListAccounts(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        if (!await db.Customers.AnyAsync(customer => customer.Id == customerId, cancellationToken))
            return NotFound();

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => account.CustomerId == customerId)
            .OrderBy(account => account.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return Ok(accounts.Select(ToResponse).ToArray());
    }

    internal static CustomerResponse ToResponse(EvaluationCustomer customer) =>
        new(customer.Id, customer.CustomerNumber, customer.Name, customer.Email, customer.Phone,
            customer.IsActive, customer.CreatedAtUtc, customer.UpdatedAtUtc);

    internal static AccountResponse ToResponse(EvaluationAccount account) =>
        new(account.Id, account.CustomerId, account.AccountNumber, account.CurrencyCode,
            account.Balance, account.IsActive, account.CreatedAtUtc);
}
