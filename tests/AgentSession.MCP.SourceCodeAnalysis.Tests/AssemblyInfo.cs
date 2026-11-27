using Xunit;

// Disable parallelization: each test builds a Roslyn AdhocWorkspace with full metadata
// references, which is memory-heavy; running them in parallel can exhaust memory/handles.
[assembly: CollectionBehavior(DisableTestParallelization = true)]