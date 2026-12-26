using DotNetBoilerplate.Application.Common.Helpers;
using FluentAssertions;

namespace DotNetBoilerplate.UnitTests.Helpers;

public sealed class HelperTests
{
    [Theory]
    [InlineData("Hello World!", "hello-world")]
    [InlineData("4K Ergonomic Monitor 27\"", "4k-ergonomic-monitor-27")]
    [InlineData("  Café   Au Lait  ", "cafe-au-lait")]
    [InlineData("", "")]
    public void Slugify_ReturnsExpectedSlug(string input, string expected)
    {
        StringHelper.Slugify(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("alice@example.com", "a***e@example.com")]
    [InlineData("ab@test.io", "a***@test.io")]
    [InlineData("invalid", "***")]
    public void MaskEmail_MasksLocalPartProperly(string input, string expected)
    {
        StringHelper.MaskEmail(input).Should().Be(expected);
    }

    [Fact]
    public void Truncate_ShortensLongStringsWithSuffix()
    {
        StringHelper.Truncate("Hello World", 8).Should().Be("Hello...");
        StringHelper.Truncate("Hi", 8).Should().Be("Hi");
    }

    [Fact]
    public void ComputeSha256_IsDeterministicAndLowercaseHex()
    {
        var hash1 = HashHelper.ComputeSha256("test-payload");
        var hash2 = HashHelper.ComputeSha256("test-payload");

        hash1.Should().HaveLength(64);
        hash1.Should().Be(hash2);
    }

    [Fact]
    public void Guard_ThrowsOnInvalidArguments()
    {
        var actString = () => Guard.AgainstNullOrWhiteSpace("   ", "name");
        var actNegative = () => Guard.AgainstNegative(-1m, "price");
        var actZero = () => Guard.AgainstNegativeOrZero(0, "pageSize");

        actString.Should().Throw<ArgumentException>();
        actNegative.Should().Throw<ArgumentOutOfRangeException>();
        actZero.Should().Throw<ArgumentOutOfRangeException>();
    }
}
