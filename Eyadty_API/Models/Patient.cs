namespace Eyadty_API.Models
{
    public class Patient
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        public DateOnly? DateOfBirth { get; set; }
    }
}
