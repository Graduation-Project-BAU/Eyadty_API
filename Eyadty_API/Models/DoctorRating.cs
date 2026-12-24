namespace Eyadty_API.Models;

public sealed class DoctorRating
{
    public int VisitId { get; set; }
    public Visit Visit { get; set; } = null!;
    public int Stars { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
