using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Doctors
{
    public class UpdateDoctorBookingStatusDto
    {
        [Required]
        public bool? IsBookingEnabled { get; set; }
    }
}
