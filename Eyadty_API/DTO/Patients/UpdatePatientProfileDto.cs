using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Patients;

public class UpdatePatientProfileDto
{
    [Required]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [Phone]
    [MaxLength(30)]
    public string? PhoneNumber { get; set; }

    [Required]
    public DateOnly? DateOfBirth { get; set; }
}