using CustomerService.Application.Identity;
using CustomerService.Domain;
using CustomerService.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CustomerService.Infrastructure.Data;

public class CustomerDbContext(DbContextOptions<CustomerDbContext> options) : DbContext(options)
{
    internal const string CustomerEmailIndex = "IX_Customers_Email";

    private static readonly ValueConverter<DateTimeOffset, DateTimeOffset> WriteAsUtc =
        new(value => value.ToUniversalTime(), value => value);

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(c => c.LastName).HasMaxLength(100).IsRequired();
            entity.Property(c => c.Email).HasMaxLength(256).IsRequired();
            entity.Property(c => c.PhoneNumber).HasMaxLength(32);
            entity.Property(c => c.Domain).HasMaxLength(253);
            entity.HasIndex(c => c.Email).HasDatabaseName(CustomerEmailIndex).IsUnique();
            entity.Property(c => c.Revision).IsConcurrencyToken();
            entity.Property(c => c.Created).HasConversion(WriteAsUtc);
            entity.Property(c => c.Updated).HasConversion(WriteAsUtc);
            entity.HasMany(c => c.Reviews).WithOne().HasForeignKey("CustomerId").IsRequired();
            entity.Navigation(c => c.Reviews).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Username).HasMaxLength(User.MaxUsernameLength).IsRequired();
            entity.Property(u => u.PasswordHash).IsRequired();
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.Created).HasConversion(WriteAsUtc);
        });

        modelBuilder.Entity<Session>(entity =>
        {
            entity.ToTable("Sessions");
            entity.HasKey(s => s.TokenHash);
            entity.Property(s => s.TokenHash).HasMaxLength(64);
            entity.HasIndex(s => s.UserId);
            entity.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(s => s.Created).HasConversion(WriteAsUtc);
        });

        modelBuilder.Entity<CustomerReview>(entity =>
        {
            entity.ToTable("CustomerReviews");
            entity.Property<long>("Id").ValueGeneratedOnAdd();
            entity.HasKey("Id");
            entity.Property(r => r.Reviewer).HasMaxLength(CustomerReview.MaxReviewerLength).IsRequired();
            entity.Property(r => r.Reason).HasMaxLength(CustomerReview.MaxReasonLength);
            entity.Property(r => r.Decided).HasConversion(WriteAsUtc);
        });
    }
}
