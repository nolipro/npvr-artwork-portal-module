using Microsoft.Extensions.Hosting;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Background loop hosted by NextPVR's ASP.NET Core process. It checks every 15 seconds so
/// daily TVTV.ca and Gracenote downloads start even when no portal or Settings page is open,
/// and associates eligible active NextPVR channels with the downloaded guides.
/// </summary>
public sealed class TvtvAutoUpdateService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
    private readonly PortalRuntime _runtime;

    public TvtvAutoUpdateService(PortalRuntime runtime)
    {
        _runtime = runtime;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var options = _runtime.Epg.Get(EpgSettings.TvtvSource);
                _runtime.Tvtv.EnsureFresh(options);
                _runtime.Tvtv.RunScheduledIfDue(options, DateTimeOffset.UtcNow);
            }
            catch (Exception e)
            {
                PortalLog.Warn("[tvtv] auto-update scheduler: " + e.Message);
            }
            try
            {
                var options = _runtime.Epg.Get(EpgSettings.GracenoteSource);
                _runtime.Gracenote.RunScheduledIfDue(options, DateTimeOffset.UtcNow);
            }
            catch (Exception e)
            {
                PortalLog.Warn("[gracenote] auto-update scheduler: " + e.Message);
            }
            try
            {
                var options = _runtime.Epg.Get(EpgSettings.LocalSource);
                if (!_runtime.Config.ReadOnly)
                    _runtime.LocalXmltv.RunScheduledIfDue(options, DateTimeOffset.UtcNow);
            }
            catch (Exception)
            {
                PortalLog.Warn("[local-xmltv] scheduler failure (details withheld)");
            }
            try
            {
                _runtime.EpgAutoMapper.RunIfDue(_runtime.Epg, DateTimeOffset.UtcNow);
            }
            catch (Exception e)
            {
                PortalLog.Warn("[epg-mapping] automatic channel association: " + e.Message);
            }
            try
            {
                await Task.Delay(PollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
