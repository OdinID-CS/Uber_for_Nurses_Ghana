using System.Data;
using Dapper;
using Guaver.Core.Application.Abstractions;
using Npgsql;
using DomainNurseProfile = Guaver.Core.Domain.NurseProfile;
using DomainVerificationStatus = Guaver.Core.Domain.VerificationStatus;

namespace Nurses.Api.Persistence;

public sealed class PostgresNurseRepository(
    NpgsqlDataSource dataSource,
    ILogger<PostgresNurseRepository> logger) : INurseRepository
{
    private const string ProfileColumns = """
        nurse_id AS NurseId,
        full_name AS FullName,
        COALESCE(status::text, 'Pending') AS Status,
        is_available AS IsAvailable,
        ST_Y(last_known_location::geometry) AS Latitude,
        ST_X(last_known_location::geometry) AS Longitude,
        updated_at AS UpdatedAt
        """;

    private const string FindByIdSql = $"""
        SELECT {ProfileColumns}
        FROM public.nurse_profiles
        WHERE nurse_id = @NurseId
        """;

    private const string LockByIdSql = $"""
        SELECT {ProfileColumns}
        FROM public.nurse_profiles
        WHERE nurse_id = @NurseId
        FOR UPDATE
        """;

    private const string UpdateAvailabilitySql = $"""
        UPDATE public.nurse_profiles
        SET is_available = @IsAvailable,
            updated_at = clock_timestamp()
        WHERE nurse_id = @NurseId
          AND status = 'Approved'
        RETURNING {ProfileColumns}
        """;

    public async Task<DomainNurseProfile?> GetByIdAsync(
        string nurseId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<NurseProfileRow>(
            new CommandDefinition(
                FindByIdSql,
                new { NurseId = nurseId },
                cancellationToken: cancellationToken));

        return row is null ? null : ToDomainModel(row);
    }

    public async Task<AvailabilityUpdateResult> SetAvailabilityAsync(
        string nurseId,
        bool isAvailable,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        var currentRow = await connection.QuerySingleOrDefaultAsync<NurseProfileRow>(
            new CommandDefinition(
                LockByIdSql,
                new { NurseId = nurseId },
                transaction,
                cancellationToken: cancellationToken));

        if (currentRow is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AvailabilityUpdateResult(AvailabilityUpdateOutcome.NotFound, null);
        }

        var currentProfile = ToDomainModel(currentRow);
        if (currentProfile.Status != DomainVerificationStatus.Approved)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AvailabilityUpdateResult(
                AvailabilityUpdateOutcome.VerificationRequired,
                currentProfile);
        }

        var updatedRow = await connection.QuerySingleOrDefaultAsync<NurseProfileRow>(
            new CommandDefinition(
                UpdateAvailabilitySql,
                new
                {
                    NurseId = nurseId,
                    IsAvailable = isAvailable
                },
                transaction,
                cancellationToken: cancellationToken));

        if (updatedRow is null)
        {
            throw new InvalidOperationException(
                "The locked, approved nurse profile could not be updated.");
        }

        await transaction.CommitAsync(cancellationToken);
        return new AvailabilityUpdateResult(
            AvailabilityUpdateOutcome.Updated,
            ToDomainModel(updatedRow));
    }

    private DomainNurseProfile ToDomainModel(NurseProfileRow row)
    {
        var status = DomainVerificationStatus.Pending;
        if (!string.IsNullOrWhiteSpace(row.Status) &&
            Enum.TryParse(row.Status, ignoreCase: true, out DomainVerificationStatus parsedStatus) &&
            Enum.IsDefined(parsedStatus))
        {
            status = parsedStatus;
        }
        else if (!string.IsNullOrWhiteSpace(row.Status))
        {
            logger.LogWarning(
                "Nurse profile {NurseId} has an unrecognized verification status; treating it as Pending",
                row.NurseId);
        }

        return new DomainNurseProfile
        {
            NurseId = row.NurseId,
            FullName = row.FullName,
            Status = status,
            IsAvailable = row.IsAvailable,
            Latitude = row.Latitude,
            Longitude = row.Longitude,
            UpdatedAt = row.UpdatedAt
        };
    }

    private sealed class NurseProfileRow
    {
        public string NurseId { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public string? Status { get; set; }
        public bool IsAvailable { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
    }
}
