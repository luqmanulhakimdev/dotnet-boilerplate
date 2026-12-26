using DotNetBoilerplate.Application.DTOs.Auth;
using DotNetBoilerplate.Application.DTOs.Products;
using DotNetBoilerplate.Application.Validators;
using FluentAssertions;

namespace DotNetBoilerplate.UnitTests.Validators;

public sealed class ValidatorTests
{
    [Fact]
    public void RegisterRequestValidator_FailsWhenPasswordIsWeak()
    {
        var validator = new RegisterRequestValidator();
        var result = validator.Validate(new RegisterRequest("user@test.com", "User", "weak"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(RegisterRequest.Password));
    }

    [Fact]
    public void CreateProductRequestValidator_FailsOnNegativePriceAndStock()
    {
        var validator = new CreateProductRequestValidator();
        var result = validator.Validate(new CreateProductRequest("Item", "SKU-1", null, -5m, -2, "Tech"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateProductRequest.Price));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateProductRequest.Stock));
    }
}
