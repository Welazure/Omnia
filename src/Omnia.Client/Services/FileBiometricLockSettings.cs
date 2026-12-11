using System.IO;

namespace Omnia.Client.Services;

public sealed class FileBiometricLockSettings : IBiometricLockSettings
{
    private const string SettingsFileName = "vault-lock.dat";

    private readonly string directory;
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool? cachedEnabled;

    public FileBiometricLockSettings(string? directory = null)
    {
        this.directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Omnia");
    }

    private string SettingsPath => Path.Combine(directory, SettingsFileName);

    // The vault lock defaults off; the user opts in from Account.
    public async Task<bool> GetEnabledAsync(CancellationToken cancellationToken = default)
    {
        if (cachedEnabled is { } cached)
        {
            return cached;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            cachedEnabled ??= await ReadAsync(cancellationToken);
            return cachedEnabled.Value;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(directory);

            var temporaryPath = SettingsPath + ".tmp";
            await File.WriteAllTextAsync(temporaryPath, enabled ? "true" : "false", cancellationToken);
            File.Move(temporaryPath, SettingsPath, overwrite: true);

            cachedEnabled = enabled;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(SettingsPath))
        {
            return false;
        }

        var stored = await File.ReadAllTextAsync(SettingsPath, cancellationToken);
        return bool.TryParse(stored.Trim(), out var enabled) && enabled;
    }
}
