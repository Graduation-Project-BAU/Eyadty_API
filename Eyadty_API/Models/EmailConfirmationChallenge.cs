using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.Models;

public class EmailConfirmationChallenge
{
    [Key]
    [MaxLength(450)]
    public string UserId { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(64)]
    public string CodeHash { get; set; } = string.Empty;

    public DateTime SentAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public int FailedAttempts { get; set; }

    public DateTime SendWindowStartedAt { get; set; }
    public int SendCount { get; set; }
}