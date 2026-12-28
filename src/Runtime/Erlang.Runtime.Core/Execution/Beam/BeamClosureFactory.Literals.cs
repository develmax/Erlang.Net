namespace Erlang;

internal static partial class BeamClosureFactory
{
    private static LocalFunctionIdentity Identity(BeamLinkedCode code, int tableIndex)
    {
        BeamLambdaEntry lambda = code.Lambdas[tableIndex];

        return new LocalFunctionIdentity(
            Term.A(code.Structure.Atoms[1]!),
            Term.A(code.Structure.Atoms[lambda.FunctionAtomIndex]!),
            lambda.StoredIndex,
            lambda.OldUniqueness,
            BeamChecksumReader.Read(code),
            tableIndex
        );
    }

    // Assemble the real header and entry before sealing the arena. At this
    // point the detached structure still contains the loader's source graph.
    // Capture only the callable itself, never this temporary code object.
    internal static FunctionTerm PrepareLiteral(BeamLinkedCode code, int tableIndex)
    {
        BeamLambdaEntry lambda = code.Lambdas[tableIndex];
        if (lambda.FreeVariables != 0 || lambda.TotalArity is < 0 or > byte.MaxValue)
            throw new InvalidDataException(BeamLambdaDiagnostics.Creation);
        FunctionTerm? function = null;
        function = new FunctionTerm(
            Identity(code, tableIndex),
            lambda.TotalArity,
            Array.Empty<Term>(),
            (context, arguments) => InvokeLiteral(function!, context, arguments)
        );
        function.MarkRuntimeLocalTransferDescriptor();

        return function;
    }

    internal static void BindLiteral(FunctionTerm function, PreparedBeamImage image, int tableIndex)
    {
        BeamLambdaEntry lambda = image.Code.Lambdas[tableIndex];
        if (lambda.FreeVariables != 0 || function.Environment.Count != 0 || function.Arity != lambda.TotalArity
            || function.LocalIdentity is not { } identity || identity != Identity(image.Code, tableIndex))
            throw new InvalidDataException(BeamLambdaDiagnostics.Creation);
        bindings.Add(function, new(
            image.Code,
            tableIndex,
            image.ExecutionIdentity,
            identity
        ));
    }

    internal static void RetireLiteral(FunctionTerm function) => bindings.Remove(function);

    private static ValueTask<Term> InvokeLiteral(FunctionTerm function, ITermExecutionContext context, IReadOnlyList<Term> arguments)
    {
        if (context is not ProcessContext process || !TryCaptureTransferBinding506(process.Runtime, function, out var binding)
            || binding is null || binding.Execution.Owner is not PreparedBeamImage owner
            || !ReferenceEquals(owner.ExecutionIdentity, binding.Execution)
            || !ReferenceEquals(owner.Code, binding.Code))
            throw new InvalidOperationException(HeapFunctionLayout.Invalid);
        var code = binding.Code;
        int label = code.Lambdas[binding.TableIndex].Label;

        return InvokeBoundFunction647(
            process,
            code,
            code.Functions.Single(candidate => candidate.EntryLabel == label),
            Array.Empty<Term>(),
            binding.Execution,
            binding.Identity,
            function,
            arguments,
            null
        );
    }

    internal static FunctionTerm CreateInRegister(
        BeamLinkedCode code,
        int tableIndex,
        IReadOnlyList<Term> environment,
        BeamExecutionIdentity execution,
        ProcessContext context
    )
    {
        if (environment.Count == 0 && context.OwnedExecutionEnabled683 && RuntimeActorExecutionTurn.IsOwnedBy(context)
            && context.CurrentOwned506 is { CanBorrow507: true } && execution.Owner is PreparedBeamImage image
            && ReferenceEquals(image.Owner, context.Runtime.Modules) && ReferenceEquals(image.ExecutionIdentity, execution)
            && ReferenceEquals(image.Code, code) && image.LiteralDomain800 is { } domain
            && domain.ReadBeamLiteral(image, tableIndex) is { } literal)
        {
            // Reading the previous legacy indices may mutate the registry.
            // Do this only during execution, never on speculative preparation.
            var identity = literal.LocalIdentity!;
            var first = context.Runtime.Functions.GetCanonicalIdentityForHash(identity, literal.Arity);
            if (identity.OldIndex == first.OldIndex && identity.OldUnique == first.OldUnique)
                return literal;
        }

        return Create(
            code,
            tableIndex,
            environment,
            execution,
            entries: context.Runtime.Functions
        );
    }
}
