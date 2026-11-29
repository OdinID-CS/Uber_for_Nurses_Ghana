namespace Nurses.Api.Streaming.Dispatching;

public sealed class ShiftDispatchWorker(
    IShiftDispatchQueue queue,
    ShiftMatchProcessor processor,
    ILogger<ShiftDispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var command in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await processor.ProcessAsync(command, stoppingToken);
            }
            catch (Exception exception) when (
                (exception is Npgsql.NpgsqlException or TimeoutException) &&
                !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(
                    exception,
                    "Shift dispatch query failed for shift {ShiftId}",
                    command.Shift.ShiftId);
            }
        }
    }
}
