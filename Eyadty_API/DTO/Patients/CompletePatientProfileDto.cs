using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Patients;

public class CompletePatientProfileDto
{
    [Required]
    public DateOnly? DateOfBirth { get; set; }
}