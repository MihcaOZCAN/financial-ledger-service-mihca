using FinancialLedger.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialLedger.Tests.Integration;

public sealed class LedgerApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public LedgerApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EvaluationLedgerDbContext>>();
            services.RemoveAll<EvaluationLedgerDbContext>();
            services.AddDbContext<EvaluationLedgerDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public async Task<HttpClient> CreateInitializedClientAsync()
    {
        var client = CreateClient();
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EvaluationLedgerDbContext>();
        await db.Database.EnsureCreatedAsync();
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _connection.Dispose();
        base.Dispose(disposing);
    }
}
