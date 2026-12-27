namespace Erlang;

public sealed partial class ProcessRuntime
{
    private ManagedOnlyViolationException? firstManagedOnlyViolation;

    /// <summary>The immutable validation policy of this VM.</summary>
    public bool ManagedOnly { get; }

    /// <summary>Retain the first failed attempt even when a callback catches the exception.</summary>
    public ManagedOnlyViolationException? FirstManagedOnlyViolation => Volatile.Read(ref firstManagedOnlyViolation);

    /// <summary>Call after joining the workload to detect swallowed or asynchronous violations.</summary>
    public void AssertManagedOnly()
    {
        if (!ManagedOnly)
            throw new InvalidOperationException(ManagedOnlyDiagnostics.NotEnabled);
        if (FirstManagedOnlyViolation is { } violation)
            throw new InvalidOperationException(violation.Message, violation);
    }

    internal void RequireMixedExecution(
        string operation,
        string? module = null,
        string? function = null,
        int? arity = null
    )
    {
        if (!ManagedOnly)
            return;

        var violation = new ManagedOnlyViolationException(
            operation,
            module,
            function,
            arity
        );
        Interlocked.CompareExchange(ref firstManagedOnlyViolation, violation, null);
        throw violation;
    }
}
