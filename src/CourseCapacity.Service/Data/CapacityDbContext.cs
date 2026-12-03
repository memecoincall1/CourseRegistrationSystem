using Microsoft.EntityFrameworkCore;

namespace CourseCapacity.Service.Data;

public class CapacityDbContext(DbContextOptions<CapacityDbContext> options) : DbContext(options)
{
    public DbSet<Course> Courses => Set<Course>();
}