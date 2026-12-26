using DotNetBoilerplate.Application.Common.Helpers;
using DotNetBoilerplate.Application.DTOs.Auth;
using DotNetBoilerplate.Domain.Entities;
using DotNetBoilerplate.Domain.Enums;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using FluentValidation;
using Microsoft.Extensions.Logging;
using ValidationException = DotNetBoilerplate.Domain.Exceptions.ValidationException;

namespace DotNetBoilerplate.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
    Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IValidator<RegisterRequest> _registerValidator;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IDateTimeProvider dateTimeProvider,
        IValidator<RegisterRequest> registerValidator,
        IValidator<LoginRequest> loginValidator,
        ILogger<AuthService> logger)
    {
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _dateTimeProvider = dateTimeProvider;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await _registerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            throw new ValidationException(validation.ToDictionary());

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingUser is not null)
            throw new ConflictException($"Email '{normalizedEmail}' is already registered.", "EMAIL_ALREADY_EXISTS");

        var user = new User
        {
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = UserRoles.User,
            IsActive = true
        };

        await _userRepository.AddAsync(user, cancellationToken);
        var authResponse = await IssueTokensAsync(user, cancellationToken);

        _logger.LogInformation("User registered successfully: {MaskedEmail} ({UserId})",
            StringHelper.MaskEmail(user.Email), user.Id);

        return authResponse;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await _loginValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            throw new ValidationException(validation.ToDictionary());

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user is null || !user.IsActive || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            _logger.LogWarning("Failed login attempt for {MaskedEmail}", StringHelper.MaskEmail(normalizedEmail));
            throw new UnauthorizedException("Invalid email or password.");
        }

        var authResponse = await IssueTokensAsync(user, cancellationToken);
        _logger.LogInformation("User logged in: {UserId}", user.Id);
        return authResponse;
    }

    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw new UnauthorizedException("Refresh token is required.");

        var existingToken = await _userRepository.GetRefreshTokenAsync(request.RefreshToken, cancellationToken);
        var now = _dateTimeProvider.UtcNow;

        if (existingToken is null || !existingToken.IsActive(now) || !existingToken.User.IsActive)
            throw new UnauthorizedException("Invalid or expired refresh token.");

        existingToken.RevokedAtUtc = now;
        return await IssueTokensAsync(existingToken.User, cancellationToken);
    }

    public async Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        return new CurrentUserResponse(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.IsActive,
            user.CreatedAtUtc);
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var (accessToken, accessExpiresAt) = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken(user.Id);

        await _userRepository.AddRefreshTokenAsync(refreshToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            accessToken,
            accessExpiresAt,
            refreshToken.Token,
            refreshToken.ExpiresAtUtc);
    }
}
