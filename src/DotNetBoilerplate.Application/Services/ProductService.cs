using DotNetBoilerplate.Application.Common.Helpers;
using DotNetBoilerplate.Application.DTOs.Products;
using DotNetBoilerplate.Application.Events;
using DotNetBoilerplate.Domain.Common;
using DotNetBoilerplate.Domain.Entities;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;
using FluentValidation;
using Microsoft.Extensions.Logging;
using ValidationException = DotNetBoilerplate.Domain.Exceptions.ValidationException;

namespace DotNetBoilerplate.Application.Services;

public interface IProductService
{
    Task<PagedList<ProductDto>> GetPagedAsync(ProductFilterRequest filter, CancellationToken cancellationToken = default);
    Task<ProductDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default);
    Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public sealed class ProductService : IProductService
{
    private const string CachePrefix = "product";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cacheService;
    private readonly IMessageProducer _messageProducer;
    private readonly ICurrentUserService _currentUserService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAppMetrics _metrics;
    private readonly IValidator<CreateProductRequest> _createValidator;
    private readonly IValidator<UpdateProductRequest> _updateValidator;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        ICacheService cacheService,
        IMessageProducer messageProducer,
        ICurrentUserService currentUserService,
        IDateTimeProvider dateTimeProvider,
        IAppMetrics metrics,
        IValidator<CreateProductRequest> createValidator,
        IValidator<UpdateProductRequest> updateValidator,
        ILogger<ProductService> logger)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _cacheService = cacheService;
        _messageProducer = messageProducer;
        _currentUserService = currentUserService;
        _dateTimeProvider = dateTimeProvider;
        _metrics = metrics;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _logger = logger;
    }

    public async Task<PagedList<ProductDto>> GetPagedAsync(ProductFilterRequest filter, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var pagedProducts = await _productRepository.GetPagedAsync(
            page, pageSize, filter.Search, filter.Category, cancellationToken);

        var dtos = pagedProducts.Items.Select(MapToDto).ToList();
        return new PagedList<ProductDto>(dtos, pagedProducts.Page, pagedProducts.PageSize, pagedProducts.TotalCount);
    }

    public async Task<ProductDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var cacheKey = GetCacheKey(id);
        var cached = await _cacheService.GetAsync<ProductDto>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            _metrics.RecordCacheHit(CachePrefix);
            return cached;
        }

        _metrics.RecordCacheMiss(CachePrefix);
        var product = await _productRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), id);

        var dto = MapToDto(product);
        await _cacheService.SetAsync(cacheKey, dto, CacheTtl, cancellationToken);
        return dto;
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            throw new ValidationException(validation.ToDictionary());

        var normalizedSku = StringHelper.NormalizeSku(request.Sku);
        var existing = await _productRepository.GetBySkuAsync(normalizedSku, cancellationToken);
        if (existing is not null)
            throw new ConflictException($"Product with SKU '{normalizedSku}' already exists.", "DUPLICATE_SKU");

        var product = new Product
        {
            Name = request.Name.Trim(),
            Sku = normalizedSku,
            Slug = StringHelper.Slugify(request.Name),
            Description = request.Description?.Trim(),
            Price = request.Price,
            Stock = request.Stock,
            Category = request.Category.Trim(),
            IsActive = true
        };

        await _productRepository.AddAsync(product, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = MapToDto(product);
        await _cacheService.SetAsync(GetCacheKey(product.Id), dto, CacheTtl, cancellationToken);

        _metrics.RecordProductCreated();
        await PublishProductEventAsync("ProductCreated", product, cancellationToken);

        _logger.LogInformation("Product created: {ProductId} ({Sku})", product.Id, product.Sku);
        return dto;
    }

    public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await _updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            throw new ValidationException(validation.ToDictionary());

        var product = await _productRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), id);

        product.Name = request.Name.Trim();
        product.Slug = StringHelper.Slugify(request.Name);
        product.Description = request.Description?.Trim();
        product.Price = request.Price;
        product.Stock = request.Stock;
        product.Category = request.Category.Trim();
        product.IsActive = request.IsActive;

        _productRepository.Update(product);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = MapToDto(product);
        await _cacheService.SetAsync(GetCacheKey(product.Id), dto, CacheTtl, cancellationToken);

        _metrics.RecordProductUpdated();
        await PublishProductEventAsync("ProductUpdated", product, cancellationToken);

        _logger.LogInformation("Product updated: {ProductId}", product.Id);
        return dto;
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), id);

        _productRepository.SoftDelete(product, _dateTimeProvider.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _cacheService.RemoveAsync(GetCacheKey(id), cancellationToken);

        _metrics.RecordProductDeleted();
        await PublishProductEventAsync("ProductDeleted", product, cancellationToken);

        _logger.LogInformation("Product soft-deleted: {ProductId}", product.Id);
    }

    private async Task PublishProductEventAsync(string eventType, Product product, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(_currentUserService.CorrelationId))
            headers["X-Correlation-Id"] = _currentUserService.CorrelationId;

        var evt = new ProductEvent(
            eventType,
            product.Id,
            product.Sku,
            product.Name,
            product.Price,
            _currentUserService.CorrelationId,
            _dateTimeProvider.UtcNow);

        try
        {
            await _messageProducer.PublishAsync(
                KafkaTopics.ProductEvents,
                product.Id.ToString(),
                evt,
                headers,
                cancellationToken);
            _metrics.RecordKafkaMessagePublished(KafkaTopics.ProductEvents);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish Kafka event {EventType} for product {ProductId}", eventType, product.Id);
        }
    }

    private static string GetCacheKey(Guid id) => $"{CachePrefix}:{id}";

    private static ProductDto MapToDto(Product product) =>
        new(
            product.Id,
            product.Name,
            product.Sku,
            product.Slug,
            product.Description,
            product.Price,
            product.Stock,
            product.Category,
            product.IsActive,
            product.CreatedAtUtc,
            product.UpdatedAtUtc);
}
