using System.Diagnostics;

namespace Journey.Api.Hosting;

/// <summary>Stops the API when the desktop shell that launched it is gone (crash, force quit).</summary>
public sealed class ParentProcessWatchdog(
    SidecarOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<ParentProcessWatchdog> logger) : BackgroundService
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.ParentPid is not { } pid)
        {
            return;
        }

        var startTime = TryGetStartTime(pid);
        if (startTime is null)
        {
            logger.LogWarning("Parent process {Pid} not found at startup; shutting down.", pid);
            lifetime.StopApplication();
            return;
        }

        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                // Compare start times so a recycled PID doesn't keep us alive.
                if (TryGetStartTime(pid) != startTime)
                {
                    logger.LogInformation("Parent process {Pid} exited; shutting down.", pid);
                    lifetime.StopApplication();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }

    internal static DateTime? TryGetStartTime(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited ? null : process.StartTime;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
