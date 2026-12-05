using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace Nurses.Api.Streaming.Infrastructure;

public interface INurseAvailabilityCache
{
    Task MarkAvailableAsync(string nurseId, CancellationToken cancellationToken);
    Task MarkUnavailableAsync(string nurseId, CancellationToken cancellationToken);
    Task RefreshAsync(string nurseId, CancellationToken cancellationToken);
}

public sealed class RedisNurseAvailabilityCache(
    IDistributedCache cache,
    IConnectionMultiplexer redis) : INurseAvailabilityCache
{
    private static readonly TimeSpan SessionTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TrackingHashTtl = TimeSpan.FromHours(12);

    public Task MarkAvailableAsync(string nurseId, CancellationToken cancellationToken) =>
        cache.SetStringAsync(Key(nurseId), "available", Options(), cancellationToken);

    public async Task MarkUnavailableAsync(string nurseId, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync(Key(nurseId), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await redis.GetDatabase().KeyDeleteAsync(TrackingKey(nurseId));
    }

    public async Task RefreshAsync(string nurseId, CancellationToken cancellationToken)
    {
        var key = Key(nurseId);
        if (await cache.GetStringAsync(key, cancellationToken) is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await redis.GetDatabase().KeyDeleteAsync(TrackingKey(nurseId));
            return;
        }

        await cache.SetStringAsync(key, "available", Options(), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var database = redis.GetDatabase();
        var trackingKey = TrackingKey(nurseId);
        if (await database.KeyExistsAsync(trackingKey))
        {
            await database.KeyExpireAsync(trackingKey, TrackingHashTtl);
        }
    }

    private static string Key(string nurseId) => $"nurse-active-session:{nurseId}";
    private static string TrackingKey(string nurseId) => $"nurse:tracking:{nurseId}";
    private static DistributedCacheEntryOptions Options() =>
        new() { AbsoluteExpirationRelativeToNow = SessionTtl };
}
