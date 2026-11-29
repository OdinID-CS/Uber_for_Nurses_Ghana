using MessagePack;

namespace Nurses.Api.Streaming.Contracts;

[MessagePackObject]
public sealed record ShiftRequest(
    [property: Key(0)] string ShiftId,
    [property: Key(1)] GeoCoordinate Location,
    [property: Key(2)] string RequiredSpecialty);

public sealed record ShiftDispatchCommand(ShiftRequest Shift, int RadiusMeters);


[MessagePackObject]
public sealed record ShiftMatch(
    [property: Key(0)] string ShiftId,
    [property: Key(1)] string NurseId,
    [property: Key(2)] double DistanceMeters,
    [property: Key(3)] string RequiredSpecialty);

[MessagePackObject]
public sealed record AvailabilityRevocation(
    [property: Key(0)] string Reason);

public sealed record NearbyNurse(
    string NurseId,
    double Latitude,
    double Longitude,
    double DistanceMeters);
