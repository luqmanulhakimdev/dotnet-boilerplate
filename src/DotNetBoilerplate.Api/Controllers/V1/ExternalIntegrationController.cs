using Asp.Versioning;
using DotNetBoilerplate.Application.DTOs.Common;
using DotNetBoilerplate.Application.DTOs.External;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DotNetBoilerplate.Api.Controllers.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/external")]
[Authorize]
public sealed class ExternalIntegrationController : ControllerBase
{
    private readonly IExternalApiClient _externalApiClient;
    private readonly ICurrentUserService _currentUserService;

    public ExternalIntegrationController(IExternalApiClient externalApiClient, ICurrentUserService currentUserService)
    {
        _externalApiClient = externalApiClient;
        _currentUserService = currentUserService;
    }

    [HttpGet("posts")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ExternalPostDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExternalPosts([FromQuery] int limit = 10, CancellationToken cancellationToken = default)
    {
        var posts = await _externalApiClient.GetPostsAsync(limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ExternalPostDto>>.Ok(posts, "External posts fetched.", _currentUserService.CorrelationId));
    }

    [HttpGet("posts/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<ExternalPostDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExternalPostById(int id, CancellationToken cancellationToken = default)
    {
        var post = await _externalApiClient.GetPostByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("ExternalPost", id);

        return Ok(ApiResponse<ExternalPostDto>.Ok(post, "External post fetched.", _currentUserService.CorrelationId));
    }
}
