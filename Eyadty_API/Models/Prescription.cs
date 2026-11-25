namespace Eyadty_API.Models;

public class Prescription
{
    public ICollection<PrescriptionItem> Items { get; set; }
    = new List<PrescriptionItem>();
    public int Id { get; set; }

    public int VisitId { get; set; }
    public Visit Visit { get; set; } = null!;

    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}