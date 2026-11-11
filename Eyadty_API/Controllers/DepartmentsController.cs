using Eyadty_API.Data;
using Eyadty_API.DTOs.Departments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DepartmentsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        public DepartmentsController(ApplicationDbContext context )
        {
            _context = context;
        }
        [HttpGet]
        public async Task<ActionResult<List<DepartmentResponseDto>>> GetDepartments()
        {
            var departments = await _context.Departments
                .AsNoTracking()
                .OrderBy(d => d.Id)
                .Select(d => new DepartmentResponseDto
                {
                    Id = d.Id,
                    Name = d.Name,
                    Description = d.Description,
                    IsBookingEnabled = d.IsBookingEnabled
                })
                .ToListAsync();
            return Ok(departments);
        }
        [HttpGet("{id:int}")]
        public async Task<ActionResult<DepartmentResponseDto>> GetDepartmentById(int id)
        {
            var department = await _context.Departments
                .AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DepartmentResponseDto
                {
                    Id = d.Id,
                    Name = d.Name,
                    Description = d.Description,
                    IsBookingEnabled = d.IsBookingEnabled
                })
                .FirstOrDefaultAsync();
            if (department == null)
            {
                return NotFound();
            }
            return Ok(department);
        }


    }
}
