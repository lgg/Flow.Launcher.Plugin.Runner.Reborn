using Xunit;

// Integration fixtures temporarily replace Runner's process-global host and
// configuration, icon storage/cache and environment variables. xUnit normally
// runs different test classes concurrently. Keep these tests deterministic;
// individual concurrency tests still create their own tasks and threads.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
