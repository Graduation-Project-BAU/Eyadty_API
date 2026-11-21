using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Prescriptions;

public class CreatePrescriptionItemDto
{
    [Required]
    [MaxLength(200)]
    public string MedicationName { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Dose { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Frequency { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string Duration { get; set; } = string.Empty;

    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal? Quantity { get; set; }

    [MaxLength(50)]
    public string? Unit { get; set; }

    [MaxLength(1000)]
    public string? Instructions { get; set; }
}