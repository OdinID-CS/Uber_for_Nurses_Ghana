using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Validation;

public sealed class NurseLocationUpdateValidator(TimeProvider timeProvider)
{
    private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MaximumFutureSkew = TimeSpan.FromSeconds(30);

    public LocationValidationResult Validate(NurseLocationUpdate? update)
    {
        if (update is null ||
            string.IsNullOrWhiteSpace(update.NurseId) ||
            update.NurseId.Length > 128)
        {
            return LocationValidationResult.Invalid("INVALID_NURSE_ID");
        }

        if (!double.IsFinite(update.Latitude) ||
            !double.IsFinite(update.Longitude) ||
            update.Latitude is < -90 or > 90 ||
            update.Longitude is < -180 or > 180 ||
            (update.Latitude == 0 && update.Longitude == 0))
        {
            return LocationValidationResult.Invalid("INVALID_COORDINATES");
        }

        var now = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var oldestAccepted = now - (long)MaximumAge.TotalMilliseconds;
        var newestAccepted = now + (long)MaximumFutureSkew.TotalMilliseconds;
        if (update.Timestamp < oldestAccepted || update.Timestamp > newestAccepted)
        {
            return LocationValidationResult.Invalid("INVALID_TIMESTAMP");
        }

        return LocationValidationResult.Valid;
    }
}
