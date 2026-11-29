using Microsoft.Extensions.Caching.Distributed;

namespace Nurses.Api.Streaming.Infrastructure;

public interface IActiveConnectionRegistry
{
    Task RegisterAsync(string connectionId, string subject, CancellationToken cancellationToken);
    Task RefreshAsync(string connectionId, CancellationToken cancellationToken);
    Task RemoveAsync(string connectionId, CancellationToken cancellationToken);
}

public sealed class RedisActiveConnectionRegistry(IDistributedCache cache) : IActiveConnectionRegistry
{
    private static readonly TimeSpan ConnectionTtl = TimeSpan.FromMinutes(2);

    public Task RegisterAsync(string connectionId, string subject, CancellationToken cancellationToken) =>
        cache.SetStringAsync(
            CacheKey(connectionId),
            subject,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ConnectionTtl },
            cancellationToken);

    public async Task RefreshAsync(string connectionId, CancellationToken cancellationToken)
    {
        var key = CacheKey(connectionId);
        var subject = await cache.GetStringAsync(key, cancellationToken);
        if (subject is null)
        {
            throw new InvalidOperationException("The active connection entry is missing or expired.");
        }

        await cache.SetStringAsync(
            key,
            subject,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ConnectionTtl },
            cancellationToken);
    }

    public Task RemoveAsync(string connectionId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(CacheKey(connectionId), cancellationToken);

    private static string CacheKey(string connectionId) => $"active-connection:{connectionId}";
}
