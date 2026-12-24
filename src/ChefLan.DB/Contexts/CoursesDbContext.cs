using ChefLan.Domain.Courses.Entities;
using ChefLan.Domain.Customers.Entities;
using ChefLan.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.DB.Contexts;

/// <summary>
/// Owns three schemas: identity (staff), customers, courses. When a second context arrives
/// (RestaurantsDbContext) it gets its own schema and its own migrations history table.
/// </summary>
public sealed class CoursesDbContext(DbContextOptions<CoursesDbContext> options) : DbContext(options)
{
    // identity
    public DbSet<User> Users => Set<User>();

    public DbSet<UserRefreshToken> UserRefreshTokens => Set<UserRefreshToken>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<StaffGroup> StaffGroups => Set<StaffGroup>();

    public DbSet<StaffGroupPermission> StaffGroupPermissions => Set<StaffGroupPermission>();

    public DbSet<UserStaffGroup> UserStaffGroups => Set<UserStaffGroup>();

    // customers
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerRefreshToken> CustomerRefreshTokens => Set<CustomerRefreshToken>();

    // courses
    public DbSet<Course> Courses => Set<Course>();

    public DbSet<Lesson> Lessons => Set<Lesson>();

    public DbSet<LessonVideo> LessonVideos => Set<LessonVideo>();

    public DbSet<CourseImage> CourseImages => Set<CourseImage>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CourseCategory> CourseCategories => Set<CourseCategory>();

    public DbSet<CourseInclude> CourseIncludes => Set<CourseInclude>();

    public DbSet<Enrollment> Enrollments => Set<Enrollment>();

    public DbSet<LessonEnrollment> LessonEnrollments => Set<LessonEnrollment>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(ChefLanSchemas.Courses);

        // Case-insensitive email comparison without lower() in every lookup.
        modelBuilder.HasPostgresExtension("citext");

        // Every entity is configured by its own IEntityTypeConfiguration in Configurations/.
        // The stock configurations live in the same assembly but belong to StockDbContext.
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(CoursesDbContext).Assembly,
            type => type.Namespace != StockDbContext.ConfigurationsNamespace);

        base.OnModelCreating(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // VND has no minor unit.
        configurationBuilder.Properties<decimal>().HavePrecision(12, 0);

        // UTC only, everywhere.
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamptz");

        base.ConfigureConventions(configurationBuilder);
    }
}
