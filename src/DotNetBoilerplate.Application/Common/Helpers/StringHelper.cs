using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DotNetBoilerplate.Application.Common.Helpers;

public static partial class StringHelper
{
    public static string Slugify(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        var cleaned = sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim();
        cleaned = NonAlphanumericRegex().Replace(cleaned, "-");
        cleaned = MultipleHyphensRegex().Replace(cleaned, "-");
        return cleaned.Trim('-');
    }

    public static string MaskEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return "***";

        var parts = email.Split('@', 2);
        var local = parts[0];
        var domain = parts[1];

        if (local.Length <= 2)
            return $"{local[0]}***@{domain}";

        return $"{local[0]}{new string('*', local.Length - 2)}{local[^1]}@{domain}";
    }

    public static string Truncate(string? value, int maxLength, string suffix = "...")
    {
        if (string.IsNullOrEmpty(value) || maxLength <= 0 || value.Length <= maxLength)
            return value ?? string.Empty;

        if (maxLength <= suffix.Length)
            return value[..maxLength];

        return string.Concat(value.AsSpan(0, maxLength - suffix.Length), suffix);
    }

    public static string NormalizeSku(string sku) =>
        sku.Trim().ToUpperInvariant().Replace(" ", "-");

    [GeneratedRegex(@"[^a-z0-9\s-]")]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex(@"[\s-]+")]
    private static partial Regex MultipleHyphensRegex();
}
