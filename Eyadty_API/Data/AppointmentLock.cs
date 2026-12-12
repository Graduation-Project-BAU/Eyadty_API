using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Data;

internal static class AppointmentLock
{
    // Call inside a transaction so cancellation and visit creation share the same lock lifetime.
    public static Task AcquireAsync(ApplicationDbContext context, int appointmentId, CancellationToken cancellationToken)
    {
        var resource = $"Eyadty:Appointment:{appointmentId}";
        return DatabaseLock.AcquireAsync(context, resource, cancellationToken);
    }
}
