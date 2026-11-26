namespace Eyadty_API.DTOs.Prescriptions;

public class PrescriptionResponseDto
{
    public int Id { get; set; }
    public int VisitId { get; set; }

    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;

    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<PrescriptionItemResponseDto> Items { get; set; } = new();
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
}