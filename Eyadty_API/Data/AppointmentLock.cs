using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Data;

internal static class AppointmentLock
{
    // Call inside a transaction so cancellation and visit creation share the same lock lifetime.
    public static Task AcquireAsync(ApplicationDbContext context, int appointmentId, CancellationToken cancellationToken)
    {
        var resource = $"Eyadty:Appointment:{appointmentId}";
        return context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {resource},
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'Appointment changes are busy.', 1;
            """, cancellationToken);
    }
}
