namespace Eyadty_API.DTOs.Doctors;

public class DoctorPatientVisitResponseDto
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string Complaint { get; set; } = string.Empty;
    public string Diagnosis { get; set; } = string.Empty;
    public string PatientInstructions { get; set; } = string.Empty;
    public string PrivateNotes { get; set; } = string.Empty;
    public DateTimeOffset? UpdatedAt { get; set; }
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
}
