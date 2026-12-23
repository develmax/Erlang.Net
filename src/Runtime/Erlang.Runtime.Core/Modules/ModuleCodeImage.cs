namespace Erlang;

public sealed partial class ModuleCodeImage
{
    internal ModuleCodeImage(string module) => Module = module;

    internal ModuleCodeImage(string module, object executionOwner) : this(module)
    {
        ArgumentNullException.ThrowIfNull(executionOwner);
        ExecutionOwner = executionOwner;
    }

    internal object? ExecutionOwner
    {
        get;
    }

    public string Module
    {
        get;
    }
    internal IReadOnlyDictionary<(string Function, int Arity), ErlangFunction>? ClrPrimitives { get; set; }
    internal NifImageBindings NifBindings => NifImageBindingStore.Get(this);
}
