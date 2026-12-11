using System;
using Android.Content;
using Android.OS;
using Omnia.Client.Services;

namespace Omnia.Client.Android.Services;

/// <summary>
/// Device feedback for Android: a short vibration on copy and on an incoming remote clip.
/// Requires <c>android.permission.VIBRATE</c>; a device without a vibrator stays silent.
/// </summary>
public sealed class AndroidHapticFeedback : IHapticFeedback
{
    private const long PulseMilliseconds = 30;

    public void Pulse()
    {
        try
        {
            var context = global::Android.App.Application.Context;
#pragma warning disable CA1422 // VibratorService is the only pre-31 API; the branch below is guarded.
            var service = context.GetSystemService(Context.VibratorService);
#pragma warning restore CA1422
            if (service is not Vibrator vibrator || !vibrator.HasVibrator)
            {
                return;
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                vibrator.Vibrate(VibrationEffect.CreateOneShot(PulseMilliseconds, VibrationEffect.DefaultAmplitude)!);
            }
            else
            {
#pragma warning disable CA1422, CS0618 // VibrationEffect does not exist before API 26; the branch is guarded.
                vibrator.Vibrate(PulseMilliseconds);
#pragma warning restore CA1422, CS0618
            }
        }
        catch (Exception)
        {
            // Feedback is decorative: a denied permission or missing service must never break the action.
        }
    }
}
