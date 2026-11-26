namespace Eyadty_API.DTOs.Doctors
{
    public class DoctorResponseDto
    {
        public int Id { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string Specialty { get; set; } = string.Empty;

        public int AppointmentDurationMinutes { get; set; }
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = string.Empty;
        public bool IsBookingEnabled { get; set; }
        public bool DepartmentBookingEnabled { get; set; }
        public bool IsActive { get; set; }
        public string? Bio { get; set; }
    }
}
