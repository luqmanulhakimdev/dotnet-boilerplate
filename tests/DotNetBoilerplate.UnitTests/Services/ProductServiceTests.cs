using DotNetBoilerplate.Application.DTOs.Products;
using DotNetBoilerplate.Application.Events;
using DotNetBoilerplate.Application.Services;
using DotNetBoilerplate.Application.Validators;
using DotNetBoilerplate.Domain.Entities;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DotNetBoilerplate.UnitTests.Services;

public sealed class ProductServiceTests
{
    private readonly Mock<IProductRepository> _productRepoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<ICacheService> _cacheMock = new();
    private readonly Mock<IMessageProducer> _producerMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<IDateTimeProvider> _dateTimeMock = new();
    private readonly Mock<IAppMetrics> _metricsMock = new();
    private readonly ProductService _sut;

    public ProductServiceTests()
    {
        _dateTimeMock.Setup(x => x.UtcNow).Returns(new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc));
        _currentUserMock.Setup(x => x.CorrelationId).Returns("corr-123");

        _sut = new ProductService(
            _productRepoMock.Object,
            _uowMock.Object,
            _cacheMock.Object,
            _producerMock.Object,
            _currentUserMock.Object,
            _dateTimeMock.Object,
            _metricsMock.Object,
            new CreateProductRequestValidator(),
            new UpdateProductRequestValidator(),
            NullLogger<ProductService>.Instance);
    }

    [Fact]
    public async Task GetByIdAsync_WhenCached_ReturnsCachedProductAndRecordsCacheHit()
    {
        var id = Guid.NewGuid();
        var cachedDto = new ProductDto(id, "Cached Item", "SKU-001", "cached-item", null, 99.99m, 10, "Tech", true, DateTime.UtcNow, null);
        _cacheMock.Setup(c => c.GetAsync<ProductDto>($"product:{id}", It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedDto);

        var result = await _sut.GetByIdAsync(id);

        result.Should().BeEquivalentTo(cachedDto);
        _metricsMock.Verify(m => m.RecordCacheHit("product"), Times.Once);
        _productRepoMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WhenNotFound_ThrowsNotFoundException()
    {
        var id = Guid.NewGuid();
        _cacheMock.Setup(c => c.GetAsync<ProductDto>($"product:{id}", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductDto?)null);
        _productRepoMock.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        var act = () => _sut.GetByIdAsync(id);

        await act.Should().ThrowAsync<NotFoundException>();
        _metricsMock.Verify(m => m.RecordCacheMiss("product"), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_CreatesProductCachesAndPublishesKafkaEvent()
    {
        var request = new CreateProductRequest("Gaming Mouse", "ms 001", "Wireless mouse", 79.50m, 20, "Hardware");
        _productRepoMock.Setup(r => r.GetBySkuAsync("MS-001", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        var result = await _sut.CreateAsync(request);

        result.Name.Should().Be("Gaming Mouse");
        result.Sku.Should().Be("MS-001");
        result.Slug.Should().Be("gaming-mouse");
        _productRepoMock.Verify(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cacheMock.Verify(c => c.SetAsync($"product:{result.Id}", It.IsAny<ProductDto>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
        _producerMock.Verify(p => p.PublishAsync(
            KafkaTopics.ProductEvents,
            result.Id.ToString(),
            It.Is<ProductEvent>(e => e.EventType == "ProductCreated" && e.CorrelationId == "corr-123"),
            It.IsAny<IDictionary<string, string>?>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _metricsMock.Verify(m => m.RecordProductCreated(), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenSkuAlreadyExists_ThrowsConflictException()
    {
        var request = new CreateProductRequest("Gaming Mouse", "MS-001", null, 79.50m, 20, "Hardware");
        _productRepoMock.Setup(r => r.GetBySkuAsync("MS-001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Product { Sku = "MS-001" });

        var act = () => _sut.CreateAsync(request);

        await act.Should().ThrowAsync<ConflictException>()
            .Where(ex => ex.ErrorCode == "DUPLICATE_SKU");
    }

    [Fact]
    public async Task DeleteAsync_WhenProductExists_SoftDeletesInvalidatesCacheAndPublishesEvent()
    {
        var product = new Product { Id = Guid.NewGuid(), Name = "Mouse", Sku = "MS-1", Price = 10m, Category = "Hardware" };
        _productRepoMock.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);

        await _sut.DeleteAsync(product.Id);

        _productRepoMock.Verify(r => r.SoftDelete(product, It.IsAny<DateTime>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cacheMock.Verify(c => c.RemoveAsync($"product:{product.Id}", It.IsAny<CancellationToken>()), Times.Once);
        _metricsMock.Verify(m => m.RecordProductDeleted(), Times.Once);
    }
}
