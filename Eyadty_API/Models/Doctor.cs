using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.Models
{
    public class Doctor
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string Specialty { get; set; } = string.Empty;

        public int AppointmentDurationMinutes { get; set; }

        public int DepartmentId { get; set; }

        public Department Department { get; set; } = null!;

        public bool IsBookingEnabled { get; set; } = false;
        [MaxLength(1000)]
        public string? Bio { get; set; }
    }
}