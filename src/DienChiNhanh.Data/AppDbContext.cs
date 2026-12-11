using DienChiNhanh.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data;

/// <summary>
/// DbContext EF Core Microsoft SQL Server cho toàn bộ 21 thực thể chuẩn 3NF của Electricity bill ProMax.
/// </summary>
public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Meter> Meters => Set<Meter>();
    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();
    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();
    public DbSet<TariffVersion> TariffVersions => Set<TariffVersion>();
    public DbSet<TariffTier> TariffTiers => Set<TariffTier>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<MeterReplacement> MeterReplacements => Set<MeterReplacement>();

    public DbSet<Substation> Substations => Set<Substation>();
    public DbSet<ReadingRoute> ReadingRoutes => Set<ReadingRoute>();
    public DbSet<TariffGroup> TariffGroups => Set<TariffGroup>();
    public DbSet<ElectricityContract> ElectricityContracts => Set<ElectricityContract>();
    public DbSet<ContractPurpose> ContractPurposes => Set<ContractPurpose>();
    public DbSet<InspectionTicket> InspectionTickets => Set<InspectionTicket>();
    public DbSet<CutoffOrder> CutoffOrders => Set<CutoffOrder>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<CustomerRequest> CustomerRequests => Set<CustomerRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Substation>(entity =>
        {
            entity.ToTable("Substations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Area).HasMaxLength(150).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<ReadingRoute>(entity =>
        {
            entity.ToTable("ReadingRoutes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
            entity.Property(x => x.AssignedReaderUsername).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();

            entity.HasOne(x => x.Substation)
                .WithMany(s => s.Routes)
                .HasForeignKey(x => x.SubstationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TariffGroup>(entity =>
        {
            entity.ToTable("TariffGroups");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(250).IsRequired();
            entity.Property(x => x.CccdMst).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(15).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(100).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.Phone);
            entity.HasIndex(x => x.CccdMst);
            entity.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<ElectricityContract>(entity =>
        {
            entity.ToTable("ElectricityContracts", t =>
                t.HasCheckConstraint("CK_ElectricityContracts_HouseholdCount", "[HouseholdCount] >= 1"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ContractNumber).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ServiceAddress).HasMaxLength(250).IsRequired();
            entity.HasIndex(x => x.ContractNumber).IsUnique();

            entity.HasOne(x => x.Customer)
                .WithMany(c => c.Contracts)
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.ReadingRoute)
                .WithMany(r => r.Contracts)
                .HasForeignKey(x => x.ReadingRouteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ContractPurpose>(entity =>
        {
            entity.ToTable("ContractPurposes", t =>
                t.HasCheckConstraint("CK_ContractPurposes_Percentage", "[Percentage] > 0 AND [Percentage] <= 100"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Percentage).HasPrecision(5, 2);
            entity.HasIndex(x => new { x.ContractId, x.TariffGroupId }).IsUnique();

            entity.HasOne(x => x.Contract)
                .WithMany(c => c.Purposes)
                .HasForeignKey(x => x.ContractId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.TariffGroup)
                .WithMany(g => g.ContractPurposes)
                .HasForeignKey(x => x.TariffGroupId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Meter>(entity =>
        {
            entity.ToTable("Meters", t =>
                t.HasCheckConstraint("CK_Meters_Multiplier", "[Multiplier] > 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SerialNumber).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Multiplier).HasPrecision(8, 2);
            entity.Property(x => x.SealCode).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.SerialNumber).IsUnique();

            entity.HasOne(x => x.Customer)
                .WithMany(c => c.Meters)
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Contract)
                .WithMany(c => c.Meters)
                .HasForeignKey(x => x.ContractId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingPeriod>(entity =>
        {
            entity.ToTable("BillingPeriods");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.Year, x.Month }).IsUnique();
        });

        modelBuilder.Entity<MeterReading>(entity =>
        {
            entity.ToTable("MeterReadings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PhotoUrl).HasMaxLength(300).IsRequired();
            entity.Property(x => x.AnomalyReason).HasMaxLength(300).IsRequired();
            entity.Property(x => x.ApprovedBy).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DeviationPercent).HasPrecision(8, 2);
            entity.HasIndex(x => new { x.MeterId, x.BillingPeriodId }).IsUnique();
            entity.HasIndex(x => new { x.BillingPeriodId, x.ApprovalStatus });
            entity.Property(x => x.RowVersion).IsRowVersion();

            entity.HasOne(x => x.Meter)
                .WithMany(m => m.Readings)
                .HasForeignKey(x => x.MeterId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.BillingPeriod)
                .WithMany(p => p.Readings)
                .HasForeignKey(x => x.BillingPeriodId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InspectionTicket>(entity =>
        {
            entity.ToTable("InspectionTickets");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TicketCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(300).IsRequired();
            entity.Property(x => x.AssignedTo).HasMaxLength(50).IsRequired();
            entity.Property(x => x.FieldFindings).HasMaxLength(400).IsRequired();
            entity.Property(x => x.EvidencePhotoUrl).HasMaxLength(300).IsRequired();
            entity.Property(x => x.ResolvedBy).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => x.TicketCode).IsUnique();

            entity.HasOne(x => x.MeterReading)
                .WithMany(r => r.InspectionTickets)
                .HasForeignKey(x => x.MeterReadingId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TariffVersion>(entity =>
        {
            entity.ToTable("TariffVersions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.DecisionNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.SourceLabel).HasMaxLength(150).IsRequired();
            entity.Property(x => x.ApprovedBy).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => new { x.CustomerType, x.EffectiveFrom }).IsUnique();
            entity.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<TariffTier>(entity =>
        {
            entity.ToTable("TariffTiers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UnitPriceDecimal).HasPrecision(12, 2);
            entity.HasIndex(x => new { x.TariffVersionId, x.TariffGroupId, x.VoltageLevel, x.TimeSlot, x.TierOrder }).IsUnique();

            entity.HasOne(x => x.TariffVersion)
                .WithMany(v => v.Tiers)
                .HasForeignKey(x => x.TariffVersionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.TariffGroup)
                .WithMany(g => g.Tiers)
                .HasForeignKey(x => x.TariffGroupId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("Invoices", t =>
                t.HasCheckConstraint(
                    "CK_HoaDon_TongTien",
                    "[TotalVnd] = [SubtotalVnd] + [SurchargeVnd] - [RefundVnd] + [VatAmountVnd]"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.InvoiceNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.SeriesSymbol).HasMaxLength(20).IsRequired();
            entity.Property(x => x.TaxAuthorityCode).HasMaxLength(40);
            entity.Property(x => x.LastTaxError).HasMaxLength(300);
            entity.Property(x => x.CustomerCodeSnapshot).HasMaxLength(32).IsRequired();
            entity.Property(x => x.CustomerNameSnapshot).HasMaxLength(120).IsRequired();
            entity.Property(x => x.CustomerAddressSnapshot).HasMaxLength(250).IsRequired();
            entity.Property(x => x.MeterSerialSnapshot).HasMaxLength(50).IsRequired();
            entity.Property(x => x.TariffSourceSnapshot).HasMaxLength(150).IsRequired();

            entity.HasIndex(x => x.InvoiceNumber).IsUnique();
            entity.HasIndex(x => x.MeterReadingId)
                .HasDatabaseName("UX_HoaDon_Reading_Goc")
                .IsUnique()
                .HasFilter("[InvoiceKind] = 1");
            entity.HasIndex(x => new { x.MeterId, x.BillingPeriodId })
                .HasDatabaseName("UX_HoaDon_Goc")
                .IsUnique()
                .HasFilter("[InvoiceKind] = 1");
            entity.HasIndex(x => new { x.InvoiceStatus, x.DueDate })
                .HasDatabaseName("IX_HoaDon_CongNo");

            entity.HasOne(x => x.MeterReading)
                .WithOne(r => r.Invoice)
                .HasForeignKey<Invoice>(x => x.MeterReadingId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Meter)
                .WithMany(m => m.Invoices)
                .HasForeignKey(x => x.MeterId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Contract)
                .WithMany(c => c.Invoices)
                .HasForeignKey(x => x.ContractId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.OriginalInvoice)
                .WithMany()
                .HasForeignKey(x => x.OriginalInvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.BillingPeriod)
                .WithMany(p => p.Invoices)
                .HasForeignKey(x => x.BillingPeriodId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.TariffVersion)
                .WithMany(v => v.Invoices)
                .HasForeignKey(x => x.TariffVersionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceLine>(entity =>
        {
            entity.ToTable("InvoiceLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SegmentLabel).HasMaxLength(100).IsRequired();
            entity.Property(x => x.TierDescription).HasMaxLength(120).IsRequired();
            entity.Property(x => x.UnitPriceDecimal).HasPrecision(12, 2);
            entity.HasIndex(x => new { x.InvoiceId, x.TierOrder }).IsUnique();

            entity.HasOne(x => x.Invoice)
                .WithMany(i => i.Lines)
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("Payments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Note).HasMaxLength(250);
            entity.Property(x => x.BankReferenceCode).HasMaxLength(60);
            entity.HasIndex(x => x.InvoiceId).IsUnique();
            entity.HasIndex(x => x.BankReferenceCode)
                .HasDatabaseName("UX_ThanhToan_Ref")
                .IsUnique()
                .HasFilter("[BankReferenceCode] IS NOT NULL");

            entity.HasOne(x => x.Invoice)
                .WithOne(i => i.Payment)
                .HasForeignKey<Payment>(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CutoffOrder>(entity =>
        {
            entity.ToTable("CutoffOrders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OrderCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ProposedBy).HasMaxLength(50).IsRequired();
            entity.Property(x => x.ApprovedBy).HasMaxLength(50).IsRequired();
            entity.Property(x => x.ExecutedBy).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SealCode).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(300).IsRequired();
            entity.HasIndex(x => x.OrderCode).IsUnique();

            entity.HasOne(x => x.Invoice)
                .WithMany(i => i.CutoffOrders)
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Contract)
                .WithMany()
                .HasForeignKey(x => x.ContractId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NotificationLog>(entity =>
        {
            entity.ToTable("NotificationLogs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NotificationType).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Recipient).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Content).HasMaxLength(600).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.SentAt);

            entity.HasOne(x => x.Customer)
                .WithMany(c => c.Notifications)
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Invoice)
                .WithMany()
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CustomerRequest>(entity =>
        {
            entity.ToTable("CustomerRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RequestCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ApplicantName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(250).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(600).IsRequired();
            entity.Property(x => x.ResponseNote).HasMaxLength(400).IsRequired();
            entity.HasIndex(x => x.RequestCode).IsUnique();

            entity.HasOne(x => x.Customer)
                .WithMany(c => c.Requests)
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("AppUsers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Username).HasMaxLength(50).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
            entity.Property(x => x.EncryptedPassword).HasMaxLength(300);
            entity.Property(x => x.RefreshToken).HasMaxLength(128);
            entity.HasIndex(x => x.Username).IsUnique();

            entity.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("AuditLogs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Username).HasMaxLength(50).IsRequired();
            entity.Property(x => x.ActorFullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.ActorRole).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Action).HasMaxLength(80).IsRequired();
            entity.Property(x => x.EntityType).HasMaxLength(50).IsRequired();
            entity.Property(x => x.EntityKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Summary).HasMaxLength(400).IsRequired();
            entity.HasIndex(x => x.Timestamp);
        });

        modelBuilder.Entity<MeterReplacement>(entity =>
        {
            entity.ToTable("MeterReplacements");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Reason).HasMaxLength(250);
            entity.Property(x => x.OldMeterMultiplier).HasPrecision(8, 2);
            entity.Property(x => x.OldSealCode).HasMaxLength(40).IsRequired();
            entity.Property(x => x.NewSealCode).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.NewMeterId).IsUnique();
            entity.HasIndex(x => new { x.CustomerId, x.ReplacedAt });

            entity.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.OldMeter)
                .WithMany()
                .HasForeignKey(x => x.OldMeterId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.NewMeter)
                .WithMany()
                .HasForeignKey(x => x.NewMeterId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
