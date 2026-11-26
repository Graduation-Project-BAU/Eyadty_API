using Eyadty_API.Data;
using Eyadty_API.DTOs.Departments;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Eyadty_API.DTOs.Doctors;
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
       

        [HttpGet("{departmentId:int}/doctors")]
        public async Task<ActionResult<List<DoctorResponseDto>>> GetDepartmentDoctors(int departmentId)
        {
            var department = await _context.Departments.FindAsync(departmentId);
            if (department == null)
            {
                return NotFound($"Department with ID {departmentId} not found.");
            }
            var doctors = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.DepartmentId == departmentId)
                .Select(d => new DoctorResponseDto
                {
                    Id = d.Id,
                    FullName = d.User.FullName,
                    Specialty = d.Specialty,
                    Bio = d.Bio,
                    AppointmentDurationMinutes = d.AppointmentDurationMinutes,
                    DepartmentId = d.DepartmentId,
                    DepartmentName = d.Department.Name,
                    IsBookingEnabled = d.IsBookingEnabled,
                    DepartmentBookingEnabled = d.Department.IsBookingEnabled,
                    IsActive = d.User.IsActive
                })
                .ToListAsync();
            return Ok(doctors);
        }
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<DepartmentResponseDto>> CreateDepartment([FromBody] CreateDepartmentDto createDepartmentDto)
        {
            var name = createDepartmentDto.Name.Trim();
            var description = createDepartmentDto.Description.Trim();

            var nameExists = await _context.Departments.AnyAsync(d => d.Name == name);
            if(nameExists)
            {
                return Conflict($"Department with name '{name}' already exists.");
            }
            var department = new Department
            {

                Name = name,
                Description = description,
                IsBookingEnabled = createDepartmentDto.IsBookingEnabled
            };
            _context.Departments.Add(department);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            when (ex.InnerException is SqlException sqlException
             && (sqlException.Number == 2601
                 || sqlException.Number == 2627))
            {
                return Conflict($"Department with name '{name}' already exists.");
            }
            var departmentResponseDto = new DepartmentResponseDto
            {
                Id = department.Id,
                Name = department.Name,
                Description = department.Description,
                IsBookingEnabled = department.IsBookingEnabled
            };

            return CreatedAtAction(nameof(GetDepartmentById), new { id = department.Id }, departmentResponseDto);
        }
        [HttpPut("{id:int}")]
        [Authorize(AuthenticationSchemes = "Bearer", Roles = "Admin")]
        public async Task<ActionResult<DepartmentResponseDto>> UpdateDepartment(int id, [FromBody] UpdateDepartmentDto updateDepartmentDto)
        {
            var department = await _context.Departments.FindAsync(id);
            if (department == null)
            {
                return NotFound();
            }
            var name = updateDepartmentDto.Name.Trim();
            var description = updateDepartmentDto.Description.Trim();
            var nameExists = await _context.Departments.AnyAsync(d => d.Name == name && d.Id != id);
            if (nameExists)
            {
                return Conflict($"Department with name '{name}' already exists.");
            }
            department.Name = name;
            department.Description = description;
            department.IsBookingEnabled =
            updateDepartmentDto.IsBookingEnabled.Value;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
                when (ex.InnerException is SqlException sqlException
                 && (sqlException.Number == 2601
                     || sqlException.Number == 2627))
            {
                return Conflict($"Department with name '{name}' already exists.");
            }
            var departmentResponseDto = new DepartmentResponseDto
            {
                Id = department.Id,
                Name = department.Name,
                Description = department.Description,
                IsBookingEnabled = department.IsBookingEnabled
            };
            return Ok(departmentResponseDto);
        }
        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteDepartment(int id)
        {
            var department = await _context.Departments.FindAsync(id);
            if (department == null)
            {
                return NotFound();
            }
            var hasDoctors = await _context.Doctors.AnyAsync(d => d.DepartmentId == id);
            if (hasDoctors)
            {
                return Conflict("This department cannot be deleted because doctors are assigned to it.");
            }
            _context.Departments.Remove(department);
            try
            {
                await _context.SaveChangesAsync();
            }
             catch (DbUpdateException ex)
             when (ex.InnerException is SqlException sqlException
             && sqlException.Number == 547)
            {
                return Conflict("Cannot delete the department because it has related data.");
            }

            return NoContent();
        }

    }
}
