namespace Eyadty_API.DTOs.Prescriptions;

public class PrescriptionItemResponseDto
{
    public int Id { get; set; }

    public string MedicationName { get; set; } = string.Empty;
    public string Dose { get; set; } = string.Empty;
    public string Frequency { get; set; } = string.Empty;
    public string Duration { get; set; } = string.Empty;

    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public string? Instructions { get; set; }
}