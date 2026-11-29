using MessagePack;

namespace Nurses.Api.Streaming.Contracts;

[MessagePackObject]
public sealed record GeoCoordinate(
    [property: Key(0)] double Latitude,
    [property: Key(1)] double Longitude);
