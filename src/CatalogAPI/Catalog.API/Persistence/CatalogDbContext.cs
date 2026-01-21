using Microsoft.EntityFrameworkCore;

namespace Catalog.API.Persistence;

public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options) {}

    public DbSet<Game> Games => Set<Game>();
    public DbSet<UserLibraryItem> Library => Set<UserLibraryItem>();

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
