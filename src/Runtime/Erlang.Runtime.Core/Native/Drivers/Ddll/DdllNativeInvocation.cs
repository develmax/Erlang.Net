namespace Erlang;

// Factory is private session infrastructure. It does not register an incomplete
// public module or pretend the exact seven-stub original image is ready before
// the physical host/session and native port frontend have committed.
internal sealed class DdllNativeInvocation
{
    private readonly ProcessRuntime runtime;
    private readonly RuntimeDdllParent owner;
    private readonly string function;
    private readonly int arity;

    internal DdllNativeInvocation(
        ProcessRuntime runtime,
        RuntimeDdllParent owner,
        string function,
        int arity
    )
    {
        this.runtime = runtime;
        this.owner = owner;
        this.function = function;
        this.arity = arity;
        Body = Invoke;
    }

    internal ErlangFunction Body { get; }

    private async ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        runtime.RequireDriverFrontendReady422(context);
        if (arguments.Count != arity) throw new ArgumentException(DriverParentWireNames.Invalid);
        try
        {
            return function switch
            {
                DdllNativeSignatures.Load => await owner.TryLoad(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2]
                ).ConfigureAwait(false),
                DdllNativeSignatures.Unload => await owner.TryUnload(context, arguments[0], arguments[1]).ConfigureAwait(false),
                DdllNativeSignatures.Info => await owner.Info(context, arguments[0], arguments[1]).ConfigureAwait(false),
                DdllNativeSignatures.Monitor => await owner.Monitor(context, arguments[0], arguments[1]).ConfigureAwait(false),
                DdllNativeSignatures.Demonitor => await owner.Demonitor(context, arguments[0]).ConfigureAwait(false),
                DdllNativeSignatures.Loaded => await owner.LoadedDrivers(context).ConfigureAwait(false),
                _ => throw new InvalidOperationException(DriverParentWireNames.Invalid)
            };
        }
        catch (ErlangException error)
        {
            throw context.CaptureNativeFailure(
                error,
                DdllParentAtoms.Module,
                function,
                arguments
            );
        }
    }

    internal static IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> Create(
        ProcessRuntime runtime, RuntimeDdllParent owner)
    {
        var bodies = new Dictionary<(string Function, int Arity), ErlangFunction>();
        foreach (var signature in DdllNativeSignatures.Stateful)
            bodies.Add(signature, new DdllNativeInvocation(
                runtime,
                owner,
                signature.Function,
                signature.Arity
            ).Body);
        // Genuine existing Windows formatter; source capture can privately bind
        // it together with six real stateful bodies, with no public partial export.
        bodies.Add((DdllErrorNames.Function, 1), new DdllErrorBinding(runtime).Body);

        return bodies;
    }
}
