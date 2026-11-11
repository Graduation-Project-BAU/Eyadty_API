using System.ComponentModel.DataAnnotations;
namespace Eyadty_API.DTOs.Departments
{
    public class UpdateDepartmentDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Description { get; set; } = string.Empty;
        [Required]
        public bool? IsBookingEnabled { get; set; } 
    }
}
