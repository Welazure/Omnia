using System.Reflection;
using Avalonia;
using Avalonia.Threading;

namespace Omnia.E2E.Tests.Infrastructure;

/// <summary>
/// Avalonia's package reference assemblies strip <c>[PrivateApi]</c> members, so the unit-test
/// hooks used by Avalonia's own headless test frameworks are only reachable through reflection.
/// They are part of the runtime assemblies for the pinned 12.1.3 version.
/// </summary>
internal static class AvaloniaTestHooks
{
    private static readonly MethodInfo ResetBeforeUnitTests = Require(typeof(Dispatcher), "ResetBeforeUnitTests");
    private static readonly MethodInfo ResetForUnitTests = Require(typeof(Dispatcher), "ResetForUnitTests");
    private static readonly MethodInfo EnterScope = Require(typeof(AvaloniaLocator), "EnterScope");
    private static readonly MethodInfo ResetAppBuilder = Require(typeof(AppBuilder), "ResetSetupForUnitTests");

    public static void ResetDispatcherBeforeUnitTests() => ResetBeforeUnitTests.Invoke(null, null);

    public static void ResetAppBuilderSetup() => ResetAppBuilder.Invoke(null, null);

    public static void ResetDispatcherForUnitTests() => ResetForUnitTests.Invoke(null, null);

    public static IDisposable EnterLocatorScope() =>
        (IDisposable)EnterScope.Invoke(null, null)!;

    private static MethodInfo Require(Type type, string name) =>
        type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new MissingMethodException(
            $"{type.FullName}.{name} was not found. The Avalonia runtime version does not expose " +
            "the headless test hooks this suite relies on.");
}
