using Eyadty_API.Data;
using Eyadty_API.DTO.Doctors;
using Eyadty_API.DTOs.Doctors;
using Eyadty_API.DTOs.Prescriptions;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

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


        [HttpGet("me/patients/{patientId:int}")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<Eyadty_API.DTOs.Patients.PatientProfileResponseDto>> GetMyPatient(
            int patientId, CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var doctorId = await _context.Doctors
                .Where(d => d.UserId == userId)
                .Select(d => (int?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (doctorId is null)
            {
                return NotFound("Doctor profile not found.");
            }

            var patient = await _context.Patients
                .AsNoTracking()
                .Where(p => p.Id == patientId && _context.Appointments.Any(a =>
                    a.PatientId == p.Id && a.DoctorId == doctorId.Value))
                .Select(p => new Eyadty_API.DTOs.Patients.PatientProfileResponseDto
                {
                    Id = p.Id,
                    FullName = p.User.FullName,
                    Email = p.User.Email,
                    PhoneNumber = p.User.PhoneNumber,
                    DateOfBirth = p.DateOfBirth
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (patient is null)
            {
                return NotFound("Patient not found.");
            }

            return Ok(patient);
        }


        [HttpGet("me/patients/{patientId:int}/visits")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<List<DoctorPatientVisitResponseDto>>> GetMyPatientVisits(
            int patientId, CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var doctorId = await _context.Doctors
                .Where(d => d.UserId == userId)
                .Select(d => (int?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (doctorId is null)
            {
                return NotFound("Doctor profile not found.");
            }

            var visits = await _context.Visits
                .AsNoTracking()
                .Where(v => v.Appointment.PatientId == patientId &&
                    v.Appointment.DoctorId == doctorId.Value)
                .OrderByDescending(v => v.StartedAt)
                .ThenByDescending(v => v.Id)
                .Select(v => new DoctorPatientVisitResponseDto
                {
                    Id = v.Id,
                    AppointmentId = v.AppointmentId,
                    StartedAt = v.StartedAt,
                    CompletedAt = v.CompletedAt,
                    Complaint = v.Complaint,
                    Diagnosis = v.Diagnosis,
                    PatientInstructions = v.PatientInstructions,
                    PrivateNotes = v.PrivateNotes,
                    UpdatedAt = v.UpdatedAt,
                    DepartmentId = v.Appointment.DepartmentId,
                    DepartmentName = v.Appointment.Department.Name,
                })
                .ToListAsync(cancellationToken);

            return Ok(visits);
        }


        [HttpGet("me/patients/{patientId:int}/prescriptions")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<List<PrescriptionResponseDto>>> GetMyPatientPrescriptions(
            int patientId, CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var doctorId = await _context.Doctors
                .Where(d => d.UserId == userId)
                .Select(d => (int?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (doctorId is null)
            {
                return NotFound("Doctor profile not found.");
            }

            var prescriptions = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.Visit.Appointment.PatientId == patientId &&
                    p.Visit.Appointment.DoctorId == doctorId.Value)
                .OrderByDescending(p => p.IssuedAt)
                .ThenByDescending(p => p.Id)
                .Select(p => new PrescriptionResponseDto
                {
                    Id = p.Id,
                    VisitId = p.VisitId,
                    DoctorId = p.Visit.Appointment.DoctorId,
                    DoctorName = p.Visit.Appointment.Doctor.User.FullName,
                    IssuedAt = p.IssuedAt,
                    UpdatedAt = p.UpdatedAt,
                    DepartmentId = p.Visit.Appointment.DepartmentId,
                    DepartmentName = p.Visit.Appointment.Department.Name,
                    Items = p.Items.OrderBy(item => item.Id)
                        .Select(item => new PrescriptionItemResponseDto
                        {
                            Id = item.Id,
                            MedicationName = item.MedicationName,
                            Dose = item.Dose,
                            Frequency = item.Frequency,
                            Duration = item.Duration,
                            Quantity = item.Quantity,
                            Unit = item.Unit,
                            Instructions = item.Instructions
                        }).ToList()
                })
                .ToListAsync(cancellationToken);

            return Ok(prescriptions);
        }

        [HttpGet("me/patients")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<List<DoctorPatientResponseDto>>> GetMyPatients(
            CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var doctorId = await _context.Doctors
                .Where(d => d.UserId == userId)
                .Select(d => (int?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (doctorId is null)
            {
                return NotFound("Doctor profile not found.");
            }

            var patients = await _context.Patients
                .AsNoTracking()
                .Where(p => _context.Appointments.Any(a =>
                    a.PatientId == p.Id && a.DoctorId == doctorId.Value))
                .OrderBy(p => p.User.FullName)
                .ThenBy(p => p.Id)
                .Select(p => new DoctorPatientResponseDto
                {
                    Id = p.Id,
                    FullName = p.User.FullName,
                    DateOfBirth = p.DateOfBirth,
                    PhoneNumber = p.User.PhoneNumber
                })
                .ToListAsync(cancellationToken);

            return Ok(patients);
        }

        [HttpPut("me")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> UpdateMyProfile(
            [FromBody] UpdateDoctorProfileDto request,
            CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var user = await _context.Doctors
                .Where(d => d.UserId == userId)
                .Select(d => d.User)
                .SingleOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                return NotFound("Doctor profile not found.");
            }

            var phoneNumber = request.PhoneNumber?.Trim();
            if (string.IsNullOrWhiteSpace(phoneNumber))
            {
                phoneNumber = null;
            }

            user.FullName = request.FullName.Trim();
            if (user.PhoneNumber != phoneNumber)
            {
                user.PhoneNumber = phoneNumber;
                user.PhoneNumberConfirmed = false;
            }

            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return BadRequest(result.Errors);
            }

            return NoContent();
        }

        [HttpGet("me")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<DoctorProfileResponseDto>> GetMyProfile(
            CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            var doctor = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.UserId == userId)
                .Select(d => new DoctorProfileResponseDto
                {
                    Id = d.Id,
                    Bio = d.Bio,
                    FullName = d.User.FullName,
                    Email = d.User.Email,
                    PhoneNumber = d.User.PhoneNumber,
                    Specialty = d.Specialty,
                    DepartmentId = d.DepartmentId,
                    DepartmentName = d.Department.Name,
                    AppointmentDurationMinutes = d.AppointmentDurationMinutes,
                    IsBookingEnabled = d.IsBookingEnabled,
                    DepartmentBookingEnabled = d.Department.IsBookingEnabled
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (doctor is null)
            {
                return NotFound("Doctor profile not found.");
            }

            return Ok(doctor);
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
                    Bio = d.Bio,
                    FullName = d.User.FullName,
                    Specialty = d.Specialty,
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
                    Bio = d.Bio,
                    Specialty = d.Specialty,
                    AppointmentDurationMinutes = d.AppointmentDurationMinutes,
                    DepartmentId = d.DepartmentId,
                    DepartmentName = d.Department.Name,
                    IsBookingEnabled = d.IsBookingEnabled,
                    DepartmentBookingEnabled = d.Department.IsBookingEnabled,
                    IsActive = d.User.IsActive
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
                Bio = string.IsNullOrWhiteSpace(createDoctorDto.Bio)
          ? null
          : createDoctorDto.Bio.Trim(),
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

                Bio = doctor.Bio,
                AppointmentDurationMinutes =
                    doctor.AppointmentDurationMinutes,
                DepartmentId = doctor.DepartmentId,
                DepartmentName = department.Name,
                IsBookingEnabled = doctor.IsBookingEnabled,
                DepartmentBookingEnabled = department.IsBookingEnabled,
                IsActive = user.IsActive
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
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var lockResource = $"Eyadty:Appointments:Doctor:{id}";

            try
            {
                await DatabaseLock.AcquireAsync(_context, lockResource, default, 5000);
            }
            catch (Exception ex) when (DatabaseErrors.IsBusy(ex))
            {
                return Problem(
                    "The doctor's booking settings are temporarily busy. Try again.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var doctor = await _context.Doctors.FindAsync(id);

            if (doctor is null)
            {
                return NotFound("Doctor not found.");
            }

            var department = await _context.Departments
                .FindAsync(updateDoctorDto.DepartmentId);

            if (department is null)
            {
                return BadRequest("Department does not exist.");
            }

            var durationChanged =
                doctor.AppointmentDurationMinutes !=
                updateDoctorDto.AppointmentDurationMinutes;

            var departmentChanged =
                doctor.DepartmentId != updateDoctorDto.DepartmentId;

            if (durationChanged || departmentChanged)
            {
                var now = DateTimeOffset.UtcNow;

                var hasFutureAppointments = await _context.Appointments
                    .AnyAsync(a =>
                        a.DoctorId == id &&
                        a.CancelledAt == null &&
                        a.StartsAt > now);

                if (hasFutureAppointments)
                {
                    return Conflict(
                        "The department or appointment duration cannot be changed " +
                        "while the doctor has future appointments.");
                }
            }

            var user = await _userManager.FindByIdAsync(doctor.UserId);

            if (user is null)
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

            doctor.Bio = string.IsNullOrWhiteSpace(updateDoctorDto.Bio)
                ? null
                : updateDoctorDto.Bio.Trim();

            doctor.AppointmentDurationMinutes =
                updateDoctorDto.AppointmentDurationMinutes;

            doctor.DepartmentId = updateDoctorDto.DepartmentId;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return NoContent();
        }


        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteDoctor(int id)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                await DatabaseLock.AcquireAsync(
                    _context, $"Eyadty:Appointments:Doctor:{id}", default, 5000);
            }
            catch (Exception ex) when (DatabaseErrors.IsBusy(ex))
            {
                return Problem(
                    "The doctor's booking settings are temporarily busy. Try again.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var doctor = await _context.Doctors.Include(d => d.User)
                .SingleOrDefaultAsync(d => d.Id == id);
            if (doctor is null)
            {
                return NotFound("Doctor not found.");
            }

            if (doctor.UserId == _userManager.GetUserId(User))
            {
                return Conflict("You cannot delete your own account.");
            }

            if (await _context.Appointments.AnyAsync(a => a.DoctorId == id))
            {
                return Conflict("This doctor account cannot be deleted because it has appointments or clinical records. Disable the account from Accounts instead.");
            }
            if (await _context.Patients.AnyAsync(p => p.UserId == doctor.UserId))
            {
                return Conflict("This account also has a patient profile and cannot be deleted here. Disable the account from Accounts instead.");
            }
            if (await _userManager.IsInRoleAsync(doctor.User, "Admin"))
            {
                return Conflict("Administrator accounts cannot be deleted from doctor management.");
            }

            try
            {
                // Remove the profile first; its working hours cascade. Both saves share
                // this transaction, so a failed Identity deletion restores the profile.
                _context.Doctors.Remove(doctor);
                await _context.SaveChangesAsync();
                var result = await _userManager.DeleteAsync(doctor.User);
                if (!result.Succeeded)
                {
                    return Conflict("The account changed or could not be deleted. Refresh and try again.");
                }
                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex) when (DatabaseErrors.IsForeignKeyViolation(ex))
            {
                return Conflict("This doctor account cannot be deleted because it has related records. Disable the account from Accounts instead.");
            }
            return NoContent();
        }
        [HttpPut("{id:int}/working-hours")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> SetWorkingHours(
           int id,
           [FromBody] SetDoctorWorkingHoursDto request)
        {
            var doctorExists = await _context.Doctors
                .AnyAsync(d => d.Id == id);

            if (!doctorExists)
            {
                return NotFound();
            }

            if (request.Hours.Any(h =>
                h is null ||
                h.DayOfWeek is not { } day ||
                !Enum.IsDefined(day) ||
                h.StartTime is not { } start ||
                h.EndTime is not { } end ||
                start >= end))
            {
                return BadRequest(
                    "Each period must have a valid day and a start time before its end time.");
            }

            var hours = request.Hours
                .Select(h => new DoctorWorkingHours
                {
                    DoctorId = id,
                    DayOfWeek = h.DayOfWeek!.Value,
                    StartTime = h.StartTime!.Value,
                    EndTime = h.EndTime!.Value
                })
                .OrderBy(h => h.DayOfWeek)
                .ThenBy(h => h.StartTime)
                .ToList();

            for (var i = 1; i < hours.Count; i++)
            {
                var previous = hours[i - 1];
                var current = hours[i];

                if (previous.DayOfWeek == current.DayOfWeek &&
                    current.StartTime < previous.EndTime)
                {
                    return BadRequest(
                        "Working hours on the same day must not overlap.");
                }
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var lockResource = $"Eyadty:Appointments:Doctor:{id}";

            try
            {
                await DatabaseLock.AcquireAsync(_context, lockResource, default, 5000);
            }
            catch (Exception ex) when (DatabaseErrors.IsBusy(ex))
            {
                return Problem(
                    "The doctor's schedule is temporarily busy. Try again.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var currentHours = await _context.DoctorWorkingHours
                .AsNoTracking()
                .Where(h => h.DoctorId == id)
                .OrderBy(h => h.DayOfWeek)
                .ThenBy(h => h.StartTime)
                .ToListAsync();

            var scheduleUnchanged = currentHours
                .Select(h => (h.DayOfWeek, h.StartTime, h.EndTime))
                .SequenceEqual(
                    hours.Select(h => (h.DayOfWeek, h.StartTime, h.EndTime)));

            if (scheduleUnchanged)
            {
                return NoContent();
            }

            var now = DateTimeOffset.UtcNow;

            var hasFutureAppointments = await _context.Appointments
                .AnyAsync(a =>
                    a.DoctorId == id &&
                    a.CancelledAt == null &&
                    a.StartsAt > now);

            if (hasFutureAppointments)
            {
                return Conflict(
                    "Working hours cannot be changed while the doctor has future appointments.");
            }

            await _context.DoctorWorkingHours
                .Where(h => h.DoctorId == id)
                .ExecuteDeleteAsync();

            _context.DoctorWorkingHours.AddRange(hours);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return NoContent();
        }
        [HttpGet("{id:int}/working-hours")]
        public async Task<IActionResult> GetWorkingHours(int id, CancellationToken cancellationToken)
        {
            if (!await _context.Doctors.AnyAsync(d => d.Id == id, cancellationToken))
            {
                return NotFound("Doctor not found.");
            }

            var hours = await _context.DoctorWorkingHours.AsNoTracking()
                .Where(h => h.DoctorId == id)
                .OrderBy(h => h.DayOfWeek).ThenBy(h => h.StartTime)
                .Select(h => new { h.DayOfWeek, h.StartTime, h.EndTime })
                .ToListAsync(cancellationToken);
            return Ok(hours);
        }

        [HttpGet("{id:int}/availability")]
        public async Task<ActionResult<List<DoctorAvailabilitySlotDto>>> GetAvailability(  int id, [FromQuery, Required] DateOnly? date)
        {
            var doctor = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.Id == id)
               .Select(d => new
               {
                   d.AppointmentDurationMinutes,
                   DoctorBookingEnabled = d.IsBookingEnabled,
                   DoctorAccountActive = d.User.IsActive,
                   DepartmentBookingEnabled = d.Department.IsBookingEnabled
               })
                .FirstOrDefaultAsync();

            if (doctor is null)
            {
                return NotFound();
            }

            var slots = new List<DoctorAvailabilitySlotDto>();

            if (!doctor.DoctorBookingEnabled || !doctor.DepartmentBookingEnabled ||
                !doctor.DoctorAccountActive)
            {
                return Ok(slots);
            }
            if(date is null)
            {
                return BadRequest("Date query parameter is required.");
            }
            var clinicTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");
            var now = DateTimeOffset.UtcNow;
            var clinicNow = TimeZoneInfo.ConvertTime(now, clinicTimeZone);
            var requestedDate = date.Value;
            var clinicToday = DateOnly.FromDateTime(clinicNow.DateTime);

            if (requestedDate < clinicToday)
            {
                return BadRequest("Date cannot be in the past.");
            }
            if (requestedDate == DateOnly.MaxValue)
            {
                return BadRequest("Date is out of range.");
            }
            var dayStartLocal = requestedDate.ToDateTime(TimeOnly.MinValue);
            var dayEndLocal = requestedDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

            var dayStartUtc = new DateTimeOffset(
                TimeZoneInfo.ConvertTimeToUtc(dayStartLocal, clinicTimeZone));
            var dayEndUtc = new DateTimeOffset(
                TimeZoneInfo.ConvertTimeToUtc(dayEndLocal, clinicTimeZone));
            var bookings = await _context.Appointments
    .AsNoTracking()
    .Where(a =>
        a.DoctorId == id &&
        a.CancelledAt == null &&
        a.StartsAt < dayEndUtc &&
        a.EndsAt > dayStartUtc)
    .Select(a => new
    {
        a.StartsAt,
        a.EndsAt
    })
    .ToListAsync();

            var day = requestedDate.DayOfWeek;
            var hours = await _context.DoctorWorkingHours
                .AsNoTracking()
                .Where(h => h.DoctorId == id && h.DayOfWeek == day)
                .OrderBy(h => h.StartTime)
                .ToListAsync();

            var duration = TimeSpan.FromMinutes(doctor.AppointmentDurationMinutes);

            foreach (var period in hours)
            {
                var start = period.StartTime.ToTimeSpan();
                var end = period.EndTime.ToTimeSpan();

                while (end - start >= duration)
                {
                    var slotEnd = start + duration;

                    var slotStartTime = TimeOnly.FromTimeSpan(start);
                    var slotEndTime = TimeOnly.FromTimeSpan(slotEnd);

                    var slotStartLocal = requestedDate.ToDateTime(slotStartTime);
                    var slotEndLocal = requestedDate.ToDateTime(slotEndTime);

                    var slotStartUtc = new DateTimeOffset(
                        TimeZoneInfo.ConvertTimeToUtc(slotStartLocal, clinicTimeZone));
                    var slotEndUtc = new DateTimeOffset(
                        TimeZoneInfo.ConvertTimeToUtc(slotEndLocal, clinicTimeZone));

                    var overlaps = bookings.Any(b =>
                        b.StartsAt < slotEndUtc && b.EndsAt > slotStartUtc);

                    if (slotStartUtc > now && !overlaps)
                    {
                        slots.Add(new DoctorAvailabilitySlotDto(slotStartTime, slotEndTime));
                    }

                    start = slotEnd;
                }
            }

            return Ok(slots);
        }

        [HttpGet("me/appointments")]
        [Authorize(Roles = "Doctor")]
        public async Task<ActionResult<List<DoctorAppointmentResponseDto>>>
    GetMyAppointments(
        [FromQuery] string? filter,
        CancellationToken cancellationToken)
        {
            filter = filter?.Trim().ToLowerInvariant();

            if (!string.IsNullOrEmpty(filter) &&
                filter != "upcoming" &&
                filter != "past" &&
                filter != "cancelled")
            {
                return BadRequest(
                    "Filter must be upcoming, past, or cancelled.");
            }

            var userId = _userManager.GetUserId(User);

            if (userId is null)
            {
                return Unauthorized();
            }

            var doctor = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.UserId == userId)
                .Select(d => new { d.Id })
                .FirstOrDefaultAsync(cancellationToken);

            if (doctor is null)
            {
                return NotFound("Doctor not found.");
            }

            var now = DateTimeOffset.UtcNow;

            var query = _context.Appointments
                .AsNoTracking()
                .Where(a => a.DoctorId == doctor.Id);

            if (filter == "upcoming")
            {
                query = query.Where(a =>
                    a.CancelledAt == null &&
                    a.StartsAt > now);
            }
            else if (filter == "past")
            {
                query = query.Where(a =>
                    a.CancelledAt == null &&
                    a.EndsAt <= now);
            }
            else if (filter == "cancelled")
            {
                query = query.Where(a => a.CancelledAt != null);
            }

            var appointments = await query
     .OrderBy(a => a.StartsAt)
     .Select(a => new DoctorAppointmentResponseDto
     {
         Id = a.Id,
         PatientId = a.PatientId,
         PatientName = a.Patient.User.FullName,
         StartsAt = a.StartsAt,
         EndsAt = a.EndsAt,
         CancelledAt = a.CancelledAt,
         Status = a.CancelledAt.HasValue
             ? "Cancelled"
             : _context.Visits.Any(v =>
                 v.AppointmentId == a.Id &&
                 v.CompletedAt != null)
                 ? "Completed"
                 : _context.Visits.Any(v =>
                     v.AppointmentId == a.Id)
                     ? "InProgress"
                     : a.EndsAt <= now ? "Ended" : "Booked"
     })
     .ToListAsync(cancellationToken);

            return Ok(appointments);
        }
        [HttpGet("me/working-hours")]
        [Authorize(Roles ="Doctor")]
        public async Task<IActionResult> GetMyWorkingHours(CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }
            var doctor = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.UserId == userId)
                .Select(d => new { d.Id })
                .FirstOrDefaultAsync(cancellationToken);
            if (doctor is null)
            {
                return Forbid("");
            }
            var workingHours = await _context.DoctorWorkingHours
          .AsNoTracking()
          .Where(h => h.DoctorId == doctor.Id)
          .OrderBy(h => h.DayOfWeek)
          .ThenBy(h => h.StartTime)
           .Select(h => new
            {
              h.DayOfWeek,
              h.StartTime,
              h.EndTime
              })
                .ToListAsync(cancellationToken);

                return Ok(workingHours);
        }
        [HttpPatch("{id:int}/booking-status")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateBookingStatus(int id,[FromBody] UpdateDoctorBookingStatusDto request)
        {
            var doctor = await _context.Doctors.FindAsync(id);
            if (doctor is null)
            {
                return NotFound();
            }
            doctor.IsBookingEnabled = request.IsBookingEnabled.Value;
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }
}
