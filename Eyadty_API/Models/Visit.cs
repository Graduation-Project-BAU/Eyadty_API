namespace Eyadty_API.Models;

public class Visit
{
    public int Id { get; set; }

    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public string Complaint { get; set; } = string.Empty;
    public string Diagnosis { get; set; } = string.Empty;
    public string PatientInstructions { get; set; } = string.Empty;
    public string PrivateNotes { get; set; } = string.Empty;
    public DateTimeOffset? UpdatedAt { get; set; }
}