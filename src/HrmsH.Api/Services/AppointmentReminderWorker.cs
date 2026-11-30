using HrmsH.Application.Messaging;

namespace HrmsH.Api.Services;

/// <summary>
/// Background job: every few minutes queues reminders for tomorrow's appointments and delivers
/// pending messages. Disabled unless "Reminders:Enabled" is true.
/// </summary>
public sealed class AppointmentReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AppointmentReminderWorker> _logger;
    private readonly IConfiguration _configuration;

    public AppointmentReminderWorker(IServiceScopeFactory scopes, ILogger<AppointmentReminderWorker> logger, IConfiguration configuration)
    {
        _scopes = scopes;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_configuration.GetValue("Reminders:Enabled", false))
        {
            _logger.LogInformation("Appointment reminders are disabled (Reminders:Enabled = false).");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, _configuration.GetValue("Reminders:IntervalMinutes", 10)));
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<AppointmentReminderProcessor>();
                var result = await processor.RunAsync(stoppingToken);
                if (result.Queued + result.Sent + result.Failed + result.Skipped > 0)
                {
                    _logger.LogInformation(
                        "Reminders: queued {Queued}, sent {Sent}, failed {Failed}, skipped {Skipped}.",
                        result.Queued, result.Sent, result.Failed, result.Skipped);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Appointment reminder run failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
