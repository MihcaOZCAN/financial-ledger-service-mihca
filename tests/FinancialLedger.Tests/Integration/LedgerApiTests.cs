using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialLedger.Api.Contracts;
using FinancialLedger.Api.Data;
using FinancialLedger.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialLedger.Tests.Integration;

public sealed class LedgerApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task CustomersAccountsAndMoneyMovementsPreserveDecimalBalancesAndIdempotency()
    {
        using var factory = new LedgerApiFactory();
        using var client = await factory.CreateInitializedClientAsync();
        var (customerId, sourceId, targetId) = await CreateCustomerAndAccounts(client);

        var update = await client.PutAsJsonAsync($"/api/customers/{customerId}", new
        {
            name = "Updated Ledger Customer",
            email = "updated@example.test",
            phone = "+905551112233"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var deposit = await client.PostAsJsonAsync($"/api/accounts/{sourceId}/deposit", new
        {
            amount = 100.1234m,
            description = "Opening deposit"
        });
        Assert.Equal(HttpStatusCode.OK, deposit.StatusCode);
        var depositResult = await deposit.Content.ReadFromJsonAsync<MoneyMutationResponse>(JsonOptions);
        Assert.NotNull(depositResult);
        Assert.Equal(100.1234m, depositResult.BalanceAfter);

        var withdrawal = await client.PostAsJsonAsync($"/api/accounts/{sourceId}/withdraw", new
        {
            amount = 10.1001m,
            description = "Cash withdrawal"
        });
        Assert.Equal(HttpStatusCode.OK, withdrawal.StatusCode);

        var transferRequest = new
        {
            sourceAccountId = sourceId,
            targetAccountId = targetId,
            amount = 20.0001m,
            description = "Internal transfer"
        };
        using var firstTransfer = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(transferRequest)
        };
        firstTransfer.Headers.Add("Idempotency-Key", "case-transfer-001");
        var firstResponse = await client.SendAsync(firstTransfer);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<TransferResponse>(JsonOptions);
        Assert.NotNull(first);
        Assert.False(first.IsReplay);
        Assert.Equal(70.0232m, first.SourceBalanceAfter);
        Assert.Equal(20.0001m, first.TargetBalanceAfter);

        using var replayTransfer = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(transferRequest)
        };
        replayTransfer.Headers.Add("Idempotency-Key", "case-transfer-001");
        var replayResponse = await client.SendAsync(replayTransfer);
        var replay = await replayResponse.Content.ReadFromJsonAsync<TransferResponse>(JsonOptions);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        Assert.NotNull(replay);
        Assert.True(replay.IsReplay);
        Assert.Equal(first.TransactionNumber, replay.TransactionNumber);
        Assert.Equal(first.SourceBalanceAfter, replay.SourceBalanceAfter);

        using var conflictingReplay = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(new
            {
                sourceAccountId = sourceId,
                targetAccountId = targetId,
                amount = 1m
            })
        };
        conflictingReplay.Headers.Add("Idempotency-Key", "case-transfer-001");
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(conflictingReplay)).StatusCode);

        var sourceAccount = await client.GetFromJsonAsync<AccountResponse>($"/api/accounts/{sourceId}", JsonOptions);
        var targetAccount = await client.GetFromJsonAsync<AccountResponse>($"/api/accounts/{targetId}", JsonOptions);
        Assert.Equal(70.0232m, sourceAccount!.Balance);
        Assert.Equal(20.0001m, targetAccount!.Balance);

        var sourceHistory = await client.GetFromJsonAsync<PagedResponse<LedgerEntryResponse>>(
            $"/api/accounts/{sourceId}/ledger?page=1&pageSize=10", JsonOptions);
        Assert.Equal(3, sourceHistory!.TotalCount);
        Assert.Equal(3, sourceHistory.Items.Select(entry => entry.TransactionNumber).Distinct().Count());
        Assert.All(sourceHistory.Items, entry => Assert.Equal(EvaluationTransactionStatus.Completed, entry.Status));
        Assert.Contains(sourceHistory.Items, entry => entry.Type == EvaluationTransactionType.Transfer);

        var targetHistory = await client.GetFromJsonAsync<PagedResponse<LedgerEntryResponse>>(
            $"/api/accounts/{targetId}/ledger", JsonOptions);
        Assert.Single(targetHistory!.Items);
        Assert.Equal("Incoming", targetHistory.Items[0].Direction);
        Assert.Equal(sourceId, targetHistory.Items[0].CounterpartyAccountId);
    }

    [Fact]
    public async Task InsufficientFundsAndInactiveStatusesPreventMoneyMovement()
    {
        using var factory = new LedgerApiFactory();
        using var client = await factory.CreateInitializedClientAsync();
        var (customerId, sourceId, targetId) = await CreateCustomerAndAccounts(client);

        var insufficient = await client.PostAsJsonAsync($"/api/accounts/{sourceId}/withdraw", new { amount = 1m });
        Assert.Equal(HttpStatusCode.Conflict, insufficient.StatusCode);

        var deposit = await client.PostAsJsonAsync($"/api/accounts/{sourceId}/deposit", new { amount = 25m });
        Assert.Equal(HttpStatusCode.OK, deposit.StatusCode);

        var accountStatus = await client.SendAsync(new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/accounts/{sourceId}/status")
        {
            Content = JsonContent.Create(new { isActive = false })
        });
        Assert.Equal(HttpStatusCode.OK, accountStatus.StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/accounts/{sourceId}/withdraw", new { amount = 1m })).StatusCode);

        var customerStatus = await client.SendAsync(new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/customers/{customerId}/status")
        {
            Content = JsonContent.Create(new { isActive = false })
        });
        Assert.Equal(HttpStatusCode.OK, customerStatus.StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/customers/{customerId}/accounts", new { currencyCode = "TRY" })).StatusCode);

        using var transfer = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(new
            {
                sourceAccountId = sourceId,
                targetAccountId = targetId,
                amount = 1m
            })
        };
        transfer.Headers.Add("Idempotency-Key", "inactive-account-transfer");
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(transfer)).StatusCode);

        var invalidPrecision = await client.PostAsJsonAsync(
            $"/api/accounts/{targetId}/deposit",
            new { amount = 1.12345m });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPrecision.StatusCode);
    }

    [Fact]
    public async Task LedgerFiltersPaginationReportsAndAppendOnlyConstraintWork()
    {
        using var factory = new LedgerApiFactory();
        using var client = await factory.CreateInitializedClientAsync();
        var (_, accountId, _) = await CreateCustomerAndAccounts(client);

        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/accounts/{accountId}/deposit", new { amount = 40m })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/accounts/{accountId}/withdraw", new { amount = 10m })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/accounts/{accountId}/deposit", new { amount = 60m })).StatusCode);

        var filtered = await client.GetFromJsonAsync<PagedResponse<LedgerEntryResponse>>(
            $"/api/accounts/{accountId}/ledger?type=Deposit&minAmount=35&maxAmount=50&page=1&pageSize=1",
            JsonOptions);
        Assert.Equal(1, filtered!.TotalCount);
        Assert.Single(filtered.Items);
        Assert.Equal(40m, filtered.Items[0].Amount);

        var firstPage = await client.GetFromJsonAsync<PagedResponse<LedgerEntryResponse>>(
            $"/api/accounts/{accountId}/ledger?page=1&pageSize=1", JsonOptions);
        Assert.Equal(3, firstPage!.TotalCount);
        Assert.Single(firstPage.Items);
        var secondPage = await client.GetFromJsonAsync<PagedResponse<LedgerEntryResponse>>(
            $"/api/accounts/{accountId}/ledger?page=2&pageSize=1", JsonOptions);
        Assert.NotEqual(firstPage.Items[0].TransactionNumber, secondPage!.Items[0].TransactionNumber);

        var now = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("O"));
        foreach (var period in new[] { "daily", "weekly", "monthly" })
        {
            var report = await client.GetFromJsonAsync<LedgerReportResponse>(
                $"/api/accounts/{accountId}/reports/{period}?asOfUtc={now}", JsonOptions);
            Assert.NotNull(report);
            Assert.Equal(100m, report.Inflow);
            Assert.Equal(10m, report.Outflow);
            Assert.Equal(90m, report.NetChange);
            Assert.Equal(3, report.TransactionCount);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EvaluationLedgerDbContext>();
        var entry = await db.LedgerEntries.FirstAsync();
        entry.Description = "tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    private static async Task<(Guid CustomerId, Guid FirstAccountId, Guid SecondAccountId)> CreateCustomerAndAccounts(
        HttpClient client)
    {
        var createCustomer = await client.PostAsJsonAsync("/api/customers", new
        {
            name = "Ledger Evaluation Customer",
            email = "ledger@example.test",
            phone = "+905550001122"
        });
        Assert.Equal(HttpStatusCode.Created, createCustomer.StatusCode);
        var customer = await createCustomer.Content.ReadFromJsonAsync<CustomerResponse>(JsonOptions);
        Assert.NotNull(customer);

        var firstAccountResponse = await client.PostAsJsonAsync(
            $"/api/customers/{customer.Id}/accounts",
            new { currencyCode = "TRY" });
        var secondAccountResponse = await client.PostAsJsonAsync(
            $"/api/customers/{customer.Id}/accounts",
            new { currencyCode = "TRY" });
        Assert.Equal(HttpStatusCode.Created, firstAccountResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondAccountResponse.StatusCode);
        var firstAccount = await firstAccountResponse.Content.ReadFromJsonAsync<AccountResponse>(JsonOptions);
        var secondAccount = await secondAccountResponse.Content.ReadFromJsonAsync<AccountResponse>(JsonOptions);
        Assert.NotNull(firstAccount);
        Assert.NotNull(secondAccount);
        Assert.NotEqual(firstAccount.AccountNumber, secondAccount.AccountNumber);

        var customerList = await client.GetFromJsonAsync<PagedResponse<CustomerResponse>>("/api/customers", JsonOptions);
        Assert.Contains(customerList!.Items, item => item.Id == customer.Id);
        var customerAccounts = await client.GetFromJsonAsync<IReadOnlyList<AccountResponse>>(
            $"/api/customers/{customer.Id}/accounts", JsonOptions);
        Assert.Equal(2, customerAccounts!.Count);

        return (customer.Id, firstAccount.Id, secondAccount.Id);
    }
}
