namespace Eyadty_API.Models;

public sealed class AppointmentRating
{
    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public int Stars { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
