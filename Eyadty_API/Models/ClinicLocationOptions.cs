using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.Models;

// Demonstration destination only; replace through ClinicLocation__* environment variables.
public sealed class ClinicLocationOptions
{
    public const string SectionName = "ClinicLocation";
    [Required] public string NameEn { get; set; } = "Eyadty";
    [Required] public string NameAr { get; set; } = "عيادتي";
    [Required] public string AddressEn { get; set; } = "Queen Rania Street, Amman, Jordan";
    [Required] public string AddressAr { get; set; } = "شارع الملكة رانيا، عمّان، الأردن";
    [Range(-90d, 90d)] public double Latitude { get; set; } = 32.00690;
    [Range(-180d, 180d)] public double Longitude { get; set; } = 35.87449;
    public bool IsDemonstration { get; set; } = true;
}
