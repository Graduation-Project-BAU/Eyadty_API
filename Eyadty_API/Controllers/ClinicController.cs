using Eyadty_API.DTOs.Clinic;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/clinic")]
public sealed class ClinicController(IOptions<ClinicLocationOptions> options) : ControllerBase
{
    // Public destination only. Patient coordinates are never accepted or stored here.
    [AllowAnonymous]
    [HttpGet("location")]
    public ActionResult<ClinicLocationResponseDto> GetLocation()
    {
        var location = options.Value;
        return Ok(new ClinicLocationResponseDto(
            location.NameEn, location.NameAr, location.AddressEn, location.AddressAr,
            location.Latitude, location.Longitude, location.IsDemonstration));
    }
}
