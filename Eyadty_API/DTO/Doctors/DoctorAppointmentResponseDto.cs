namespace Eyadty_API.DTOs.Doctors;

public class DoctorAppointmentResponseDto
{
    public int Id { get; set; }

    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;

    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    public string Status { get; set; } = string.Empty;
}