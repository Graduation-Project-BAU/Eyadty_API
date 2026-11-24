using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Doctors;

public class UpdateDoctorProfileDto
{
    [Required]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [Phone]
    [MaxLength(30)]
    public string? PhoneNumber { get; set; }
}
