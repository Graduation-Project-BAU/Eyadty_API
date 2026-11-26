using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTO.Doctors
{
    public class UpdateDoctorDto
    {
        [Required]
        public string FullName { get; set; } = string.Empty;

        [Required]
        public string Specialty { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int AppointmentDurationMinutes { get; set; }

        [Range(1, int.MaxValue)]
        public int DepartmentId { get; set; }
        [MaxLength(1000)]
        public string? Bio { get; set; }
    }
}
