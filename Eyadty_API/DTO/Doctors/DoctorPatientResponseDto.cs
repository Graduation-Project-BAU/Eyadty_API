namespace Eyadty_API.DTOs.Doctors;

public class DoctorPatientResponseDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public string? PhoneNumber { get; set; }
}
