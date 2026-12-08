using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FinancialLedger.Api.Data;

public sealed class EvaluationLedgerDbContextFactory : IDesignTimeDbContextFactory<EvaluationLedgerDbContext>
{
    public EvaluationLedgerDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Ledger")
            ?? "Host=localhost;Port=5432;Database=financial_ledger;Username=postgres;Password=postgres";
        var options = new DbContextOptionsBuilder<EvaluationLedgerDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new EvaluationLedgerDbContext(options);
    }
}
