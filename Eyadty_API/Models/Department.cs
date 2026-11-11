using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.Models
{
    public class Department
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;


        [Required]
        [MaxLength(200)]
        public string Description { get; set; } = string.Empty;

        public bool IsBookingEnabled { get; set; } = false;
        public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>();
    }
}
