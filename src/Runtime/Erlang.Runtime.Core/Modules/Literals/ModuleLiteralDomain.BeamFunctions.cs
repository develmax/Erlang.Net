namespace Erlang;

internal sealed partial class ModuleLiteralDomain
{
    private Dictionary<int, FunctionTerm>? beamFunctions;

    // OTP 29.2.1 generators.tab MakeLiteralFun allocates one immutable
    // placeholder per referenced empty environment lambda table index.
    private void BuildBeamFunctions(BeamLinkedCode code, ProcessTermConstruction construction)
    {
        foreach (var instruction in code.Instructions)
        {
            if (instruction.Definition.Name != BeamLambdaNames.Create
                || instruction.Operands.Count != BeamLambdaNames.EnvironmentPrefixOperands) continue;
            int index = checked((int)instruction.Operands[0].Value);
            if (beamFunctions?.ContainsKey(index) == true) continue;
            FunctionTerm function = BeamClosureFactory.PrepareLiteral(code, index);
            heap.AdoptBeamFunction(this, function, construction);
            roots.RetainLocalGraph507(function);
            (beamFunctions ??= new()).Add(index, function);
        }
    }

    internal void BindBeamFunctions(PreparedBeamImage owner)
    {
        if (beamFunctions is not { } functions) return;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(!codeOwnerOpen || retiring, this);
            if (!ReferenceEquals(owner.Owner, registry) || !ReferenceEquals(owner.LiteralDomain800, this)
                || !ReferenceEquals(owner.ExecutionIdentity.Image, image) || !sealed800)
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            foreach (var (index, function) in functions)
                BeamClosureFactory.BindLiteral(function, owner, index);
        }
        runtime.MarkPreparedLiterals425(functions.Values.Cast<Term>().ToArray());
    }

    internal FunctionTerm? ReadBeamLiteral(PreparedBeamImage owner, int index)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retiring, this);
            if (!ReferenceEquals(image, owner.ExecutionIdentity.Image) || !ReferenceEquals(owner.Owner, registry)
                || !ReferenceEquals(owner.LiteralDomain800, this) || !sealed800)
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);

            return beamFunctions?.GetValueOrDefault(index);
        }
    }

    private void ReleaseBeamFunctions()
    {
        lock (gate)
        {
            if (beamFunctions is not { } functions) return;
            foreach (var function in functions.Values)
                BeamClosureFactory.RetireLiteral(function);
            beamFunctions = null;
            image = null;
        }
    }
}
