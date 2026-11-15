using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Appointments;

public class CreateAppointmentDto
{
    [Range(1, int.MaxValue)]
    public int DoctorId { get; set; }

    [Required]
    public DateTimeOffset? StartsAt { get; set; }
}
