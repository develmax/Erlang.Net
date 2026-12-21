using System.Numerics;

namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal void RequireHamtInput430(Term source)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed || IsHaltRequested, this);
            RequireExternalTermDomain(source);
        }
    }

    internal Term ReadHamtTermType430(Term source)
    {
        if (source is MapTerm { FlatKeys426: null } map)
        {
            using var owned = AcquireHamtIndex429(map);

            return Term.A(HamtTermTypeNames.Head);
        }
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed || IsHaltRequested, this);
            var local = LocalIdentity.Snapshot;

            bool LocalPort(PortTerm value) => value.LocalIdentity is { } owner
                ? ReferenceEquals(owner, LocalIdentity) : value.WireIdentity == local;
            string type = source switch
            {
                Cons => HamtTermTypeNames.List,
                TupleTerm => HamtTermTypeNames.Tuple,
                HamtBitmapTerm => HamtTermTypeNames.Node,
                MapTerm mapValue => mapValue.FlatKeys426 is null ? HamtTermTypeNames.Head : HamtTermTypeNames.Flat,
                FunctionTerm function => function.ExternalIdentity is null ? HamtTermTypeNames.Fun : HamtTermTypeNames.Export,
                BitString binary => binary.HasSubBitsStorage430 ? HamtTermTypeNames.SubBits : HamtTermTypeNames.HeapBits,
                Integer integer => integer.Value >= -(BigInteger.One << HamtTermTypeNames.SmallBits)
                    && integer.Value < (BigInteger.One << HamtTermTypeNames.SmallBits)
                    ? HamtTermTypeNames.Small : HamtTermTypeNames.Big,
                FloatTerm => HamtTermTypeNames.Float,
                ReferenceTerm reference => IsCurrentLocal(reference) ? HamtTermTypeNames.Reference : HamtTermTypeNames.ExternalReference,
                Pid pid => IsCurrentLocal(pid) ? HamtTermTypeNames.Pid : HamtTermTypeNames.ExternalPid,
                PortTerm port => LocalPort(port) ? HamtTermTypeNames.Port : HamtTermTypeNames.ExternalPort,
                Atom => HamtTermTypeNames.Atom,
                Nil => HamtTermTypeNames.Nil,
                _ => throw new NotSupportedException(HamtNativeNames.Unsupported)
            };

            return Term.A(type);
        }
    }
}
