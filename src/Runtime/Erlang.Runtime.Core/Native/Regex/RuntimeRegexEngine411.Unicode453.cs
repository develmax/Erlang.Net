namespace Erlang;

public sealed partial class RuntimeRegexEngine411
{
    private static ValueTask<Term> UnicodeTrap453(
        ProcessContext context,
        string function,
        params Term[] arguments
    )
    {
        if (context.Runtime.Modules.SourceOwner(ReNames.Module, function, arguments.Length) is not PreparedBeamImage)
            throw new NotSupportedException(ReNames.Unsupported);

        return context.Runtime.Modules.Call(
            context,
            ReNames.Module,
            function,
            arguments
        );
    }
}
