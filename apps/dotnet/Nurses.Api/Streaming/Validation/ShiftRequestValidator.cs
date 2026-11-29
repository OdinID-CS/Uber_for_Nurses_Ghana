using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Validation;

public sealed class ShiftRequestValidator
{
    public string? Validate(ShiftRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.ShiftId) || request.ShiftId.Length > 128)
        {
            return "INVALID_SHIFT_ID";
        }

        if (request.Location is null ||
            !double.IsFinite(request.Location.Latitude) ||
            !double.IsFinite(request.Location.Longitude) ||
            request.Location.Latitude is < -90 or > 90 ||
            request.Location.Longitude is < -180 or > 180 ||
            (request.Location.Latitude == 0 && request.Location.Longitude == 0))
        {
            return "INVALID_COORDINATES";
        }

        if (string.IsNullOrWhiteSpace(request.RequiredSpecialty) || request.RequiredSpecialty.Length > 64)
        {
            return "INVALID_SPECIALTY";
        }

        return null;
    }
}
