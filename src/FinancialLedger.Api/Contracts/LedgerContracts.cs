using System.ComponentModel.DataAnnotations;
using FinancialLedger.Api.Models;

namespace FinancialLedger.Api.Contracts;

public class CreateCustomerRequest
{
    [Required, StringLength(160, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [EmailAddress, StringLength(254)]
    public string? Email { get; init; }

    [StringLength(32)]
    public string? Phone { get; init; }
}

public sealed class UpdateCustomerRequest : CreateCustomerRequest
{
}

public sealed class SetStatusRequest
{
    public bool IsActive { get; init; }
}

public sealed class OpenAccountRequest
{
    [Required, RegularExpression("^[A-Z]{3}$")]
    public string CurrencyCode { get; init; } = "TRY";
}

public sealed class MoneyMutationRequest
{
    public decimal Amount { get; init; }

    [StringLength(240)]
    public string? Description { get; init; }
}

public sealed class TransferRequest
{
    public Guid SourceAccountId { get; init; }
    public Guid TargetAccountId { get; init; }
    public decimal Amount { get; init; }

    [StringLength(240)]
    public string? Description { get; init; }
}

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record CustomerResponse(
    Guid Id,
    string CustomerNumber,
    string Name,
    string? Email,
    string? Phone,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AccountResponse(
    Guid Id,
    Guid CustomerId,
    string AccountNumber,
    string CurrencyCode,
    decimal Balance,
    bool IsActive,
    DateTimeOffset CreatedAtUtc);

public sealed record MoneyMutationResponse(
    string TransactionNumber,
    EvaluationTransactionType Type,
    EvaluationTransactionStatus Status,
    Guid AccountId,
    decimal Amount,
    string CurrencyCode,
    decimal BalanceAfter,
    DateTimeOffset CreatedAtUtc);

public sealed record TransferResponse(
    string TransactionNumber,
    EvaluationTransactionStatus Status,
    Guid SourceAccountId,
    Guid TargetAccountId,
    decimal Amount,
    string CurrencyCode,
    decimal SourceBalanceAfter,
    decimal TargetBalanceAfter,
    bool IsReplay,
    DateTimeOffset CreatedAtUtc);

public sealed record LedgerEntryResponse(
    string TransactionNumber,
    EvaluationTransactionType Type,
    EvaluationTransactionStatus Status,
    string Direction,
    Guid AccountId,
    Guid? CounterpartyAccountId,
    decimal Amount,
    string CurrencyCode,
    string? Description,
    DateTimeOffset CreatedAtUtc);

public sealed record LedgerReportResponse(
    Guid AccountId,
    string Period,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    decimal Inflow,
    decimal Outflow,
    decimal NetChange,
    int TransactionCount,
    decimal CurrentBalance);
