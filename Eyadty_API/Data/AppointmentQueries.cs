using Eyadty_API.Models;

namespace Eyadty_API.Data;

public static class AppointmentQueries
{
    public static IQueryable<Appointment> BlockingRebooking(ApplicationDbContext db, int patientId, int doctorId, DateTimeOffset now) =>
        db.Appointments.Where(a => a.PatientId == patientId && a.DoctorId == doctorId && a.CancelledAt == null && a.EndsAt > now
            && !db.Visits.Any(v => v.AppointmentId == a.Id && v.CompletedAt != null));
}
