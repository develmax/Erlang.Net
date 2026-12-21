namespace Erlang;

// Unboxed representation avoids a new AST wrapper allocation on an initial
// cursor that never publishes a continuation. Exactly one branch is present.
internal readonly struct EtsCompiledExecutable
{
    private readonly MatchSpecProgram? legacy;
    private readonly MatchSavedProgram? native;

    internal EtsCompiledExecutable(MatchSpecProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        legacy = program;
        native = null;
    }

    internal EtsCompiledExecutable(MatchSavedProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        legacy = null;
        native = program;
    }

    internal MatchSpecProgram? NodeDistReferenceProgram => legacy;

    internal void RequireOwner638(ProcessRuntime runtime)
    {
        if (native is not null)
        {
            if (legacy is not null || !native.OwnedBy634(runtime))
                throw new ArgumentException(EtsCompiledDispatchNames.Foreign, nameof(runtime));
        }
        else if (legacy is null)
        {
            throw new InvalidOperationException(EtsCompiledDispatchNames.Invalid);
        }
    }

    internal EtsCompiledDispatch Acquire638(ProcessContext context)
    {
        RequireOwner638(context.Runtime);

        // Nothing fallible is allocated after the real reader is acquired:
        // the returned scope is an unboxed value with this one reader owner.
        return native is null
            ? new EtsCompiledDispatch(legacy!, null)
            : new EtsCompiledDispatch(null, native.Acquire634());
    }
}
