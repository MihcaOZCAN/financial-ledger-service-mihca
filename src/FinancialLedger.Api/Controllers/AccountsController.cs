using System.Data;
using FinancialLedger.Api.Contracts;
using FinancialLedger.Api.Data;
using FinancialLedger.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinancialLedger.Api.Controllers;

[ApiController]
[Route("api/accounts")]
public sealed class AccountsController(EvaluationLedgerDbContext db) : ControllerBase
{
    [HttpGet("{accountId:guid}")]
    public async Task<ActionResult<AccountResponse>> Get(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
        return account is null ? NotFound() : Ok(CustomersController.ToResponse(account));
    }

    [HttpPatch("{accountId:guid}/status")]
    public async Task<ActionResult<AccountResponse>> SetStatus(
        Guid accountId,
        SetStatusRequest request,
        CancellationToken cancellationToken)
    {
        var account = await db.Accounts.SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
        if (account is null) return NotFound();
        account.IsActive = request.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(CustomersController.ToResponse(account));
    }

    [HttpPost("{accountId:guid}/deposit")]
    public Task<ActionResult<MoneyMutationResponse>> Deposit(
        Guid accountId,
        MoneyMutationRequest request,
        CancellationToken cancellationToken) =>
        Mutate(accountId, request, EvaluationTransactionType.Deposit, cancellationToken);

    [HttpPost("{accountId:guid}/withdraw")]
    public Task<ActionResult<MoneyMutationResponse>> Withdraw(
        Guid accountId,
        MoneyMutationRequest request,
        CancellationToken cancellationToken) =>
        Mutate(accountId, request, EvaluationTransactionType.Withdrawal, cancellationToken);

    private async Task<ActionResult<MoneyMutationResponse>> Mutate(
        Guid accountId,
        MoneyMutationRequest request,
        EvaluationTransactionType type,
        CancellationToken cancellationToken)
    {
        if (!LedgerRules.IsValidAmount(request.Amount))
            return BadRequest(new { error = "Amount must be positive and have no more than four decimal places." });

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var account = await db.Accounts.Include(item => item.Customer)
            .SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
        if (account is null) return NotFound();
        if (!account.IsActive || account.Customer is not { IsActive: true })
            return Conflict(new { error = "Transactions require an active account and customer." });
        if (type == EvaluationTransactionType.Withdrawal && account.Balance < request.Amount)
            return Conflict(new { error = "Insufficient balance." });

        account.Balance = type == EvaluationTransactionType.Deposit
            ? account.Balance + request.Amount
            : account.Balance - request.Amount;
        var now = DateTimeOffset.UtcNow;
        var entry = new EvaluationLedgerEntry
        {
            Id = Guid.NewGuid(),
            TransactionNumber = LedgerRules.NewTransactionNumber(),
            AccountId = account.Id,
            Type = type,
            Status = EvaluationTransactionStatus.Completed,
            Amount = request.Amount,
            CurrencyCode = account.CurrencyCode,
            Description = request.Description?.Trim(),
            CreatedAtUtc = now
        };
        db.LedgerEntries.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new MoneyMutationResponse(
            entry.TransactionNumber,
            entry.Type,
            entry.Status,
            account.Id,
            entry.Amount,
            entry.CurrencyCode,
            account.Balance,
            entry.CreatedAtUtc));
    }
}
