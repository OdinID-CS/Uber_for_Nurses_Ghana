using MessagePack;
using Microsoft.Extensions.Caching.Distributed;
using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Infrastructure;

public interface INurseLocationCache
{
    Task StoreAsync(NurseLocationUpdate update, CancellationToken cancellationToken);
}

public sealed class RedisNurseLocationCache(IDistributedCache cache) : INurseLocationCache
{
    private static readonly TimeSpan LocationTtl = TimeSpan.FromMinutes(2);
    private static readonly MessagePackSerializerOptions SerializerOptions =
        MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData);

    public Task StoreAsync(NurseLocationUpdate update, CancellationToken cancellationToken)
    {
        var key = $"nurse-location:{update.NurseId}";
        var payload = MessagePackSerializer.Serialize(update, SerializerOptions);
        return cache.SetAsync(
            key,
            payload,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = LocationTtl },
            cancellationToken);
    }
}
