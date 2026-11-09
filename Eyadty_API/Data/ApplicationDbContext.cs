using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions options) : base(options)
        {
        }

        public DbSet<Doctor> Doctors { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Doctor>(doctor =>
            {
                doctor.HasOne(d => d.User)
                    .WithOne()
                    .HasForeignKey<Doctor>(d => d.UserId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

                doctor.ToTable("Doctors", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Doctors_AppointmentDurationMinutes_Positive",
                        "[AppointmentDurationMinutes] > 0");
                });
            });
        }
    }
}