namespace DotNetBoilerplate.Application.DTOs.Products;

public sealed record ProductDto(
    Guid Id,
    string Name,
    string Sku,
    string Slug,
    string? Description,
    decimal Price,
    int Stock,
    string Category,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record CreateProductRequest(
    string Name,
    string Sku,
    string? Description,
    decimal Price,
    int Stock,
    string Category);

public sealed record UpdateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    string Category,
    bool IsActive);

public sealed record ProductFilterRequest(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    string? Category = null);
