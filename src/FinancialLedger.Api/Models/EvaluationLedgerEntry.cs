using System.ComponentModel.DataAnnotations;

namespace FinancialLedger.Api.Models;

public enum EvaluationTransactionType
{
    Deposit,
    Withdrawal,
    Transfer
}

public enum EvaluationTransactionStatus
{
    Completed
}

public sealed class EvaluationLedgerEntry
{
    public Guid Id { get; set; }

    [MaxLength(48)]
    public string TransactionNumber { get; set; } = string.Empty;

    public Guid AccountId { get; set; }
    public EvaluationAccount? Account { get; set; }
    public Guid? CounterpartyAccountId { get; set; }
    public EvaluationTransactionType Type { get; set; }
    public EvaluationTransactionStatus Status { get; set; } = EvaluationTransactionStatus.Completed;
    public decimal Amount { get; set; }

    [MaxLength(3)]
    public string CurrencyCode { get; set; } = "TRY";

    [MaxLength(100)]
    public string? IdempotencyKey { get; set; }

    [MaxLength(64)]
    public string? RequestFingerprint { get; set; }

    [MaxLength(240)]
    public string? Description { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
