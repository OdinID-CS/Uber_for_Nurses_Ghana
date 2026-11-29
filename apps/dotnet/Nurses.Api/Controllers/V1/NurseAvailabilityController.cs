using System.Data;
using System.Security.Claims;
using Guaver.Core.Application.Abstractions;
using Guaver.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Nurses.Api.Streaming.Infrastructure;
using Nurses.Api;
using StackExchange.Redis;

namespace Guaver.Core.Controllers.V1;

public sealed record AvailabilityUpdateRequest(bool? IsAvailable);

[ApiController]
[Authorize(Policy = "Nurse")]
[Route("api/v1/nurses")]
public sealed class NurseAvailabilityController(
    INurseRepository nurseRepository,
    INurseAvailabilityCache availabilityCache,
    IConnectionMultiplexer redis,
    DispatchStore dispatchStore,
    ILogger<NurseAvailabilityController> logger) : ControllerBase
{
    private static readonly TimeSpan TrackingHashTtl = TimeSpan.FromHours(12);

    [HttpPost("{nurseId}/availability")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ToggleAvailability(
        [FromRoute] string nurseId,
        [FromBody] AvailabilityUpdateRequest? request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(nurseId) || nurseId.Length > 160)
        {
            return BadRequest(new
            {
                error = "INVALID_NURSE_ID",
                message = "A valid nurse identifier is required."
            });
        }

        if (request?.IsAvailable is null)
        {
            return BadRequest(new
            {
                error = "INVALID_AVAILABILITY_REQUEST",
                message = "The isAvailable field is required."
            });
        }

        var authenticatedNurseId = User.FindFirstValue("sub") ??
                                   User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(authenticatedNurseId) ||
            !string.Equals(authenticatedNurseId, nurseId, StringComparison.Ordinal))
        {
            return Forbid();
        }

        try
        {
            var profile = await nurseRepository.GetByIdAsync(nurseId, cancellationToken);
            if (profile is null)
            {
                return NotFound(new
                {
                    error = "NURSE_NOT_FOUND",
                    message = "The requested nurse profile was not found."
                });
            }

            if (profile.Status != VerificationStatus.Approved)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    error = "VERIFICATION_REQUIRED",
                    message = "Only nurses with an approved profile can change availability."
                });
            }

            var updateResult = await nurseRepository.SetAvailabilityAsync(
                nurseId,
                request.IsAvailable.Value,
                cancellationToken);

            if (updateResult.Outcome == AvailabilityUpdateOutcome.NotFound)
            {
                return NotFound(new
                {
                    error = "NURSE_NOT_FOUND",
                    message = "The requested nurse profile was not found."
                });
            }

            if (updateResult.Outcome == AvailabilityUpdateOutcome.VerificationRequired)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    error = "VERIFICATION_REQUIRED",
                    message = "Only nurses with an approved profile can change availability."
                });
            }

            var updatedProfile = updateResult.Profile
                ?? throw new InvalidOperationException(
                    "The nurse repository did not return the updated profile.");

            dispatchStore.UpdateAvailability(
                nurseId,
                new AvailabilityUpdate(
                    updatedProfile.IsAvailable ? "ONLINE_NOW" : "OFFLINE",
                    ["accra_metro", "cantonments"],
                    15,
                    ["home_wound_care", "post_discharge_support", "older_adult_support"],
                    updatedProfile.IsAvailable));

            await SynchronizeRedisAsync(updatedProfile, cancellationToken);
            if (updatedProfile.IsAvailable)
            {
                await availabilityCache.MarkAvailableAsync(nurseId, cancellationToken);
            }
            else
            {
                await availabilityCache.MarkUnavailableAsync(nurseId, cancellationToken);
            }

            return Ok(new
            {
                nurseId = updatedProfile.NurseId,
                status = updatedProfile.Status.ToString(),
                isAvailable = updatedProfile.IsAvailable,
                updatedAt = updatedProfile.UpdatedAt
            });
        }
        catch (Exception exception) when (exception is
            NpgsqlException or RedisException or DataException or TimeoutException or InvalidOperationException)
        {
            logger.LogError(
                exception,
                "Failed to update availability for nurse {NurseId}",
                nurseId);

            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Availability update failed",
                detail: "The availability change could not be completed.");
        }
    }

    private async Task SynchronizeRedisAsync(
        NurseProfile profile,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var database = redis.GetDatabase();
        var trackingKey = $"nurse:tracking:{profile.NurseId}";

        if (!profile.IsAvailable)
        {
            await database.KeyDeleteAsync(trackingKey);
            return;
        }

        var hashEntries = new List<HashEntry>
        {
            new("nurse_id", profile.NurseId),
            new("full_name", profile.FullName ?? string.Empty),
            new("status", profile.Status.ToString()),
            new("is_available", bool.TrueString.ToLowerInvariant()),
            new("latitude", profile.Latitude?.ToString(
                System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty),
            new("longitude", profile.Longitude?.ToString(
                System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty),
            new("updated_at", profile.UpdatedAt.ToString("O"))
        };

        await database.HashSetAsync(trackingKey, hashEntries.ToArray());
        var expirySet = await database.KeyExpireAsync(trackingKey, TrackingHashTtl);
        if (!expirySet)
        {
            throw new InvalidOperationException(
                "Redis did not apply the 12-hour tracking hash expiry.");
        }
    }
}
