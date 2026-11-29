using Nurses.Api.Streaming.Validation;

namespace Nurses.Api.Streaming.Infrastructure;

public sealed class NurseLocationPersistenceWorker(
    INurseLocationPersistenceQueue queue,
    INurseLocationRepository repository,
    NurseLocationUpdateValidator validator,
    ILogger<NurseLocationPersistenceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var update in queue.ReadAllAsync(stoppingToken))
        {
            var validation = validator.Validate(update);
            if (!validation.IsValid)
            {
                logger.LogWarning(
                    "Dropped nurse location before PostgreSQL persistence: {ValidationError}",
                    validation.ErrorCode);
                continue;
            }

            try
            {
                await repository.UpsertLocationAsync(update, stoppingToken);
            }
            catch (Exception exception) when (
                (exception is Npgsql.NpgsqlException or TimeoutException) &&
                !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(
                    exception,
                    "PostgreSQL location persistence failed for nurse {NurseId}; the Redis location remains available until its TTL expires",
                    update.NurseId);
            }
        }
    }
}
