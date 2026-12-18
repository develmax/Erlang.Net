namespace Erlang.Tests;

internal static class TestExecutionBudgets
{
    internal static TimeSpan For(string name) => name switch
    {
        DetsBackendChecks.ManagedTest or DetsBackendChecks.OriginalTest
            or DetsBackendChecks.ManagedSuiteTest or DetsBackendChecks.OriginalSuiteTest => TimeSpan.FromSeconds(600),
        // The 601 source cases compile a guest module before starting the
        // mailbox exchange. Keep the fixture's own receive and retirement deadlines.
        MailboxSnapshot601TestNames.SourceCase or MailboxSnapshot601TestNames.SelfCase
            or MailboxSnapshot601TestNames.OverrideCase => MailboxSnapshot601TestNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        // Cold native fixture/source compilation, the gated callback phase and
        // final physical drain need separate allowances. Phase watchdogs stay fixed.
        TimerCallback539Names.Cancel or TimerCallback539Names.Close => TimerCallback539Names.Deadline
            + TimerCallback539Names.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        UnicodeUtilUnalignedNames.Test => UnicodeUtilUnalignedNames.Deadline,
        _ when name.StartsWith(UnicodeUtilBackendNames.Managed + "/", StringComparison.Ordinal)
            || name.StartsWith(UnicodeUtilBackendNames.Beam + "/", StringComparison.Ordinal) => UnicodeUtilBackendNames.CorpusDeadline,
        StringBackendNames.ManagedUnicodeTest => StringBackendNames.ManagedUnicodeDeadline,
        HaltSubprocessHostNames.Test => TimeSpan.FromSeconds(HaltSubprocessHostNames.OuterHostBudgetSeconds),
        BeamLifecycleHostNames.DeepTest or BeamLifecycleHostNames.AlternatingTest => BeamLifecycleHostNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.DeepPreparationAndCleanupSeconds),
        DebugDirtyOriginal424Names.Test => TimeSpan.FromSeconds(DebugDirtyOriginal424Names.OuterBudgetSeconds),
        HamtOriginal430Names.Test => TimeSpan.FromSeconds(HamtOriginal430Names.BudgetSeconds),
        KernelBootOriginal453Names.Test => TimeSpan.FromSeconds(KernelBootOriginal453Names.BudgetSeconds),
        ReUnicodeCancellation453Names.Test => TimeSpan.FromSeconds(ReUnicodeCancellation453Names.BudgetSeconds),
        NumericContract487Names.Test => TimeSpan.FromSeconds(NumericContract487Names.BudgetSeconds),
        _ when name.StartsWith(OrdsetsTermContractNames.TestPrefix, StringComparison.Ordinal) => OrdsetsTermContractNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        LibraryDependencyOriginalNames.FixedTest or LibraryDependencyOriginalNames.Os399Test => LibraryDependencyOriginalNames.Deadline
            + RuntimeNodeFoundationHostActorParameters.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        TupleContract488Names.Test => BeamOrdsetsCoreHostNames.Deadline + BeamOrdsetsCoreHostNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        _ when name.StartsWith(OrdsetsCompatibilityNames.ManagedCase + "/", StringComparison.Ordinal)
            || name.StartsWith(OrdsetsCompatibilityNames.BeamCase + "/", StringComparison.Ordinal) => OrdsetsCompatibilityNames.Deadline
            + OrdsetsCompatibilityNames.Deadline
            + TimeSpan.FromSeconds(TestExecutionBudgetNames.FullComparisonPreparationSeconds500),
        BeamModuleEmissionChecks.TestName => TimeSpan.FromSeconds(TestExecutionBudgetNames.WholeModuleFixtureComparisonSeconds),
        _ => TimeSpan.FromSeconds(TestExecutionBudgetNames.DefaultSeconds)
    };
}
