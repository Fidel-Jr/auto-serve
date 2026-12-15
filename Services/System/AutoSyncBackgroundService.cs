using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Networking;

namespace AutoServe.Services.System;

public sealed class AutoSyncBackgroundService : IDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private bool _started;

    public AutoSyncBackgroundService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
    }

    private async void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (e.NetworkAccess != NetworkAccess.Internet)
        {
            return;
        }

        await TriggerSyncAsync();
    }

    public async Task TriggerSyncAsync(CancellationToken cancellationToken = default)
    {
        if (!await _syncLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            using var scope = _scopeFactory.CreateScope();
            var syncService = scope.ServiceProvider.GetRequiredService<ISyncBackupService>();
            await syncService.TryAutoSyncAsync(cancellationToken);
        }
        catch
        {
            // Background auto-sync failures are logged in SyncLogs when reachable.
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public void Dispose()
    {
        if (_started)
        {
            Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
            _started = false;
        }

        _syncLock.Dispose();
    }
}
