namespace Erlang.Tests;

internal sealed record OriginalAtomicsAdmission(
    string StockExecutionProfile,
    string InitialPreloadedOwnersPath,
    string StockLoadReceiptsPath,
    string StockNativeWitnessPath,
    OriginalReferenceAdmission Worker,
    OriginalAtomicsStock[] Stock,
    string WorkerOwnersPath,
    string StockOwnersBeforePath,
    string StockOwnersAfterPath,
    OriginalAtomicsEvidence[] Evidence
);
