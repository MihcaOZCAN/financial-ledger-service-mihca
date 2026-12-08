using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialLedger.Api.Models;

namespace FinancialLedger.Api;

internal static class LedgerRules
{
    public static bool IsValidAmount(decimal amount) =>
        amount > 0m && decimal.Round(amount, 4, MidpointRounding.ToZero) == amount;

    public static string NewTransactionNumber() =>
        $"TXN-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..48];

    public static string NewCustomerNumber() => $"CUS-{Guid.NewGuid():N}";
    public static string NewAccountNumber() => $"ACC-{Guid.NewGuid():N}";

    public static string TransferFingerprint(Guid sourceAccountId, Guid targetAccountId, decimal amount) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new
            {
                sourceAccountId,
                targetAccountId,
                amount = amount.ToString("0.0000", CultureInfo.InvariantCulture)
            }))));

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc)? GetReportWindow(
        string period,
        DateTimeOffset asOfUtc)
    {
        var date = asOfUtc.UtcDateTime.Date;
        var start = period.ToLowerInvariant() switch
        {
            "daily" => date,
            "weekly" => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
            "monthly" => new DateTime(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            _ => (DateTime?)null
        };
        if (start is null) return null;
        var end = period.ToLowerInvariant() switch
        {
            "daily" => start.Value.AddDays(1),
            "weekly" => start.Value.AddDays(7),
            _ => start.Value.AddMonths(1)
        };
        return (new DateTimeOffset(start.Value), new DateTimeOffset(end));
    }
}
