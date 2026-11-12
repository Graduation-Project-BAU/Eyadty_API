using Eyadty_API.Data;
using Eyadty_API.DTO.Doctors;
using Eyadty_API.DTOs.Doctors;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;


namespace Eyadty_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DoctorsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;


        public DoctorsController(ApplicationDbContext context, UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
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
        [HttpGet("{id:int}")]
        public async Task<ActionResult<DoctorResponseDto>> GetDoctorById(int id)
        {
            var doctor = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DoctorResponseDto
                {
                    Id = d.Id,
                    FullName = d.User.FullName,
                    Specialty = d.Specialty,
                    AppointmentDurationMinutes = d.AppointmentDurationMinutes
                })
                .FirstOrDefaultAsync();

            if (doctor is null)
            {
                return NotFound();
            }

            return Ok(doctor);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<DoctorResponseDto>> CreateDoctor(
            [FromBody] CreateDoctorDto createDoctorDto)
        {
            
            var department = await _context.Departments
                .FindAsync(createDoctorDto.DepartmentId);

            if (department == null)
            {
                return BadRequest("Department does not exist.");
            }

          
            var emailExists = await _userManager.FindByEmailAsync(
                createDoctorDto.Email);

            if (emailExists != null)
            {
                return Conflict("Email is already registered.");
            }

            var user = new ApplicationUser
            {
                UserName = createDoctorDto.Email,
                Email = createDoctorDto.Email,
                FullName = createDoctorDto.FullName.Trim()
            };

            var userResult = await _userManager.CreateAsync(
                user, createDoctorDto.Password);

            if (!userResult.Succeeded)
            {
                return BadRequest(userResult.Errors);
            }

            
            if (!await _roleManager.RoleExistsAsync("Doctor"))
            {
                await _roleManager.CreateAsync(new IdentityRole("Doctor"));
            }

           
            var roleResult = await _userManager.AddToRoleAsync(user, "Doctor");

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                return BadRequest(roleResult.Errors);
            }

          
            var doctor = new Doctor
            {
                UserId = user.Id,
                Specialty = createDoctorDto.Specialty.Trim(),
                AppointmentDurationMinutes =
                    createDoctorDto.AppointmentDurationMinutes,
                DepartmentId = createDoctorDto.DepartmentId
            };

            _context.Doctors.Add(doctor);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch
            {
                await _userManager.DeleteAsync(user);
                throw;
            }

            
            var response = new DoctorResponseDto
            {
                Id = doctor.Id,
                FullName = user.FullName,
                Specialty = doctor.Specialty,
                AppointmentDurationMinutes =
                    doctor.AppointmentDurationMinutes
            };

            return CreatedAtAction(
                nameof(GetDoctorById),
                new { id = doctor.Id },
                response);
        }

        [HttpPut("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateDoctor(
            int id,
            [FromBody] UpdateDoctorDto updateDoctorDto)
        {
           
            var doctor = await _context.Doctors.FindAsync(id);

            if (doctor == null)
            {
                return NotFound("Doctor not found.");
            }

         
            var department = await _context.Departments
                .FindAsync(updateDoctorDto.DepartmentId);

            if (department == null)
            {
                return BadRequest("Department does not exist.");
            }

            
            var user = await _userManager.FindByIdAsync(doctor.UserId);

            if (user == null)
            {
                return NotFound("Doctor user account not found.");
            }

            
            user.FullName = updateDoctorDto.FullName.Trim();

            var userResult = await _userManager.UpdateAsync(user);

            if (!userResult.Succeeded)
            {
                return BadRequest(userResult.Errors);
            }

            
            doctor.Specialty = updateDoctorDto.Specialty.Trim();

            doctor.AppointmentDurationMinutes =
                updateDoctorDto.AppointmentDurationMinutes;

            doctor.DepartmentId = updateDoctorDto.DepartmentId;

            await _context.SaveChangesAsync();

            return NoContent();
        }


        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteDoctor(int id)
        {
           
            var doctor = await _context.Doctors.FindAsync(id);

            if (doctor == null)
            {
                return NotFound("Doctor not found.");
            }

          
            var user = await _userManager.FindByIdAsync(doctor.UserId);

            if (user == null)
            {
                return NotFound("Doctor user account not found.");
            }

         
            _context.Doctors.Remove(doctor);

            await _context.SaveChangesAsync();

          
            var result = await _userManager.DeleteAsync(user);

            if (!result.Succeeded)
            {
                return BadRequest(result.Errors);
            }

            return NoContent();
        }

    }
}
