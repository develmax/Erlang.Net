namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal ModuleLiteralDomain? LiteralDomain800 { get; private set; }

    internal static ProcessTermHeap CreateModuleLiteral800(ProcessRuntime runtime, ModuleLiteralDomain domain)
        => new(runtime) { LiteralDomain800 = domain };

    internal HashSet<ProcessTermSequence> CaptureModuleLiteralBlocks800(ModuleLiteralDomain domain)
    {
        if (!Monitor.IsEntered(Gate) || !ReferenceEquals(domain, LiteralDomain800) || domain.IsSealed800)
            throw new InvalidOperationException(ModuleLiteralNames.Invalid);

        return new(blocks.Values, ReferenceEqualityComparer.Instance);
    }

    internal Term AdoptModuleLiteral800(
        Term source,
        ProcessTermConstruction construction,
        PreparedMapGraph maps,
        PreparedMapGraphUse admitted,
        Dictionary<Term, Term> copies
    )
    {
        if (!Monitor.IsEntered(Gate) || LiteralDomain800 is not { IsSealed800: false })
            throw new InvalidOperationException(ModuleLiteralNames.Invalid);

        return AdoptGuestCore800(
            source,
            construction,
            maps,
            admitted,
            copies
        );
    }
}
