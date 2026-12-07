using Microsoft.EntityFrameworkCore;
using SecureVault.Core.Entities;

namespace SecureVault.Core.Data;

public class SecureVaultDbContext : DbContext
{
    public SecureVaultDbContext(DbContextOptions<SecureVaultDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Credential> Credentials => Set<Credential>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(100).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Credential>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.TargetSystem).HasMaxLength(200).IsRequired();
            e.Property(x => x.AccountUsername).HasMaxLength(150).IsRequired();
            e.Property(x => x.EncryptedPassword).IsRequired();
            e.Property(x => x.Nonce).HasMaxLength(12).IsRequired();
            e.Property(x => x.Tag).HasMaxLength(16).IsRequired();
            e.HasOne(x => x.CreatedBy).WithMany()
                .HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AccessRequest>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Credential).WithMany()
                .HasForeignKey(x => x.CredentialId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.RequestedBy).WithMany()
                .HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ApprovedBy).WithMany()
                .HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Details).HasMaxLength(1000);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasIndex(x => x.Timestamp);
        });
    }
}
