namespace Erlang;

internal static class PrimFileEncodingNative
{
    internal static bool TryCapture(
        ModuleRegistry owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (module != PrimFileEncodingNames.ModuleName || arity != 1)
            return false;
        if (function is not (PrimFileEncodingNames.ToNative or PrimFileEncodingNames.FromNative
            or PrimFileEncodingNames.Normalize or PrimFileEncodingNames.Translatable))
            return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime.Modules, owner))
                throw new InvalidOperationException(PrimFileEncodingNames.Foreign);
            context.Cancellation.ThrowIfCancellationRequested();

            return new PrimFileEncodingWork(context).Run(function, arguments[0]);
        };

        return true;
    }
}
