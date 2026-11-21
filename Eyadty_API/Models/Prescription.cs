namespace Eyadty_API.Models;

public class Prescription
{
    public int Id { get; set; }

    public int VisitId { get; set; }
    public Visit Visit { get; set; } = null!;

    public DateTimeOffset IssuedAt { get; set; }
}