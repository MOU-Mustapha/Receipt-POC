using Microsoft.EntityFrameworkCore;

namespace ReceiptPoc.Api.Data;

public sealed class PocDb(DbContextOptions<PocDb> options) : DbContext(options)
{
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetEdit> Edits => Set<AssetEdit>();
    public DbSet<UploadedReceipt> Receipts => Set<UploadedReceipt>();
    public DbSet<NationalIdAttempt> Attempts => Set<NationalIdAttempt>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Enums as text so the tables read well in SSMS; the national-id status stays a number.
        b.Entity<Asset>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Entity<AssetEdit>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Entity<UploadedReceipt>().Property(x => x.Reason).HasConversion<string>().HasMaxLength(40);
        b.Entity<NationalIdAttempt>(e =>
        {
            e.Property(x => x.Cycle).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(40);
            e.HasIndex(x => x.AssetId);
        });
        b.Entity<Asset>().Property(x => x.NationalId).HasMaxLength(64);
        b.Entity<AssetEdit>().Property(x => x.NationalId).HasMaxLength(64);
        b.Entity<AssetEdit>().HasIndex(x => x.AssetId);
    }
}
