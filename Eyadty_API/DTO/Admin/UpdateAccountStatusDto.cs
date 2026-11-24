using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Admin;

public class UpdateAccountStatusDto
{
    [Required]
    public bool? IsActive { get; set; }
}
