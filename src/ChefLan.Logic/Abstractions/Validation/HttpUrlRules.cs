using FluentValidation;

namespace ChefLan.Logic.Abstractions.Validation;

internal static class HttpUrlRules
{
    /// <summary>
    /// http(s) only. These URLs are rendered by a frontend, so a stored javascript: or
    /// data: URI would be a stored-XSS vector.
    /// </summary>
    public static IRuleBuilderOptions<T, string?> MustBeHttpUrl<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => string.IsNullOrWhiteSpace(value)
                || (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
            .WithMessage("'{PropertyName}' must be an absolute http or https URL.");
}
