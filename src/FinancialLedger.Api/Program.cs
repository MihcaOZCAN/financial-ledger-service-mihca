using System.Text.Json.Serialization;
using System.Net.Sockets;
using FinancialLedger.Api;
using FinancialLedger.Api.Data;
using FinancialLedger.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var isTesting = builder.Environment.IsEnvironment("Testing");
var postgresRequested = string.Equals(
    builder.Configuration["DatabaseProvider"],
    "Postgres",
    StringComparison.OrdinalIgnoreCase);
var postgresConnectionString = builder.Configuration.GetConnectionString("Ledger");
var usePostgres = !isTesting
    && postgresRequested
    && await IsPostgresAvailableAsync(postgresConnectionString);
var connectionString = usePostgres
    ? postgresConnectionString!
    : "Data Source=financial_ledger_dev.db";

if (!isTesting)
{
    builder.Services.AddDbContext<EvaluationLedgerDbContext>(options =>
    {
        if (usePostgres)
            options.UseNpgsql(connectionString);
        else
            options.UseSqlite(connectionString);
    });
}
builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddOpenApi();

var app = builder.Build();

if (!isTesting && postgresRequested && !usePostgres)
    app.Logger.LogWarning(
        "PostgreSQL was requested but its configured endpoint is unavailable; using the local SQLite database instead.");
else if (!isTesting && !postgresRequested)
    app.Logger.LogInformation("Using the local SQLite database for this run.");

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EvaluationLedgerDbContext>();
    if (!isTesting)
    {
        if (usePostgres)
            await db.Database.MigrateAsync();
        else
            await db.Database.EnsureCreatedAsync();
    }
}

app.UseSwagger();
app.UseSwaggerUI();
app.MapOpenApi();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapGet("/api/ledger/{transactionNumber}", async (
    string transactionNumber,
    EvaluationLedgerDbContext db,
    CancellationToken cancellationToken) =>
{
    var entry = await db.LedgerEntries.AsNoTracking()
        .SingleOrDefaultAsync(item => item.TransactionNumber == transactionNumber, cancellationToken);
    return entry is null
        ? Results.NotFound()
        : Results.Ok(new
        {
            entry.TransactionNumber,
            entry.Type,
            entry.Status,
            entry.AccountId,
            entry.CounterpartyAccountId,
            entry.Amount,
            entry.CurrencyCode,
            entry.Description,
            entry.CreatedAtUtc
        });
});
app.MapGet("/api/accounts/{accountId:guid}/report", async (
    Guid accountId,
    string period,
    DateTimeOffset? asOfUtc,
    EvaluationLedgerDbContext db,
    CancellationToken cancellationToken) =>
{
    var window = LedgerRules.GetReportWindow(period, asOfUtc ?? DateTimeOffset.UtcNow);
    if (window is null)
        return Results.BadRequest(new { error = "period must be daily, weekly, or monthly." });

    var account = await db.Accounts.AsNoTracking()
        .SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
    if (account is null)
        return Results.NotFound();

    var (startUtc, endUtc) = window.Value;
    var entries = db.LedgerEntries.AsNoTracking()
        .Where(entry => entry.CreatedAtUtc >= startUtc
            && entry.CreatedAtUtc < endUtc
            && (entry.AccountId == accountId || entry.CounterpartyAccountId == accountId));
    var inflow = await entries
        .Where(entry =>
            (entry.Type == EvaluationTransactionType.Deposit && entry.AccountId == accountId)
            || (entry.Type == EvaluationTransactionType.Transfer && entry.CounterpartyAccountId == accountId))
        .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;
    var outflow = await entries
        .Where(entry =>
            (entry.Type == EvaluationTransactionType.Withdrawal && entry.AccountId == accountId)
            || (entry.Type == EvaluationTransactionType.Transfer && entry.AccountId == accountId))
        .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;
    var completedCount = await entries.CountAsync(
        entry => entry.Status == EvaluationTransactionStatus.Completed,
        cancellationToken);
    var failedCount = await entries.CountAsync(
        entry => entry.Status != EvaluationTransactionStatus.Completed,
        cancellationToken);

    return Results.Ok(new
    {
        accountId,
        period = period.ToLowerInvariant(),
        startUtc,
        endUtc,
        inflow,
        outflow,
        netChange = inflow - outflow,
        completedCount,
        failedCount,
        currentBalance = account.Balance
    });
});
app.Run();

static async Task<bool> IsPostgresAvailableAsync(string? connectionString)
{
    if (string.IsNullOrWhiteSpace(connectionString))
        return false;

    try
    {
        var postgres = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(postgres.Host))
            return false;

        using var client = new TcpClient();
        await client.ConnectAsync(postgres.Host, postgres.Port)
            .WaitAsync(TimeSpan.FromSeconds(1));
        return true;
    }
    catch (SocketException)
    {
        return false;
    }
    catch (TimeoutException)
    {
        return false;
    }
    catch (ArgumentException)
    {
        return false;
    }
}

public partial class Program { }
