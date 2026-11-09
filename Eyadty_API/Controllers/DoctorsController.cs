using Eyadty_API.Data;
using Eyadty_API.DTOs.Doctors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DoctorsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public DoctorsController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<ActionResult<List<DoctorResponseDto>>> GetDoctors()
        {
            var doctors = await _context.Doctors
                .AsNoTracking()
                .OrderBy(d => d.Id)
                .Select(d => new DoctorResponseDto
                {
                    Id = d.Id,
                    FullName = d.User.FullName,
                    Specialty = d.Specialty,
                    AppointmentDurationMinutes = d.AppointmentDurationMinutes
                })
                .ToListAsync();

            return Ok(doctors);
        }
    }
}