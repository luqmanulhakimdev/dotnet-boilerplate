namespace DotNetBoilerplate.Application.DTOs.External;

public sealed record ExternalPostDto(
    int UserId,
    int Id,
    string Title,
    string Body);

public interface IExternalApiClient
{
    Task<IReadOnlyList<ExternalPostDto>> GetPostsAsync(int limit = 10, CancellationToken cancellationToken = default);
    Task<ExternalPostDto?> GetPostByIdAsync(int id, CancellationToken cancellationToken = default);
}
