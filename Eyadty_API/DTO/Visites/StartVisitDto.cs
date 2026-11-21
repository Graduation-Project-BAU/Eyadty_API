using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Visits;

public class StartVisitDto
{
    [Range(1, int.MaxValue)]
    public int AppointmentId { get; set; }
}