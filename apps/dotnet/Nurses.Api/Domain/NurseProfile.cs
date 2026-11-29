namespace Guaver.Core.Domain;

public enum VerificationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public sealed record NurseProfile
{
    public required string NurseId { get; init; }
    public string? FullName { get; init; }
    public VerificationStatus Status { get; init; } = VerificationStatus.Pending;
    public bool IsAvailable { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}
