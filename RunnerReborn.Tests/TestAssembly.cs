using Xunit;

// Integration fixtures temporarily replace Runner's process-global host and
// configuration, icon storage/cache and environment variables. xUnit normally
// runs different test classes concurrently. Keep these tests deterministic;
// individual concurrency tests still create their own tasks and threads.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

#if !HELPER_TESTS
// A WPF Application is a once-per-AppDomain singleton. Its shutdown leaves
// framework-global state behind; run its real lifetime fixture after all
// other collections, never alongside the ordinary isolated STA fixtures.
[assembly: TestCollectionOrderer("RunnerReborn.Tests.LastWpfApplicationCollectionOrderer",
    "Flow.Launcher.Plugin.Runner.Reborn.Tests")]
#endif
