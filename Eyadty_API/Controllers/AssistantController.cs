using System.Globalization;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Assistant;
using Eyadty_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController, Route("api/assistant")]
public sealed class AssistantController(ApplicationDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("faq"), AllowAnonymous]
    public IActionResult Faq([FromQuery] string language = "ar")
    {
        if (language is not ("ar" or "en")) return BadRequest();
        return Ok(new[] { "book", "department", "timezone", "my appointments" }
            .Select(prompt => AssistantKnowledge.Answer(prompt, language)));
    }
    [HttpPost("message"), AllowAnonymous, EnableRateLimiting("assistant")]
    public async Task<ActionResult<AssistantReply>> Ask(AssistantRequest request, CancellationToken ct)
    {
        var reply = AssistantKnowledge.Answer(request.Message, request.Language);
        if (reply.Intent is not ("doctors" or "hours" or "availability")) return Ok(reply);
        var query = db.Doctors.AsNoTracking().Where(d => d.User.IsActive);
        if (request.DoctorId.HasValue) query = query.Where(d => d.Id == request.DoctorId.Value);
        var candidates = await query.OrderBy(d => d.Id).Select(d => new AssistantDoctor(d.Id, d.User.FullName, d.Specialty)).Take(200).ToListAsync(ct);
        var text = AssistantKnowledge.Normalize(request.Message);
        var ignored = new HashSet<string>(new[] { "doctor", "doctors", "working", "hours", "available", "tomorrow", "today", "دكتور", "الدكتور", "الطبيب", "طبيب", "دوام", "ساعات", "متاح", "اليوم", "بكرا", "بكره", "غدا" }.Select(AssistantKnowledge.Normalize));
        var tokens = System.Text.RegularExpressions.Regex.Matches(text, @"[\p{L}]+").Select(m => m.Value)
            .Where(token => token.Length >= 3 && !ignored.Contains(token)).ToArray();
        var matched = candidates.Where(d => text.Contains(AssistantKnowledge.Normalize(d.Name)) || tokens.Any(token =>
            AssistantKnowledge.Normalize(d.Name).Split(' ').Contains(token) || AssistantKnowledge.Normalize(d.Specialty).Contains(token))).ToArray();
        var selected = (matched.Length > 0 ? matched : candidates.ToArray()).Take(6).ToArray();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman")).DateTime);
        if (new[] { "بكرا", "بكره", "غدا", "tomorrow" }.Any(word => text.Contains(word))) today = today.AddDays(1);
        var explicitDate = System.Text.RegularExpressions.Regex.Match(text, @"\d{4}-\d{2}-\d{2}").Value;
        if (DateOnly.TryParseExact(explicitDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) today = parsed;
        return Ok(reply with { Doctors = selected, Date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
    }
}
