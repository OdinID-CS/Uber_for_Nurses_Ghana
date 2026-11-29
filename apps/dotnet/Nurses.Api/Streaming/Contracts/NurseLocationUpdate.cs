using MessagePack;

namespace Nurses.Api.Streaming.Contracts;

[MessagePackObject]
public sealed record NurseLocationUpdate(
    [property: Key(0)] string NurseId,
    [property: Key(1)] double Latitude,
    [property: Key(2)] double Longitude,
    [property: Key(3)] long Timestamp);
