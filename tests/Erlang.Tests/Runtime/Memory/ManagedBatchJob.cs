namespace Erlang.Tests;

internal sealed record ManagedBatchJob(
    string Job,
    string Module,
    bool Paired335,
    ManagedBatchImage[] FixtureImages,
    string[] LibraryModules,
    ManagedBatchRequirement[] RuntimeRequirements,
    bool RequiresOriginalKernelBoot,
    ManagedBatchImage? WorkerImage,
    string OriginalWorkerBaseline,
    string[]? SourceSubjects = null,
    string[]? LibraryOnLoadOrder = null
);
