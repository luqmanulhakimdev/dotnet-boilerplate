using DotNetBoilerplate.Application.DTOs.Auth;
using DotNetBoilerplate.Application.Services;
using DotNetBoilerplate.Application.Validators;
using DotNetBoilerplate.Domain.Entities;
using DotNetBoilerplate.Domain.Enums;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DotNetBoilerplate.UnitTests.Services;

public sealed class AuthServiceTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<IPasswordHasher> _hasherMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IDateTimeProvider> _dateTimeMock = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        var now = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _hasherMock.Setup(x => x.Hash(It.IsAny<string>())).Returns("hashed-password");
        _tokenServiceMock.Setup(x => x.GenerateAccessToken(It.IsAny<User>()))
            .Returns(("access-jwt-token", now.AddMinutes(30)));
        _tokenServiceMock.Setup(x => x.GenerateRefreshToken(It.IsAny<Guid>()))
            .Returns((Guid uid) => new RefreshToken
            {
                UserId = uid,
                Token = "refresh-token-xyz",
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddDays(7)
            });

        _sut = new AuthService(
            _userRepoMock.Object,
            _uowMock.Object,
            _hasherMock.Object,
            _tokenServiceMock.Object,
            _dateTimeMock.Object,
            new RegisterRequestValidator(),
            new LoginRequestValidator(),
            NullLogger<AuthService>.Instance);
    }

    [Fact]
    public async Task RegisterAsync_WithValidRequest_CreatesUserAndReturnsTokens()
    {
        var request = new RegisterRequest("Alice@Example.com", "Alice Doe", "StrongPass1");
        _userRepoMock.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var result = await _sut.RegisterAsync(request);

        result.Email.Should().Be("alice@example.com");
        result.Role.Should().Be(UserRoles.User);
        result.AccessToken.Should().Be("access-jwt-token");
        result.RefreshToken.Should().Be("refresh-token-xyz");
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_WhenEmailExists_ThrowsConflictException()
    {
        var request = new RegisterRequest("alice@example.com", "Alice Doe", "StrongPass1");
        _userRepoMock.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Email = "alice@example.com" });

        var act = () => _sut.RegisterAsync(request);

        await act.Should().ThrowAsync<ConflictException>()
            .Where(e => e.ErrorCode == "EMAIL_ALREADY_EXISTS");
    }

    [Fact]
    public async Task LoginAsync_WithInvalidPassword_ThrowsUnauthorizedException()
    {
        var user = new User { Email = "alice@example.com", PasswordHash = "stored-hash", IsActive = true };
        _userRepoMock.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("WrongPass1", "stored-hash")).Returns(false);

        var act = () => _sut.LoginAsync(new LoginRequest("alice@example.com", "WrongPass1"));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task RefreshTokenAsync_WithActiveToken_RevokesOldTokenAndIssuesNewTokens()
    {
        var user = new User { Id = Guid.NewGuid(), Email = "alice@example.com", FullName = "Alice", Role = UserRoles.User, IsActive = true };
        var existingToken = new RefreshToken
        {
            Token = "old-token",
            UserId = user.Id,
            User = user,
            CreatedAtUtc = _dateTimeMock.Object.UtcNow.AddDays(-1),
            ExpiresAtUtc = _dateTimeMock.Object.UtcNow.AddDays(6)
        };
        _userRepoMock.Setup(r => r.GetRefreshTokenAsync("old-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);

        var result = await _sut.RefreshTokenAsync(new RefreshTokenRequest("old-token"));

        existingToken.RevokedAtUtc.Should().NotBeNull();
        result.RefreshToken.Should().Be("refresh-token-xyz");
    }
}
