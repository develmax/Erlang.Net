using System.Collections.Frozen;

namespace Erlang;

public sealed partial class RuntimeRegexEngine411
{
    internal IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> CreateBodies()
    {
        var result = new Dictionary<(string Function, int Arity), ErlangFunction>();
        foreach (var signature in ReFacetNames.Signatures)
        {
            var binding = new ReNativeBinding(this, signature);
            result.Add(signature, binding.Body);
        }

        return result.ToFrozenDictionary();
    }

    internal async ValueTask<Term> Invoke(ProcessContext context, (string Function, int Arity) signature, IReadOnlyList<Term> arguments)
    {
        if (arguments.Count != signature.Arity) throw new ArgumentException(ReNames.Foreign);
        try
        {
            return signature switch
            {
                (ReFacetNames.Compile, 1) => await CompileAsync(context, arguments[0], Nil.Value).ConfigureAwait(false),
                (ReFacetNames.Compile, 2) => await CompileAsync(context, arguments[0], arguments[1]).ConfigureAwait(false),
                (ReFacetNames.Run, 2) => await RunAsync(
                    context,
                    arguments[0],
                    arguments[1],
                    Nil.Value
                ).ConfigureAwait(false),
                (ReFacetNames.Run, 3) => await RunAsync(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2]
                ).ConfigureAwait(false),
                (ReFacetNames.Version, 0) => Version(context),
                (ReExtendedNames.Inspect, 2) => Inspect413(context, arguments[0], arguments[1]),
                (ReExtendedNames.Import, 1) => await Import413Async(context, arguments[0]).ConfigureAwait(false),
                (ReExtendedNames.InternalRun, 4) => await InternalRun413Async(context, arguments).ConfigureAwait(false),
                _ => throw new ArgumentException(ReNames.Foreign)
            };
        }
        catch (ReBadOption)
        {
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                ReNames.Module,
                signature.Function,
                arguments,
                new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A(RuntimeExceptionNames.Module)] = Term.A(ReNames.Formatter),
                    [Term.A(ReNames.Cause)] = Term.A(ReNames.BadOption)
                })
            );
        }
        catch (ErlangException error)
        {
            throw context.CaptureNativeFailure(
                error,
                ReNames.Module,
                signature.Function,
                arguments
            );
        }
    }
}
