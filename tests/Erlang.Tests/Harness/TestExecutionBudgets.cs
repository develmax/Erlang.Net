namespace Erlang.Tests;

internal static class TestExecutionBudgets
{
    internal static TimeSpan For(string name) => name switch
    {
        DetsBackendChecks.ManagedTest or DetsBackendChecks.OriginalTest
            or DetsBackendChecks.ManagedSuiteTest or DetsBackendChecks.OriginalSuiteTest => TimeSpan.FromSeconds(600),
        // The 601 source cases compile a guest module before starting the
        // mailbox exchange. Keep the fixture's own receive and retirement deadlines.
        MailboxSnapshotTestNames.SourceCase or MailboxSnapshotTestNames.SelfCase
            or MailboxSnapshotTestNames.OverrideCase => MailboxSnapshotTestNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        // Cold native fixture/source compilation, the gated callback phase and
        // final physical drain need separate allowances. Phase watchdogs stay fixed.
        TimerCallbackNames.Cancel or TimerCallbackNames.Close => TimerCallbackNames.Deadline
            + TimerCallbackNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        UnicodeUtilUnalignedNames.Test => UnicodeUtilUnalignedNames.Deadline,
        // One original-image actor replays the complete filename contract.
        FilenameContractNames.OriginalCase => TimeSpan.FromSeconds(FilenameContractNames.DeadlineSeconds)
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.DeepPreparationAndCleanupSeconds),
        // A portable round trip and the Windows corpus each start a VM.
        // OsContract.Exercise retains the same deadline for every actor.
        LocalFileContractNames.OriginalCase => TimeSpan.FromSeconds(OsContractNames.DeadlineSeconds)
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.DeepPreparationAndCleanupSeconds),
        _ when name.StartsWith(UnicodeUtilBackendNames.Managed + "/", StringComparison.Ordinal)
            || name.StartsWith(UnicodeUtilBackendNames.Beam + "/", StringComparison.Ordinal) => UnicodeUtilBackendNames.CorpusDeadline,
        // The outer harness must allow the actor to enforce its own worker deadline.
        StringBackendNames.BeamJaroTest => StringBackendNames.BeamJaroDeadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.DeepPreparationAndCleanupSeconds),
        StringBackendNames.ManagedUnicodeTest => StringBackendNames.ManagedUnicodeDeadline,
        HaltSubprocessHostNames.Test => TimeSpan.FromSeconds(HaltSubprocessHostNames.OuterHostBudgetSeconds),
        BeamLifecycleHostNames.DeepTest or BeamLifecycleHostNames.AlternatingTest => BeamLifecycleHostNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.DeepPreparationAndCleanupSeconds),
        DebugDirtyOriginalNames.Test => TimeSpan.FromSeconds(DebugDirtyOriginalNames.OuterBudgetSeconds),
        HamtOriginalNames.Test => TimeSpan.FromSeconds(HamtOriginalNames.BudgetSeconds),
        KernelBootOriginalNames.Test => TimeSpan.FromSeconds(KernelBootOriginalNames.BudgetSeconds),
        ReUnicodeCancellationNames.Test => TimeSpan.FromSeconds(ReUnicodeCancellationNames.BudgetSeconds),
        NumericContractNames.Test => TimeSpan.FromSeconds(NumericContractNames.BudgetSeconds),
        _ when name.StartsWith(OrdsetsTermContractNames.TestPrefix, StringComparison.Ordinal) => OrdsetsTermContractNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        LibraryDependencyOriginalNames.FixedTest or LibraryDependencyOriginalNames.Os399Test => LibraryDependencyOriginalNames.Deadline
            + RuntimeNodeFoundationHostActorParameters.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        TupleContractNames.Test => BeamOrdsetsCoreHostNames.Deadline + BeamOrdsetsCoreHostNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        _ when name.StartsWith(OrdsetsCompatibilityNames.ManagedCase + "/", StringComparison.Ordinal)
            || name.StartsWith(OrdsetsCompatibilityNames.BeamCase + "/", StringComparison.Ordinal) => OrdsetsCompatibilityNames.Deadline
            + OrdsetsCompatibilityNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        BeamModuleEmissionChecks.TestName => TimeSpan.FromSeconds(TestExecutionBudgetNames.WholeModuleFixtureComparisonSeconds),
        _ => TimeSpan.FromSeconds(TestExecutionBudgetNames.DefaultSeconds)
    };
}
