using System;
using Microsoft.Extensions.DependencyInjection;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Services;

public static class ServiceCollectionExtensions
{
    private static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(2);

    public static IServiceCollection AddOmniaClient(
        this IServiceCollection services,
        Action<ApiOptions>? configure = null,
        ClipboardCapability capability = ClipboardCapability.Supported)
    {
        var options = new ApiOptions { BaseUrl = ResolveBaseUrl() };
        configure?.Invoke(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddLogging();
        services.AddSingleton<ITokenStore>(_ => new FileTokenStore());
        services.AddSingleton<SessionExpiryState>();
        services.AddSingleton<IDeviceIdStore>(_ => new FileDeviceIdStore());
        services.AddSingleton<IAutoSyncSettings>(_ => new FileAutoSyncSettings());
        services.AddSingleton<IClipCache>(_ => new FileClipCache());
        services.AddHttpClient<IApiClient, ApiClient>(client => client.BaseAddress = options.BaseUri);
        services.AddSingleton<IHubConnectionFactory, HubConnectionFactory>();
        services.AddSingleton<IRealtimeClient, RealtimeClient>();
        services.AddSingleton<IClipSyncService, ClipSyncService>();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<NotificationDelay>(_ => (duration, cancellationToken) => Task.Delay(duration, cancellationToken));
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<AvaloniaClipboardService>();
        services.AddSingleton<IClipboardService>(provider => provider.GetRequiredService<AvaloniaClipboardService>());
        services.AddSingleton(typeof(ClipboardCapability), capability);
        services.AddSingleton<ClipboardWriteGuard>();
        services.AddSingleton<IClipboardTickSource>(_ => new PeriodicClipboardTickSource(PeriodicClipboardTickSource.DefaultInterval));
        services.AddSingleton<IClipboardMonitor, PollingClipboardMonitor>();
        services.AddSingleton<ClipboardDebounceDelay>(_ => (duration, cancellationToken) => Task.Delay(duration, cancellationToken));
        services.AddSingleton<ClipboardSyncCoordinator>();
        services.AddSingleton<RemoteClipApplier>();
        services.AddSingleton<IRemoteClipNotifier>(provider => provider.GetRequiredService<RemoteClipApplier>());
        services.AddSingleton<IHapticFeedback, NoopHapticFeedback>();
        services.AddSingleton<ToastDelay>(_ => cancellationToken => Task.Delay(ToastDuration, cancellationToken));
        services.AddTransient<LoginViewModel>();
        services.AddSingleton<ClipboardViewModel>();
        services.AddSingleton<AccountViewModel>();
        services.AddSingleton<IPageFactory, PageFactory>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<INavigationService>(provider => provider.GetRequiredService<ShellViewModel>());

        return services;
    }

    private static string ResolveBaseUrl() =>
        Environment.GetEnvironmentVariable("OMNIA_API_BASE_URL") ?? ApiOptions.DefaultBaseUrl;
}
