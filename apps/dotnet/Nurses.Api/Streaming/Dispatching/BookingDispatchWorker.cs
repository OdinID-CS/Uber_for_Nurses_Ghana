using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Text.Json;
using Nurses.Api.Persistence;
using Nurses.Api.Streaming;
using Nurses.Api.Streaming.Contracts;
using Nurses.Api.Streaming.Infrastructure;

namespace Nurses.Api.Streaming.Dispatching;

public sealed class BookingDispatchWorker(
    DispatchStore store,
    INurseLocationRepository locationRepository,
    IHubContext<TrackingHub> hubContext,
    INurseAvailabilityCache availabilityCache,
    IBookingOfferLock offerLock,
    IServiceScopeFactory scopeFactory,
    ILogger<BookingDispatchWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastUnmatchedAttempt = new();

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
                    await offerLock.ReleaseAsync(transition.BookingId, transition.ExpiredOfferId);
                    await SetUnavailableAsync(transition.ExpiredNurseId, stoppingToken);
                    await hubContext.Clients
                        .Group(TrackingHub.NurseGroup(transition.ExpiredNurseId))
                        .SendAsync("AvailabilityRevoked", "OFFER_TIMEOUT", stoppingToken);
                    var booking = store.GetBooking(transition.BookingId);
                    var shift = new ShiftRequest(
                        booking.Id,
                        new GeoCoordinate(booking.Location.Latitude, booking.Location.Longitude),
                        store.GetRequiredSpecialty(booking.ServiceId));
                    var closest = await locationRepository.FindNearbyAsync(shift, 15_000, stoppingToken);
                    if (closest.Count == 0)
                    {
                        store.CloseOpenOffer(booking.Id);
                        continue;
                    }
                    var nextRound = store.CreateFirstOfferForNurse(
                        booking.Id,
                        closest[0].NurseId,
                        closest[0].DistanceMeters);
                    var offer = nextRound.Offers.SingleOrDefault();
                    if (offer is null) continue;

                    var ttl = offer.ExpiresAt - DateTimeOffset.UtcNow;
                    if (ttl <= TimeSpan.Zero ||
                        !await offerLock.TryAcquireAsync(offer.BookingId, offer.OfferId, ttl)) continue;

                    await hubContext.Clients
                        .Group(TrackingHub.NurseGroup(offer.NurseId))
                        .SendAsync("BookingOffer", JsonSerializer.Serialize(offer, new JsonSerializerOptions(JsonSerializerDefaults.Web)), stoppingToken);
                    logger.LogInformation(
                        "Booking {BookingId} offer timed out; dispatched to next closest nurse {NurseId}",
                        offer.BookingId,
                        offer.NurseId);
                }

                await DispatchUnmatchedBookingsAsync(stoppingToken);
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

    private async Task DispatchUnmatchedBookingsAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var booking in store.GetUnmatchedBookings())
        {
            if (booking.CreatedAt > now.AddSeconds(-5)) continue;
            if (_lastUnmatchedAttempt.TryGetValue(booking.Id, out var lastAttempt) &&
                now - lastAttempt < TimeSpan.FromSeconds(10)) continue;
            _lastUnmatchedAttempt[booking.Id] = now;

            var shift = new ShiftRequest(
                booking.Id,
                new GeoCoordinate(booking.Location.Latitude, booking.Location.Longitude),
                store.GetRequiredSpecialty(booking.ServiceId));
            var closest = await locationRepository.FindNearbyAsync(shift, 15_000, cancellationToken);
            if (closest.Count == 0) continue;

            var round = store.CreateFirstOfferForNurse(booking.Id, closest[0].NurseId, closest[0].DistanceMeters);
            var offer = round.Offers.SingleOrDefault();
            if (offer is null) continue;
            var ttl = offer.ExpiresAt - DateTimeOffset.UtcNow;
            if (ttl <= TimeSpan.Zero) continue;
            if (!await offerLock.TryAcquireAsync(offer.BookingId, offer.OfferId, ttl)) continue;
            await hubContext.Clients
                .Group(TrackingHub.NurseGroup(offer.NurseId))
                .SendAsync("BookingOffer", JsonSerializer.Serialize(offer, new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken);
            logger.LogInformation("Dispatched unmatched booking {BookingId} to closest nurse {NurseId}", booking.Id, offer.NurseId);
        }
    }

    private async Task SetUnavailableAsync(string nurseId, CancellationToken cancellationToken)
    {
        await availabilityCache.MarkUnavailableAsync(nurseId, cancellationToken);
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
