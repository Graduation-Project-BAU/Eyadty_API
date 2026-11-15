using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Doctors;

public class SetDoctorWorkingHoursDto
{
    [Required]
    public List<DoctorWorkingHoursDto> Hours { get; set; } = null!;
}

public class DoctorWorkingHoursDto
{
    [Required]
    public DayOfWeek? DayOfWeek { get; set; }

    [Required]
    public TimeOnly? StartTime { get; set; }

    [Required]
    public TimeOnly? EndTime { get; set; }
}

public record DoctorAvailabilitySlotDto(
    TimeOnly StartTime,
    TimeOnly EndTime);