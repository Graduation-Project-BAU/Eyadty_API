namespace Eyadty_API.DTOs.Doctors
{
    public class DoctorResponseDto
    {
        public int Id { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string Specialty { get; set; } = string.Empty;

        public int AppointmentDurationMinutes { get; set; }
    }
}