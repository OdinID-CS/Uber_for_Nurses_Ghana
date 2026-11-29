using Microsoft.AspNetCore.SignalR;
using Nurses.Api.Streaming.Contracts;
using Nurses.Api.Streaming.Infrastructure;

namespace Nurses.Api.Streaming.Dispatching;

public sealed class ShiftMatchProcessor(
    INurseLocationRepository repository,
    IHubContext<TrackingHub> hubContext)
{
    public async Task ProcessAsync(ShiftDispatchCommand command, CancellationToken cancellationToken)
    {
        var nurses = await repository.FindNearbyAsync(
            command.Shift,
            command.RadiusMeters,
            cancellationToken);

        var notifications = nurses.Select(nurse =>
            hubContext.Clients
                .Group(TrackingHub.NurseGroup(nurse.NurseId))
                .SendAsync(
                    "ShiftAvailable",
                    new ShiftMatch(
                        command.Shift.ShiftId,
                        nurse.NurseId,
                        nurse.DistanceMeters,
                        command.Shift.RequiredSpecialty),
                    cancellationToken));

        await Task.WhenAll(notifications);
    }
}
