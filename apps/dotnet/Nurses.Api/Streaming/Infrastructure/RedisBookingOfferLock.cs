using StackExchange.Redis;

namespace Nurses.Api.Streaming.Infrastructure;

public interface IBookingOfferLock
{
    Task<bool> TryAcquireAsync(string bookingId, string offerId, TimeSpan ttl);
    Task<bool> ReleaseAsync(string bookingId, string offerId);
}

public sealed class RedisBookingOfferLock(IConnectionMultiplexer connection) : IBookingOfferLock
{
    private const string ReleaseScript = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    public Task<bool> TryAcquireAsync(string bookingId, string offerId, TimeSpan ttl) =>
        connection.GetDatabase().StringSetAsync(Key(bookingId), offerId, ttl, When.NotExists);

    public async Task<bool> ReleaseAsync(string bookingId, string offerId)
    {
        var result = await connection.GetDatabase().ScriptEvaluateAsync(
            ReleaseScript,
            [Key(bookingId)],
            [offerId]);
        return (long)result == 1;
    }

    private static RedisKey Key(string bookingId) => $"nurses:booking-offer-lock:{bookingId}";
}
