namespace Erlang;

internal sealed partial class ModuleLiteralDomain
{
    private VmConstantPool? vmConstantOwner357;

    // Distinct actual producer/lifetime authority; this never admits source code.
    internal void BindVmConstant357(VmConstantPool owner)
    {
        lock (gate)
        {
            if (!ReferenceEquals(owner.Runtime357, runtime) || !runtime.OwnsVmConstantPool357(owner)
                || !sealed800 || !codeOwnerOpen || retiring || image is not null || vmConstantOwner357 is not null)
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            vmConstantOwner357 = owner;
        }
    }

    internal ModuleLiteralLease AcquireForVmConstant357(VmConstantPool owner)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(!codeOwnerOpen || retiring, this);
            if (!sealed800 || !ReferenceEquals(vmConstantOwner357, owner)
                || !runtime.OwnsVmConstantPool357(owner))
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);

            return AddHolder800();
        }
    }
}
