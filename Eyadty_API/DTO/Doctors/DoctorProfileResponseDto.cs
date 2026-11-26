namespace Eyadty_API.DTOs.Doctors;

public class DoctorProfileResponseDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public string Specialty { get; set; } = string.Empty;
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
    public int AppointmentDurationMinutes { get; set; }
    public bool IsBookingEnabled { get; set; }
    public bool DepartmentBookingEnabled { get; set; }
    public string? Bio { get; set; }
}
