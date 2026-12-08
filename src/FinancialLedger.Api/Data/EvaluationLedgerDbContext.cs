using FinancialLedger.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FinancialLedger.Api.Data;

public sealed class EvaluationLedgerDbContext(DbContextOptions<EvaluationLedgerDbContext> options) : DbContext(options)
{
    private static readonly ValueConverter<DateTimeOffset, DateTime> UtcDateTimeConverter = new(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));

    public DbSet<EvaluationCustomer> Customers => Set<EvaluationCustomer>();
    public DbSet<EvaluationAccount> Accounts => Set<EvaluationAccount>();
    public DbSet<EvaluationLedgerEntry> LedgerEntries => Set<EvaluationLedgerEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EvaluationCustomer>(entity =>
        {
            entity.HasKey(customer => customer.Id);
            entity.HasIndex(customer => customer.CustomerNumber).IsUnique();
            entity.Property(customer => customer.Name).IsRequired();
            entity.Property(customer => customer.CreatedAtUtc).HasConversion(UtcDateTimeConverter);
            entity.Property(customer => customer.UpdatedAtUtc).HasConversion(UtcDateTimeConverter);
            entity.HasMany(customer => customer.Accounts)
                .WithOne(account => account.Customer)
                .HasForeignKey(account => account.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvaluationAccount>(entity =>
        {
            entity.HasKey(account => account.Id);
            entity.HasIndex(account => account.AccountNumber).IsUnique();
            entity.Property(account => account.CurrencyCode).IsRequired();
            entity.Property(account => account.Balance).HasPrecision(19, 4);
            entity.Property(account => account.CreatedAtUtc).HasConversion(UtcDateTimeConverter);
            entity.HasMany(account => account.LedgerEntries)
                .WithOne(entry => entry.Account)
                .HasForeignKey(entry => entry.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvaluationLedgerEntry>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.HasIndex(entry => entry.TransactionNumber).IsUnique();
            entity.HasIndex(entry => new { entry.AccountId, entry.CreatedAtUtc });
            entity.HasIndex(entry => new { entry.CounterpartyAccountId, entry.CreatedAtUtc });
            entity.HasIndex(entry => entry.IdempotencyKey).IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL");
            entity.Property(entry => entry.Amount).HasPrecision(19, 4);
            entity.Property(entry => entry.Type).HasConversion<string>().HasMaxLength(16);
            entity.Property(entry => entry.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(entry => entry.CurrencyCode).IsRequired();
            entity.Property(entry => entry.CreatedAtUtc).HasConversion(UtcDateTimeConverter);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RejectLedgerMutation();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        RejectLedgerMutation();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void RejectLedgerMutation()
    {
        if (ChangeTracker.Entries<EvaluationLedgerEntry>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Ledger entries are append-only and cannot be changed or deleted.");
        }
    }
}
