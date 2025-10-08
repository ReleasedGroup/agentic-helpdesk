using Helpdesk.Server.Data;
using Microsoft.Extensions.Options;

namespace Helpdesk.Server.AI;

public sealed class AiTriageWorker(
    IServiceProvider services,
    IOptionsMonitor<AiTriageOptions> options,
    ILogger<AiTriageWorker> logger) : BackgroundService
{
    private readonly IServiceProvider _services = services;
    private readonly IOptionsMonitor<AiTriageOptions> _options = options;
    private readonly ILogger<AiTriageWorker> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("AI triage worker starting");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var cfg = _options.CurrentValue;
                if (cfg.Enabled)
                {
                    using var scope = _services.CreateScope();
                    var triage = scope.ServiceProvider.GetRequiredService<IAiTriageService>();
                    var processed = await triage.ProcessAsync(Math.Max(1, cfg.MaxTicketsPerRun), stoppingToken);
                    if (processed > 0)
                    {
                        _logger.LogInformation("AI triage processed {Count} ticket(s)", processed);
                    }
                }
                await Task.Delay(cfg.Interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AI triage worker iteration failed");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        _logger.LogInformation("AI triage worker stopping");
    }
}

