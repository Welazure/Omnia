using Xunit;

// Avalonia's headless platform, the App statics used as test seams, and the shared API process are
// all process-wide; run the E2E collection serially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
