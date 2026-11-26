using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Auth
{
    public class ResetPasswordRequestDto
    {
        [Required]
        [EmailAddress]
        [MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required]
        [RegularExpression("^[0-9]{6}$", ErrorMessage = "Code must contain exactly six digits.")]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(128)]
        public string NewPassword { get; set; } = string.Empty;
    }
}
