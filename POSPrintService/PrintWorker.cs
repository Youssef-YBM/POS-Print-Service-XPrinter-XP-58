namespace POSPrintService;

public class PrintWorker : BackgroundService
{
    private readonly ILogger<PrintWorker> _logger;

    public PrintWorker(ILogger<PrintWorker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🖨️ POSPrintService starting at {Time}", DateTimeOffset.Now);
        _logger.LogInformation("📡 Listening on http://0.0.0.0:5000");

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
