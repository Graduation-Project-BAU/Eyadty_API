namespace Eyadty_API.DTOs.Clinic;

public sealed record ClinicLocationResponseDto(
    string NameEn, string NameAr, string AddressEn, string AddressAr,
    double Latitude, double Longitude, bool IsDemonstration);
