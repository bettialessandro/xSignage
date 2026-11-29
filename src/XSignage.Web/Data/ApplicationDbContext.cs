using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace XSignage.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Screen> Screens => Set<Screen>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<PlaylistItem> PlaylistItems => Set<PlaylistItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Screen>().HasIndex(s => s.Code).IsUnique();
        b.Entity<Screen>().HasOne(s => s.Store).WithMany(s => s.Screens).HasForeignKey(s => s.StoreId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PlaylistItem>().HasOne(p => p.Screen).WithMany(s => s.Items).HasForeignKey(p => p.ScreenId).OnDelete(DeleteBehavior.Cascade);
        // Un media usato in una scaletta non si cancella per errore.
        b.Entity<PlaylistItem>().HasOne(p => p.MediaAsset).WithMany().HasForeignKey(p => p.MediaAssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
