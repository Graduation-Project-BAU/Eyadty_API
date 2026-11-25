using Eyadty_API.DTOs.Prescriptions;
using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Prescriptions
{
    public class UpdatePrescriptionDto
    {
        [Required]
        [MinLength(1)]
        public List<CreatePrescriptionItemDto> Items { get; set; } = new();
    }
}
