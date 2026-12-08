using System.ComponentModel.DataAnnotations;

namespace FinancialLedger.Api.Models;

public sealed class EvaluationCustomer
{
    public Guid Id { get; set; }

    [MaxLength(40)]
    public string CustomerNumber { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(254)]
    public string? Email { get; set; }

    [MaxLength(32)]
    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public ICollection<EvaluationAccount> Accounts { get; set; } = new List<EvaluationAccount>();
}
