using Microsoft.EntityFrameworkCore;

namespace Nurses.Api.Persistence;

public enum VerificationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum BookingStatus
{
    Dispatched = 0,
    EnRoute = 1,
    CheckedIn = 2,
    Completed = 3
}

public sealed class NurseProfile
{
    public required string NurseId { get; set; }
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;
    public bool IsAvailable { get; set; }
    public double AverageRating { get; set; }
    public long RatingCount { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class BookingRecord
{
    public Guid BookingId { get; set; }
    public string? NurseId { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Dispatched;
    public int? RatingStars { get; set; }
    public string? ReviewText { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class NurseProfileDbContext(DbContextOptions<NurseProfileDbContext> options) : DbContext(options)
{
    public DbSet<NurseProfile> NurseProfiles => Set<NurseProfile>();
    public DbSet<BookingRecord> Bookings => Set<BookingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var nurse = modelBuilder.Entity<NurseProfile>();
        nurse.ToTable("nurse_profiles");
        nurse.HasKey(profile => profile.NurseId);
        nurse.Property(profile => profile.NurseId).HasColumnName("nurse_id").HasMaxLength(160);
        nurse.Property(profile => profile.VerificationStatus).HasColumnName("verification_status").HasConversion<int>();
        nurse.Property(profile => profile.IsAvailable).HasColumnName("is_available");
        nurse.Property(profile => profile.AverageRating).HasColumnName("average_rating");
        nurse.Property(profile => profile.RatingCount).HasColumnName("rating_count");
        nurse.Property(profile => profile.UpdatedAt).HasColumnName("updated_at");
        nurse.ToTable(table => table.HasCheckConstraint("ck_nurse_profiles_verification_status", "verification_status IN (0, 1, 2)"));
        nurse.ToTable(table => table.HasCheckConstraint("ck_nurse_profiles_rating", "average_rating >= 0 AND average_rating <= 5 AND rating_count >= 0"));

        var booking = modelBuilder.Entity<BookingRecord>();
        booking.ToTable("bookings");
        booking.HasKey(record => record.BookingId);
        booking.Property(record => record.BookingId).HasColumnName("booking_id");
        booking.Property(record => record.NurseId).HasColumnName("nurse_id").HasMaxLength(160);
        booking.Property(record => record.Status).HasColumnName("status").HasConversion<int>();
        booking.Property(record => record.RatingStars).HasColumnName("rating_stars");
        booking.Property(record => record.ReviewText).HasColumnName("review_text").HasMaxLength(2000);
        booking.Property(record => record.CreatedAt).HasColumnName("created_at");
        booking.Property(record => record.CompletedAt).HasColumnName("completed_at");
        booking.HasOne<NurseProfile>().WithMany().HasForeignKey(record => record.NurseId).OnDelete(DeleteBehavior.Restrict);
        booking.ToTable(table => table.HasCheckConstraint("ck_bookings_status", "status IN (0, 1, 2, 3)"));
        booking.ToTable(table => table.HasCheckConstraint("ck_bookings_rating_stars", "rating_stars IS NULL OR rating_stars BETWEEN 1 AND 5"));
        booking.HasIndex(record => record.NurseId);
    }
}
