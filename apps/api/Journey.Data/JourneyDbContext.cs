using Journey.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Journey.Data;

public sealed class JourneyDbContext(DbContextOptions<JourneyDbContext> options) : DbContext(options)
{
    public DbSet<JourneyInfo> Journeys => Set<JourneyInfo>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<ChapterPerson> ChapterPeople => Set<ChapterPerson>();
    public DbSet<MediaItem> MediaItems => Set<MediaItem>();
    public DbSet<Letter> Letters => Set<Letter>();
    public DbSet<LetterMedia> LetterMedia => Set<LetterMedia>();
    public DbSet<Hallmark> Hallmarks => Set<Hallmark>();
    public DbSet<HallmarkMedia> HallmarkMedia => Set<HallmarkMedia>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<MapFile> MapFiles => Set<MapFile>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        // Enums are stored as readable strings so the database is inspectable and robust to reordering.
        configurationBuilder.Properties<ChapterKind>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<PersonRole>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ChapterPersonRole>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<MediaKind>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<LocationSource>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<MediaSource>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<Visibility>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<LetterMediaRole>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<ImportJobKind>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ImportJobStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<MapFileKind>().HaveConversion<string>().HaveMaxLength(16);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<JourneyInfo>(e =>
        {
            e.ToTable("Journey");
            e.Property(x => x.TemplateKey).HasMaxLength(64);
            e.Property(x => x.PersonName).HasMaxLength(200);
            e.Property(x => x.JourneyName).HasMaxLength(200);
            e.Property(x => x.TimeZoneId).HasMaxLength(64);
        });

        modelBuilder.Entity<Area>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Color).HasMaxLength(16);
        });

        modelBuilder.Entity<Chapter>(e =>
        {
            e.HasOne(x => x.Area).WithMany(a => a.Chapters).HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.StartDate);
            e.Property(x => x.PlaceName).HasMaxLength(200);
        });

        modelBuilder.Entity<ChapterPerson>(e =>
        {
            e.HasKey(x => new { x.ChapterId, x.PersonId });
            e.HasOne(x => x.Chapter).WithMany(c => c.People).HasForeignKey(x => x.ChapterId);
            e.HasOne(x => x.Person).WithMany().HasForeignKey(x => x.PersonId);
        });

        modelBuilder.Entity<MediaItem>(e =>
        {
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.HasIndex(x => x.Sha256).IsUnique();
            e.HasIndex(x => x.TakenAtUtc);
            e.HasIndex(x => new { x.OriginalFileName, x.TakenAtUtc });
            e.HasIndex(x => x.GoogleMediaId);
            e.HasIndex(x => x.LocationSource);
            // No FK: the resolver re-places items when an area goes away.
            e.HasIndex(x => x.AreaId);
        });

        modelBuilder.Entity<MapFile>(e =>
        {
            e.Property(x => x.RelativePath).HasMaxLength(400);
            e.Property(x => x.SourceBuild).HasMaxLength(64);
            e.Property(x => x.SchemaVersion).HasMaxLength(32);
            e.HasIndex(x => x.Kind);
        });

        modelBuilder.Entity<Letter>(e =>
        {
            e.HasOne(x => x.Chapter).WithMany().HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.PDayDate);
            e.Property(x => x.SourceSha256).HasMaxLength(64);
            e.HasIndex(x => x.SourceSha256).IsUnique();
        });

        modelBuilder.Entity<LetterMedia>(e =>
        {
            e.HasKey(x => new { x.LetterId, x.MediaItemId });
            e.HasOne(x => x.Letter).WithMany(l => l.Media).HasForeignKey(x => x.LetterId);
            e.HasOne(x => x.MediaItem).WithMany().HasForeignKey(x => x.MediaItemId);
        });

        modelBuilder.Entity<Hallmark>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(64);
            e.HasOne(x => x.Chapter).WithMany().HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Letter).WithMany().HasForeignKey(x => x.LetterId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.Date);
        });

        modelBuilder.Entity<HallmarkMedia>(e =>
        {
            e.HasKey(x => new { x.HallmarkId, x.MediaItemId });
            e.HasOne(x => x.Hallmark).WithMany(h => h.Media).HasForeignKey(x => x.HallmarkId);
            e.HasOne(x => x.MediaItem).WithMany().HasForeignKey(x => x.MediaItemId);
        });

        modelBuilder.Entity<Setting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(128);
        });
    }

    public static DbContextOptions<JourneyDbContext> OptionsFor(string databasePath) =>
        new DbContextOptionsBuilder<JourneyDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False")
            .Options;
}
