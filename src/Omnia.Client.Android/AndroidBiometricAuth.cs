using System;
using System.Threading;
using System.Threading.Tasks;
using AndroidX.Biometric;
using Java.Util.Concurrent;
using Omnia.Client.Services;

namespace Omnia.Client.Android;

public sealed class AndroidBiometricAuth : IBiometricAuth
{
    public Task<BiometricAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var context = global::Android.App.Application.Context;
        var result = BiometricManager.From(context)
            .CanAuthenticate(BiometricManager.Authenticators.BiometricWeak);

        return Task.FromResult(result switch
        {
            BiometricManager.BiometricSuccess => BiometricAvailability.Available,
            BiometricManager.BiometricErrorNoneEnrolled => BiometricAvailability.NotEnrolled,
            _ => BiometricAvailability.NotAvailable
        });
    }

    public Task<bool> AuthenticateAsync(string reason, CancellationToken cancellationToken = default)
    {
        var activity = MainActivity.Current;
        return activity is null
            ? Task.FromResult(false)
            : AuthenticateWithPromptAsync(activity, reason, cancellationToken);
    }

    private static async Task<bool> AuthenticateWithPromptAsync(
        MainActivity activity,
        string reason,
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = Executors.NewSingleThreadExecutor()!;

        try
        {
            var prompt = new BiometricPrompt(activity, executor, new PromptCallback(completion));
            var info = new BiometricPrompt.PromptInfo.Builder()
                .SetTitle("Unlock Omnia")
                .SetSubtitle(reason)
                .SetNegativeButtonText("Cancel")
                .Build();

            prompt.Authenticate(info);
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            executor.Shutdown();
        }
    }

    private sealed class PromptCallback(TaskCompletionSource<bool> completion) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result) =>
            completion.TrySetResult(true);

        public override void OnAuthenticationError(int errorCode, Java.Lang.ICharSequence errString) =>
            completion.TrySetResult(false);

        public override void OnAuthenticationFailed()
        {
        }
    }
}
