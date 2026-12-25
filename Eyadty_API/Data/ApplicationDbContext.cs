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
        public DbSet<DoctorRating> DoctorRatings { get; set; }
        public DbSet<AppointmentRating> AppointmentRatings { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Patient> Patients { get; set; }
        public DbSet<DoctorWorkingHours> DoctorWorkingHours { get; set; }
        public DbSet<Appointment> Appointments { get; set; }
        public DbSet<Visit> Visits { get; set; }
        public DbSet<Prescription> Prescriptions { get; set; }
        public DbSet<PrescriptionItem> PrescriptionItems { get; set; }
        public DbSet<PasswordResetChallenge> PasswordResetChallenges { get; set; }
        public DbSet<EmailConfirmationChallenge> EmailConfirmationChallenges
        {
            get;
            set;
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.Entity<AppointmentRating>(rating =>
            {
                rating.HasKey(r => r.AppointmentId);
                rating.HasOne(r => r.Appointment).WithOne().HasForeignKey<AppointmentRating>(r => r.AppointmentId);
                rating.ToTable("AppointmentRatings", table => table.HasCheckConstraint("CK_AppointmentRatings_Stars",
                    Database.IsNpgsql() ? "\"Stars\" BETWEEN 1 AND 5" : "[Stars] BETWEEN 1 AND 5"));
            });
            builder.Entity<DoctorRating>(rating =>
            {
                rating.HasKey(r => r.VisitId);
                rating.HasOne(r => r.Visit).WithOne().HasForeignKey<DoctorRating>(r => r.VisitId);
                rating.ToTable("DoctorRatings", table => table.HasCheckConstraint("CK_DoctorRatings_Stars",
                    Database.IsNpgsql() ? "\"Stars\" BETWEEN 1 AND 5" : "[Stars] BETWEEN 1 AND 5"));
            });
            string Check(string sql) => Database.IsNpgsql()
                ? System.Text.RegularExpressions.Regex.Replace(sql, @"\[([^\]]+)\]", "\"$1\"") : sql;
            builder.Entity<PasswordResetChallenge>()
                .HasOne<ApplicationUser>().WithOne()
                .HasForeignKey<PasswordResetChallenge>(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<EmailConfirmationChallenge>()
    .HasOne<ApplicationUser>()
    .WithOne()
    .HasForeignKey<EmailConfirmationChallenge>(c => c.UserId)
    .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<ApplicationUser>()
                .Property(u => u.IsActive)
                .HasDefaultValue(true);
            builder.Entity<Patient>(patient =>
            {
                patient.HasOne(p => p.User)
                    .WithOne()
                    .HasForeignKey<Patient>(p => p.UserId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<Doctor>(doctor =>
            {
                doctor.HasOne(d => d.Department)
                    .WithMany(dep => dep.Doctors)
                    .HasForeignKey(d => d.DepartmentId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);
                doctor.HasOne(d => d.User)
                    .WithOne()
                    .HasForeignKey<Doctor>(d => d.UserId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

                doctor.ToTable("Doctors", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Doctors_AppointmentDurationMinutes_Positive",
                        Check("[AppointmentDurationMinutes] > 0"));
                });
            });
            builder.Entity<Department>(department =>
            {
                department.HasIndex(d => d.Name).IsUnique();
            });
            builder.Entity<DoctorWorkingHours>(hours =>
            {
                hours.HasOne(h => h.Doctor)
                    .WithMany()
                    .HasForeignKey(h => h.DoctorId)
                    .OnDelete(DeleteBehavior.Cascade);

                hours.HasIndex(h => new { h.DoctorId, h.DayOfWeek });
            });
            builder.Entity<Appointment>(appointment =>
            {
                appointment.HasOne(a => a.Patient)
                    .WithMany()
                    .HasForeignKey(a => a.PatientId)
                    .OnDelete(DeleteBehavior.Restrict);

                appointment.HasOne(a => a.Doctor)
                    .WithMany()
                    .HasForeignKey(a => a.DoctorId)
                    .OnDelete(DeleteBehavior.Restrict);
                appointment.HasOne(a => a.Department)
    .WithMany()
    .HasForeignKey(a => a.DepartmentId)
    .IsRequired()
    .OnDelete(DeleteBehavior.Restrict);

                appointment.HasIndex(a => new { a.DoctorId, a.StartsAt });

                appointment.ToTable(table =>
                    table.HasCheckConstraint(
                        "CK_Appointments_TimeRange",
                        Check("[EndsAt] > [StartsAt]")));
            });
            builder.Entity<Visit>(visit =>
            {
                visit.HasOne(v => v.Appointment)
                    .WithOne()
                    .HasForeignKey<Visit>(v => v.AppointmentId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

                visit.ToTable("Visits", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Visits_CompletionTime",
                        Check("[CompletedAt] IS NULL OR [CompletedAt] >= [StartedAt]"));
                });
            });
            builder.Entity<Prescription>(prescription =>
            {
                prescription.HasOne(p => p.Visit)
                    .WithOne()
                    .HasForeignKey<Prescription>(p => p.VisitId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PrescriptionItem>(item =>
            {
                item.HasOne(i => i.Prescription)
                    .WithMany(p => p.Items)
                    .HasForeignKey(i => i.PrescriptionId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

                item.Property(i => i.Quantity)
                    .HasPrecision(18, 2);

                item.ToTable("PrescriptionItems", table =>
                {
                    table.HasCheckConstraint(
                        "CK_PrescriptionItems_Quantity",
                        Check("[Quantity] IS NULL OR [Quantity] > 0"));
                });
            });
        }
    }
}
