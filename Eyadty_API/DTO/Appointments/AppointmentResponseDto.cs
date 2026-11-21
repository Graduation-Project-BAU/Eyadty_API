namespace Eyadty_API.DTOs.Appointments;

public class AppointmentResponseDto
{
    public int Id { get; set; }

    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;

    public string Specialty { get; set; } = string.Empty;

    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;

    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public string Status { get; set; } = string.Empty;
}