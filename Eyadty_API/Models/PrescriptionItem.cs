using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.Models;

public class PrescriptionItem
{
    public int Id { get; set; }

    public int PrescriptionId { get; set; }
    public Prescription Prescription { get; set; } = null!;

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

    public decimal? Quantity { get; set; }

    [MaxLength(50)]
    public string? Unit { get; set; }

    [MaxLength(1000)]
    public string? Instructions { get; set; }
}