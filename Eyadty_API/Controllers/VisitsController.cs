using Eyadty_API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Doctor")]
public class VisitsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public VisitsController(ApplicationDbContext context)
    {
        _context = context;
    }
}