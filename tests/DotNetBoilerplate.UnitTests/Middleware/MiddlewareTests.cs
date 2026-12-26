using System.Text;
using System.Text.Json;
using DotNetBoilerplate.Api.Middleware;
using DotNetBoilerplate.Application.Common.Helpers;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DotNetBoilerplate.UnitTests.Middleware;

public sealed class MiddlewareTests
{
    [Fact]
    public async Task CorrelationIdMiddleware_UsesIncomingHeaderWhenProvided()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "incoming-corr-id";
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        context.Items[CorrelationIdMiddleware.ItemKey].Should().Be("incoming-corr-id");
        context.TraceIdentifier.Should().Be("incoming-corr-id");
    }

    [Fact]
    public async Task CorrelationIdMiddleware_GeneratesNewIdWhenMissing()
    {
        var context = new DefaultHttpContext();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        var generated = context.Items[CorrelationIdMiddleware.ItemKey]?.ToString();
        generated.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task IdempotencyMiddleware_ReplaysCachedResponseWhenKeyAndPayloadMatch()
    {
        var cacheMock = new Mock<ICacheService>();
        var bodyJson = "{\"name\":\"Keyboard\"}";
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/products";
        context.Request.Headers[IdempotencyMiddleware.HeaderName] = "idem-001";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(bodyJson));
        context.Response.Body = new MemoryStream();

        var expectedHash = HashHelper.ComputeSha256($"POST:/api/v1/products:{bodyJson}");
        cacheMock.Setup(c => c.GetAsync<IdempotencyMiddleware.CachedIdempotentResponse>(
                "idempotency:POST:/api/v1/products:idem-001",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdempotencyMiddleware.CachedIdempotentResponse(
                expectedHash, 201, "application/json", "{\"id\":\"123\"}"));

        var nextCalled = false;
        var middleware = new IdempotencyMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, NullLogger<IdempotencyMiddleware>.Instance);

        await middleware.InvokeAsync(context, cacheMock.Object);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(201);
        context.Response.Headers["X-Idempotent-Replayed"].ToString().Should().Be("true");
        context.Response.Body.Position = 0;
        var responseText = await new StreamReader(context.Response.Body).ReadToEndAsync();
        responseText.Should().Be("{\"id\":\"123\"}");
    }

    [Fact]
    public async Task IdempotencyMiddleware_ThrowsConflictWhenKeyReusedWithDifferentPayload()
    {
        var cacheMock = new Mock<ICacheService>();
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/products";
        context.Request.Headers[IdempotencyMiddleware.HeaderName] = "idem-001";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"name\":\"Different\"}"));

        cacheMock.Setup(c => c.GetAsync<IdempotencyMiddleware.CachedIdempotentResponse>(
                "idempotency:POST:/api/v1/products:idem-001",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdempotencyMiddleware.CachedIdempotentResponse(
                "different-hash", 201, "application/json", "{}"));

        var middleware = new IdempotencyMiddleware(_ => Task.CompletedTask, NullLogger<IdempotencyMiddleware>.Instance);

        var act = () => middleware.InvokeAsync(context, cacheMock.Object);

        await act.Should().ThrowAsync<ConflictException>()
            .Where(ex => ex.ErrorCode == "IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD");
    }

    [Fact]
    public async Task GlobalExceptionMiddleware_ReturnsProblemDetailsForNotFoundException()
    {
        var envMock = new Mock<IHostEnvironment>();
        envMock.Setup(e => e.EnvironmentName).Returns(Environments.Production);

        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/products/123";
        context.Items[CorrelationIdMiddleware.ItemKey] = "corr-999";
        context.Response.Body = new MemoryStream();

        var middleware = new GlobalExceptionMiddleware(
            _ => throw new NotFoundException("Product", "123"),
            NullLogger<GlobalExceptionMiddleware>.Instance,
            envMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(404);
        context.Response.ContentType.Should().Be("application/problem+json");
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("RESOURCE_NOT_FOUND");
        json.RootElement.GetProperty("correlationId").GetString().Should().Be("corr-999");
    }
}
