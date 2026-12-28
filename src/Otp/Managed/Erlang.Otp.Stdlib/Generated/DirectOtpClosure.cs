using System.Buffers.Binary;

namespace Erlang;

// Source callbacks retain their release identity and explicit guest arity.
// Arguments and copied environments become ordinary C# method parameters.
internal sealed record DirectOtpClosure(
    RuntimeFunctionEntries Owner,
    LocalFunctionIdentity Identity,
    ErlangFunction Body,
    int Arity
) : IRuntimeStoredFunctionRecipe
{
    internal static FunctionTerm Create(
        ProcessContext context,
        string module,
        string operation,
        string fingerprint,
        IReadOnlyList<Term> environment,
        ErlangFunction body,
        int index = 0,
        int arity = 1
    )
    {
        byte[] bytes = Convert.FromHexString(fingerprint);
        var identity = new LocalFunctionIdentity(
            Term.A(module),
            Term.A(operation),
            index,
            (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes)
                >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits)),
            new BitString(bytes)
        );
        var recipe = new DirectOtpClosure(
            context.Runtime.Functions,
            identity,
            body,
            arity
        );

        return recipe.Rebind(environment);
    }

    public FunctionTerm Rebind(IReadOnlyList<Term> environment)
    {
        var function = new FunctionTerm(
            Identity,
            Arity,
            environment,
            (execution, arguments) => Body((ProcessContext)execution, [.. arguments, .. environment])
        );
        Owner.RegisterStoredSource(function, this);

        return function;
    }
}
