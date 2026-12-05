using Guaver.Core.Domain;

namespace Guaver.Core.Application.Abstractions;

public enum AvailabilityUpdateOutcome
{
    Updated,
    NotFound,
    VerificationRequired
}

public sealed record AvailabilityUpdateResult(
    AvailabilityUpdateOutcome Outcome,
    NurseProfile? Profile);

public interface INurseRepository
{
    Task<NurseProfile?> GetByIdAsync(string nurseId, CancellationToken cancellationToken);

    Task<AvailabilityUpdateResult> SetAvailabilityAsync(
        string nurseId,
        bool isAvailable,
        CancellationToken cancellationToken);
}
