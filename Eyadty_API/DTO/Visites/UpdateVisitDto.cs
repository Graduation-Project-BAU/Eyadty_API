using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Visits;

public class UpdateVisitDto
{
    [Required]
    public string Complaint { get; set; } = string.Empty;

    [Required]
    public string Diagnosis { get; set; } = string.Empty;

    public string? PatientInstructions { get; set; }

    public string? PrivateNotes { get; set; }
}