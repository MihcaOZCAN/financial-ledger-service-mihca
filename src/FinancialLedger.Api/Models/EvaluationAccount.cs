using System.ComponentModel.DataAnnotations;

namespace FinancialLedger.Api.Models;

public sealed class EvaluationAccount
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public EvaluationCustomer? Customer { get; set; }

    [MaxLength(40)]
    public string AccountNumber { get; set; } = string.Empty;

    [MaxLength(3)]
    public string CurrencyCode { get; set; } = "TRY";

    public decimal Balance { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public ICollection<EvaluationLedgerEntry> LedgerEntries { get; set; } = new List<EvaluationLedgerEntry>();
}
