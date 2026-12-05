using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Nurses.Api.Streaming.Contracts;
using Nurses.Api.Streaming.Dispatching;
using Nurses.Api.Streaming.Infrastructure;
using Nurses.Api.Streaming.Validation;

namespace Nurses.Api.Streaming;

[Authorize]
public sealed class TrackingHub(
    NurseLocationUpdateValidator locationValidator,
    INurseLocationCache locationCache,
    INurseLocationPersistenceQueue persistenceQueue,
    IActiveConnectionRegistry connectionRegistry,
    INurseAvailabilityCache availabilityCache) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var subject = GetSubject();
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new HubException("An authenticated subject is required.");
        }

        await connectionRegistry.RegisterAsync(
            Context.ConnectionId,
            subject,
            Context.ConnectionAborted);

        if (IsNurse())
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                NurseGroup(subject),
                Context.ConnectionAborted);
        }
        else if (IsDispatcher())
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "dispatchers", Context.ConnectionAborted);
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            await connectionRegistry.RemoveAsync(Context.ConnectionId, CancellationToken.None);
        }
        finally
        {
            await base.OnDisconnectedAsync(exception);
        }
    }

    public async Task Heartbeat()
    {
        await connectionRegistry.RefreshAsync(Context.ConnectionId, Context.ConnectionAborted);
        if (IsNurse())
        {
            await availabilityCache.RefreshAsync(GetSubject(), Context.ConnectionAborted);
        }
    }

    public async Task UpdateLocation(byte[] payload)
    {
        if (payload is null ||
            !NurseLocationFrameCodec.TryDeserialize(payload, out var update) ||
            update is null)
        {
            throw new HubException("INVALID_LOCATION_PAYLOAD");
        }

        var validation = locationValidator.Validate(update);
        if (!validation.IsValid)
        {
            throw new HubException($"Location rejected: {validation.ErrorCode}.");
        }

        if (!IsNurse() || !string.Equals(GetSubject(), update.NurseId, StringComparison.Ordinal))
        {
            throw new HubException("The authenticated nurse can only update their own location.");
        }

        await connectionRegistry.RefreshAsync(Context.ConnectionId, Context.ConnectionAborted);
        await locationCache.StoreAsync(update, Context.ConnectionAborted);
        await persistenceQueue.EnqueueAsync(update, Context.ConnectionAborted);
        var frame = NurseLocationFrameCodec.Serialize(update);
        await Clients.Group(NurseGroup(update.NurseId))
            .SendAsync("ReceiveLocationUpdate", frame, Context.ConnectionAborted);
        await Clients.Group(TrackingGroup(update.NurseId))
            .SendAsync("ReceiveLocationUpdate", frame, Context.ConnectionAborted);
    }

    public async Task TrackNurse(string nurseId)
    {
        if (!IsDispatcher() || string.IsNullOrWhiteSpace(nurseId) || nurseId.Length > 128)
        {
            throw new HubException("Dispatcher access is required to track a nurse.");
        }

        await connectionRegistry.RefreshAsync(Context.ConnectionId, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            TrackingGroup(nurseId),
            Context.ConnectionAborted);
    }

    public Task StopTrackingNurse(string nurseId)
    {
        if (!IsDispatcher() || string.IsNullOrWhiteSpace(nurseId) || nurseId.Length > 128)
        {
            throw new HubException("Dispatcher access is required to stop tracking a nurse.");
        }

        return Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            TrackingGroup(nurseId),
            Context.ConnectionAborted);
    }

    internal static string NurseGroup(string nurseId) => $"nurse:{nurseId}";
    private static string TrackingGroup(string nurseId) => $"tracking:{nurseId}";

    private bool IsNurse() => Context.User?.IsInRole("Nurse") == true;
    private bool IsDispatcher() =>
        Context.User?.IsInRole("Dispatcher") == true ||
        Context.User?.IsInRole("Operations") == true;

    private string GetSubject() =>
        Context.User?.FindFirst("sub")?.Value ??
        Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
        string.Empty;
}
