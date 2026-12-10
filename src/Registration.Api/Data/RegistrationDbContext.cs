using Microsoft.EntityFrameworkCore;

namespace Registration.Api.Data;

public class RegistrationDbContext(DbContextOptions<RegistrationDbContext> options) : DbContext(options)
{
    public DbSet<Registration> Registrations => Set<Registration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Registration>()
            .HasIndex(r => new { r.StudentId, r.CourseId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Active'");
    }
}
