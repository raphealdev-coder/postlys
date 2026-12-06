namespace MailFlows.Services;

/// <summary>Processes per-contact send-time-optimized campaigns: every minute it sends any queued ScheduledSend
/// rows whose best-hour time has arrived.</summary>
public class SendTimeScanner : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<SendTimeScanner> _log;
    public SendTimeScanner(IServiceProvider sp, ILogger<SendTimeScanner> log) { _sp = sp; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<ICampaignSender>();
                await sender.ProcessDueScheduledSendsAsync(ct);
            }
            catch (Exception ex) { _log.LogError(ex, "SendTimeScanner tick failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(60), ct); } catch { }
        }
    }
}
