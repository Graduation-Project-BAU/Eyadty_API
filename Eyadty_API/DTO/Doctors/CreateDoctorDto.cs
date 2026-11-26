using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Doctors
{
    public class CreateDoctorDto
    {
        [Required]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Specialty { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int AppointmentDurationMinutes { get; set; }


        [Range(1, int.MaxValue)]
        public int DepartmentId { get; set; }
        [MaxLength(1000)]
        public string? Bio { get; set; }


    }
}