using System.Data;
using FinancialLedger.Api.Contracts;
using FinancialLedger.Api.Data;
using FinancialLedger.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinancialLedger.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class LedgerController(EvaluationLedgerDbContext db) : ControllerBase
{
    [HttpPost("transfers")]
    public async Task<ActionResult<TransferResponse>> Transfer(
        TransferRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        idempotencyKey = idempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100)
            return BadRequest(new { error = "A non-empty Idempotency-Key header of at most 100 characters is required." });
        if (request.SourceAccountId == request.TargetAccountId)
            return BadRequest(new { error = "Source and target accounts must be different." });
        if (!LedgerRules.IsValidAmount(request.Amount))
            return BadRequest(new { error = "Amount must be positive and have no more than four decimal places." });

        var fingerprint = LedgerRules.TransferFingerprint(
            request.SourceAccountId,
            request.TargetAccountId,
            request.Amount);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var prior = await db.LedgerEntries.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.IdempotencyKey == idempotencyKey, cancellationToken);
        if (prior is not null)
        {
            if (prior.RequestFingerprint != fingerprint)
                return Conflict(new { error = "Idempotency-Key was already used with a different transfer request." });

            var balances = await db.Accounts.AsNoTracking()
                .Where(account => account.Id == prior.AccountId || account.Id == prior.CounterpartyAccountId)
                .ToDictionaryAsync(account => account.Id, account => account.Balance, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new TransferResponse(
                prior.TransactionNumber,
                prior.Status,
                prior.AccountId,
                prior.CounterpartyAccountId!.Value,
                prior.Amount,
                prior.CurrencyCode,
                balances[prior.AccountId],
                balances[prior.CounterpartyAccountId.Value],
                true,
                prior.CreatedAtUtc));
        }

        var accountIds = new[] { request.SourceAccountId, request.TargetAccountId };
        var accounts = await db.Accounts.Include(account => account.Customer)
            .Where(account => accountIds.Contains(account.Id))
            .OrderBy(account => account.Id)
            .ToListAsync(cancellationToken);
        var source = accounts.SingleOrDefault(account => account.Id == request.SourceAccountId);
        var target = accounts.SingleOrDefault(account => account.Id == request.TargetAccountId);
        if (source is null || target is null) return NotFound();
        if (!source.IsActive || !target.IsActive
            || source.Customer is not { IsActive: true }
            || target.Customer is not { IsActive: true })
            return Conflict(new { error = "Transfers require active source and target accounts and customers." });
        if (!string.Equals(source.CurrencyCode, target.CurrencyCode, StringComparison.Ordinal))
            return Conflict(new { error = "Transfers between different currencies are not supported." });
        if (source.Balance < request.Amount)
            return Conflict(new { error = "Insufficient balance." });

        source.Balance -= request.Amount;
        target.Balance += request.Amount;
        var now = DateTimeOffset.UtcNow;
        var entry = new EvaluationLedgerEntry
        {
            Id = Guid.NewGuid(),
            TransactionNumber = LedgerRules.NewTransactionNumber(),
            AccountId = source.Id,
            CounterpartyAccountId = target.Id,
            Type = EvaluationTransactionType.Transfer,
            Status = EvaluationTransactionStatus.Completed,
            Amount = request.Amount,
            CurrencyCode = source.CurrencyCode,
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = fingerprint,
            Description = request.Description?.Trim(),
            CreatedAtUtc = now
        };
        db.LedgerEntries.Add(entry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            var winner = await db.LedgerEntries.AsNoTracking()
                .SingleOrDefaultAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);
            if (winner is null) throw;
            if (winner.RequestFingerprint != fingerprint)
                return Conflict(new { error = "Idempotency-Key was already used with a different transfer request." });

            var balances = await db.Accounts.AsNoTracking()
                .Where(account => account.Id == winner.AccountId || account.Id == winner.CounterpartyAccountId)
                .ToDictionaryAsync(account => account.Id, account => account.Balance, cancellationToken);
            return Ok(new TransferResponse(
                winner.TransactionNumber,
                winner.Status,
                winner.AccountId,
                winner.CounterpartyAccountId!.Value,
                winner.Amount,
                winner.CurrencyCode,
                balances[winner.AccountId],
                balances[winner.CounterpartyAccountId.Value],
                true,
                winner.CreatedAtUtc));
        }

        return Ok(new TransferResponse(
            entry.TransactionNumber,
            entry.Status,
            source.Id,
            target.Id,
            entry.Amount,
            entry.CurrencyCode,
            source.Balance,
            target.Balance,
            false,
            entry.CreatedAtUtc));
    }

    [HttpGet("accounts/{accountId:guid}/ledger")]
    public async Task<ActionResult<PagedResponse<LedgerEntryResponse>>> GetHistory(
        Guid accountId,
        [FromQuery] DateTimeOffset? fromUtc,
        [FromQuery] DateTimeOffset? toUtc,
        [FromQuery] string? type,
        [FromQuery] decimal? minAmount,
        [FromQuery] decimal? maxAmount,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return BadRequest(new { error = "page must be positive and pageSize must be between 1 and 100." });
        if (fromUtc is not null && toUtc is not null && fromUtc > toUtc)
            return BadRequest(new { error = "fromUtc must be earlier than or equal to toUtc." });
        if (minAmount is < 0 || maxAmount is < 0 || (minAmount is not null && maxAmount is not null && minAmount > maxAmount))
            return BadRequest(new { error = "Amount filters must be non-negative and minAmount cannot exceed maxAmount." });
        if (!string.IsNullOrWhiteSpace(type)
            && (!Enum.TryParse<EvaluationTransactionType>(type, true, out _)
                || !Enum.IsDefined(typeof(EvaluationTransactionType), Enum.Parse<EvaluationTransactionType>(type, true))))
            return BadRequest(new { error = "type must be Deposit, Withdrawal, or Transfer." });
        if (!await db.Accounts.AnyAsync(account => account.Id == accountId, cancellationToken))
            return NotFound();

        var query = db.LedgerEntries.AsNoTracking()
            .Where(entry => entry.AccountId == accountId || entry.CounterpartyAccountId == accountId);
        if (fromUtc is not null) query = query.Where(entry => entry.CreatedAtUtc >= fromUtc.Value);
        if (toUtc is not null) query = query.Where(entry => entry.CreatedAtUtc <= toUtc.Value);
        if (!string.IsNullOrWhiteSpace(type))
        {
            var parsedType = Enum.Parse<EvaluationTransactionType>(type, true);
            query = query.Where(entry => entry.Type == parsedType);
        }
        if (minAmount is not null) query = query.Where(entry => entry.Amount >= minAmount.Value);
        if (maxAmount is not null) query = query.Where(entry => entry.Amount <= maxAmount.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var entries = await query.OrderByDescending(entry => entry.CreatedAtUtc)
            .ThenByDescending(entry => entry.TransactionNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var items = entries.Select(entry => ToResponse(entry, accountId)).ToArray();
        return Ok(new PagedResponse<LedgerEntryResponse>(items, page, pageSize, totalCount));
    }

    [HttpGet("accounts/{accountId:guid}/reports/{period}")]
    public async Task<ActionResult<LedgerReportResponse>> GetReport(
        Guid accountId,
        string period,
        [FromQuery] DateTimeOffset? asOfUtc,
        CancellationToken cancellationToken)
    {
        var window = LedgerRules.GetReportWindow(period, asOfUtc ?? DateTimeOffset.UtcNow);
        if (window is null)
            return BadRequest(new { error = "period must be daily, weekly, or monthly." });

        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
        if (account is null) return NotFound();

        var (startUtc, endUtc) = window.Value;
        var query = db.LedgerEntries.AsNoTracking()
            .Where(entry => entry.CreatedAtUtc >= startUtc
                && entry.CreatedAtUtc < endUtc
                && (entry.AccountId == accountId || entry.CounterpartyAccountId == accountId));
        var inflow = await query
            .Where(entry =>
                (entry.Type == EvaluationTransactionType.Deposit && entry.AccountId == accountId)
                || (entry.Type == EvaluationTransactionType.Transfer && entry.CounterpartyAccountId == accountId))
            .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;
        var outflow = await query
            .Where(entry =>
                (entry.Type == EvaluationTransactionType.Withdrawal && entry.AccountId == accountId)
                || (entry.Type == EvaluationTransactionType.Transfer && entry.AccountId == accountId))
            .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;
        var count = await query.CountAsync(cancellationToken);

        return Ok(new LedgerReportResponse(
            accountId,
            period.ToLowerInvariant(),
            startUtc,
            endUtc,
            inflow,
            outflow,
            inflow - outflow,
            count,
            account.Balance));
    }

    private static LedgerEntryResponse ToResponse(EvaluationLedgerEntry entry, Guid accountId)
    {
        var incoming = entry.Type switch
        {
            EvaluationTransactionType.Deposit => true,
            EvaluationTransactionType.Withdrawal => false,
            EvaluationTransactionType.Transfer => entry.CounterpartyAccountId == accountId,
            _ => false
        };
        var counterpartyAccountId = entry.Type == EvaluationTransactionType.Transfer
            ? entry.AccountId == accountId ? entry.CounterpartyAccountId : entry.AccountId
            : null;
        return new LedgerEntryResponse(
            entry.TransactionNumber,
            entry.Type,
            entry.Status,
            incoming ? "Incoming" : "Outgoing",
            accountId,
            counterpartyAccountId,
            entry.Amount,
            entry.CurrencyCode,
            entry.Description,
            entry.CreatedAtUtc);
    }
}
