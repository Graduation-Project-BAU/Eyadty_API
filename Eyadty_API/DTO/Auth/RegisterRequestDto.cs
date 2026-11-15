using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Auth
{
    public class RegisterRequestDto
    {
        [Required]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;

        [Required]
        public DateOnly? DateOfBirth { get; set; }
    }
}