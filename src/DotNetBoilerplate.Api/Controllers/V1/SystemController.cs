using Asp.Versioning;
using DotNetBoilerplate.Application.DTOs.Common;
using DotNetBoilerplate.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DotNetBoilerplate.Api.Controllers.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/system")]
[AllowAnonymous]
public sealed class SystemController : ControllerBase
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IHostEnvironment _environment;

    public SystemController(ICurrentUserService currentUserService, IHostEnvironment environment)
    {
        _currentUserService = currentUserService;
        _environment = environment;
    }

    [HttpGet("info")]
    public IActionResult GetInfo()
    {
        var payload = new
        {
            Service = "DotNetBoilerplate.Api",
            Environment = _environment.EnvironmentName,
            UtcNow = DateTime.UtcNow,
            CorrelationId = _currentUserService.CorrelationId
        };

        return Ok(ApiResponse<object>.Ok(payload, "Service is running.", _currentUserService.CorrelationId));
    }
}
