using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Departments
{
    public class CreateDepartmentDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Description { get; set; } = string.Empty;

        public bool IsBookingEnabled { get; set; } = false;
    }
}
