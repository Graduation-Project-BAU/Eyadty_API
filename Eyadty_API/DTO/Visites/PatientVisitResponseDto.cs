namespace Eyadty_API.DTOs.Visits;

public class PatientVisitResponseDto
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }

    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public string Complaint { get; set; } = string.Empty;
    public string Diagnosis { get; set; } = string.Empty;
    public string PatientInstructions { get; set; } = string.Empty;
    public DateTimeOffset? UpdatedAt { get; set; }
}