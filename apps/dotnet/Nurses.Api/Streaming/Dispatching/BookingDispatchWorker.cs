using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Nurses.Api.Persistence;
using Nurses.Api.Streaming;

namespace Nurses.Api.Streaming.Dispatching;

public sealed class BookingDispatchWorker(
    DispatchStore store,
    IHubContext<TrackingHub> hubContext,
    IDistributedCache cache,
    IServiceScopeFactory scopeFactory,
    ILogger<BookingDispatchWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var transitions = store.AdvanceExpiredOffers(DateTimeOffset.UtcNow);
                foreach (var transition in transitions)
                {
                    await cache.RemoveAsync($"booking-offer-lock:{transition.BookingId}", stoppingToken);
                    await SetUnavailableAsync(transition.ExpiredNurseId, stoppingToken);
                    await hubContext.Clients
                        .Group(TrackingHub.NurseGroup(transition.ExpiredNurseId))
                        .SendAsync("AvailabilityRevoked", new { reason = "OFFER_TIMEOUT" }, stoppingToken);
                    if (transition.NextOffer is not { } offer) continue;

                    var ttl = offer.ExpiresAt - DateTimeOffset.UtcNow;
                    if (ttl <= TimeSpan.Zero) continue;
                    await cache.SetStringAsync(
                        $"booking-offer-lock:{offer.BookingId}",
                        offer.OfferId,
                        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl },
                        stoppingToken);

                    await hubContext.Clients
                        .Group(TrackingHub.NurseGroup(offer.NurseId))
                        .SendAsync("BookingOffer", offer, stoppingToken);
                    logger.LogInformation(
                        "Booking {BookingId} offer timed out; dispatched to next closest nurse {NurseId}",
                        offer.BookingId,
                        offer.NurseId);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Booking dispatch timeout processing failed");
            }
        }
    }

    private async Task SetUnavailableAsync(string nurseId, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync($"nurse-active-session:{nurseId}", cancellationToken);
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NurseProfileDbContext>();
        var profile = await database.NurseProfiles.SingleOrDefaultAsync(
            nurse => nurse.NurseId == nurseId,
            cancellationToken);
        if (profile is null) return;
        profile.IsAvailable = false;
        profile.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }
}
