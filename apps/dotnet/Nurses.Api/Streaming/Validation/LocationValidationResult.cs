namespace Nurses.Api.Streaming.Validation;

public sealed record LocationValidationResult(bool IsValid, string? ErrorCode = null)
{
    public static LocationValidationResult Valid { get; } = new(true);

    public static LocationValidationResult Invalid(string errorCode) => new(false, errorCode);
}
