using Dapper;
using Npgsql;
using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Infrastructure;

public interface INurseLocationRepository
{
    Task<IReadOnlyList<NearbyNurse>> FindNearbyAsync(
        ShiftRequest shift,
        int radiusMeters,
        CancellationToken cancellationToken);

    Task UpsertLocationAsync(NurseLocationUpdate update, CancellationToken cancellationToken);
}

public sealed class PostgresNurseLocationRepository(NpgsqlDataSource dataSource) : INurseLocationRepository
{
    private const string FindNearbySql = """
        WITH requested_point AS (
            SELECT ST_SetSRID(ST_MakePoint(@Longitude, @Latitude), 4326)::geography AS point
        )
        SELECT nurse.nurse_id AS NurseId,
               ST_Y(nurse.location::geometry) AS Latitude,
               ST_X(nurse.location::geometry) AS Longitude,
               ST_Distance(nurse.location, requested_point.point) AS DistanceMeters
        FROM nurse_locations AS nurse
        INNER JOIN nurse_profiles AS profile ON profile.nurse_id = nurse.nurse_id
        CROSS JOIN requested_point
        WHERE profile.is_available
          AND profile.verification_status = 1
          AND @RequiredSpecialty = ANY(nurse.required_specialties)
          AND ST_DWithin(nurse.location, requested_point.point, @RadiusMeters)
        ORDER BY ST_Distance(nurse.location, requested_point.point)
        LIMIT 1
        """;

    private const string UpsertLocationSql = """
        INSERT INTO nurse_locations (nurse_id, location, updated_at)
        VALUES (
            @NurseId,
            ST_SetSRID(ST_MakePoint(@Longitude, @Latitude), 4326)::geography,
            to_timestamp(@Timestamp / 1000.0)
        )
        ON CONFLICT (nurse_id) DO UPDATE
        SET location = EXCLUDED.location,
            updated_at = EXCLUDED.updated_at
        """;

    public async Task<IReadOnlyList<NearbyNurse>> FindNearbyAsync(
        ShiftRequest shift,
        int radiusMeters,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(
            FindNearbySql,
            new
            {
                Longitude = shift.Location.Longitude,
                Latitude = shift.Location.Latitude,
                shift.RequiredSpecialty,
                RadiusMeters = radiusMeters
            },
            cancellationToken: cancellationToken);

        var matches = await connection.QueryAsync<NearbyNurse>(command);
        return matches.AsList();
    }

    public async Task UpsertLocationAsync(NurseLocationUpdate update, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(
            UpsertLocationSql,
            new
            {
                update.NurseId,
                update.Latitude,
                update.Longitude,
                update.Timestamp
            },
            cancellationToken: cancellationToken);
        await connection.ExecuteAsync(command);
    }
}
