using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Prescriptions;

public class CreatePrescriptionDto
{
    [Range(1, int.MaxValue)]
    public int VisitId { get; set; }

    [Required]
    [MinLength(1)]
    public List<CreatePrescriptionItemDto> Items { get; set; } = new();
}