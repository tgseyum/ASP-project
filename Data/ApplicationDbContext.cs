using Microsoft.EntityFrameworkCore;
using myproject.Models;

namespace myproject.Data
{
    // ApplicationDbContext represents our connection to the database
    public class ApplicationDbContext : DbContext
    {

        // Constructor receives database configuration from Program.cs
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        // Represents the Students table
        public DbSet<Student> Students { get; set; }
        public DbSet<Course> Courses { get; set; }
        public DbSet<Enrollment> Enrollments { get; set; }
        public DbSet<LoginAccount> Logins { get; set; }
        public DbSet<UserProfile> UserProfiles { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<LoginAccount>()
                .HasIndex(account => account.NormalizedUsername).IsUnique();

            modelBuilder.Entity<LoginAccount>()
                .HasIndex(account => account.NormalizedEmail)
                .IsUnique();

            modelBuilder.Entity<UserProfile>()
                .HasOne(profile => profile.UserAccount)
                .WithOne(account => account.Profile)
                .HasForeignKey<UserProfile>(
                    profile => profile.UserAccountId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserProfile>()
                .HasIndex(profile => profile.UserAccountId)
                .IsUnique();

            modelBuilder.Entity<LoginAccount>()
                .HasIndex(user => user.GoogleSubject)
                .IsUnique()
                .HasFilter("[GoogleSubject] IS NOT NULL");
        }
    }
}

//John  , join , JOHN 
// Stigistb@gmail.com
// ABC123xyz@gmail.com
//abcD123ZMN@gmail.com  //AAMBCD123ZMN