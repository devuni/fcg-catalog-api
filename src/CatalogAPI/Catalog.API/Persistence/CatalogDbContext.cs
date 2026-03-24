using Microsoft.EntityFrameworkCore;

namespace Catalog.API.Persistence;

public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options) {}

    public DbSet<Game> Games => Set<Game>();
    public DbSet<UserLibraryItem> Library => Set<UserLibraryItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Game>(b =>
        {
            b.ToTable("games");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).IsRequired();
            b.Property(x => x.Price).IsRequired();
        });

        modelBuilder.Entity<UserLibraryItem>(b =>
        {
            b.ToTable("library");
            b.HasKey(x => x.Id);
            b.Property(x => x.UserId).IsRequired();
            b.Property(x => x.GameId).IsRequired();
            b.Property(x => x.AddedAtUtc).IsRequired();
            b.HasIndex(x => new { x.UserId, x.GameId }).IsUnique();
        });

        modelBuilder.Entity<AuditLog>(b =>
        {
            b.ToTable("audit_logs");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventType).IsRequired();
            b.Property(x => x.EntityType).IsRequired();
            b.Property(x => x.EntityId).IsRequired();
            b.Property(x => x.PayloadJson).IsRequired();
            b.Property(x => x.OccurredAtUtc).IsRequired();
            b.HasIndex(x => x.OccurredAtUtc);
        });
    }
}

public class Game
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = default!;
    public decimal Price { get; set; }
}

public class UserLibraryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid GameId { get; set; }
    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EventType { get; set; } = default!;
    public string EntityType { get; set; } = default!;
    public string EntityId { get; set; } = default!;
    public string PayloadJson { get; set; } = default!;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
