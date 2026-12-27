namespace Erlang;

public sealed partial class ModuleRegistry
{
    // A loaded BEAM function has one entry even when it is also exported.
    // Prefer its image over the public trampoline. Native replacements and
    // explicit C# callbacks retain their actual registered delegate entry.
    internal Dictionary<(string Module, string Function, int Arity), object> TraceEntries(
        bool local, Func<(string Module, string Function, int Arity), bool> selected
    )
    {
        var results = new Dictionary<(string Module, string Function, int Arity), object>();
        lock (gate)
        {
            foreach (var pair in functions)
                if (selected(pair.Key))
                    results.Add(pair.Key, pair.Value);
            if (local)
                foreach (var image in codeImages.Values)
                {
                    if (image.ExecutionOwner is not PreparedBeamImage prepared) continue;
                    foreach (var function in prepared.Code.Functions)
                    {
                        var key = (image.Module, function.Name, function.Arity);
                        if (selected(key) && !prepared.ExecutionIdentity.NativePrimitives.ContainsKey((function.Name, function.Arity)))
                            results[key] = image;
                    }
                }
        }

        return results;
    }

    internal (object? Local, object? Export) TraceTargets((string Module, string Function, int Arity) key)
    {
        lock (gate)
        {
            var export = functions.GetValueOrDefault(key);
            if (codeImages.TryGetValue(key.Module, out var image) &&
                image.ExecutionOwner is PreparedBeamImage prepared &&
                !prepared.ExecutionIdentity.NativePrimitives.ContainsKey((key.Function, key.Arity)) &&
                prepared.Code.Functions.Any(function => function.Name == key.Function && function.Arity == key.Arity))
                return (image, export);

            return (export, export);
        }
    }

    internal bool IsCurrentTraceImage(ModuleCodeImage image)
    {
        lock (gate) return ReferenceEquals(codeImages.GetValueOrDefault(image.Module), image);
    }

    // Error capture forwards calls through a fresh delegate. Keep the
    // selected registry entry on that boundary so a replacement cannot
    // take ownership of an already admitted call during a scheduler yield.
    private sealed class SelectedBoundary(
        ErlangFunction body,
        string module,
        string function,
        Term[]? callerArguments = null,
        bool hostHandler = false
    )
    {
        internal ErlangFunction Selected { get; } = body;

        internal ValueTask<Term> Native(ProcessContext context, IReadOnlyList<Term> arguments)
            => RuntimeExceptionCapture.InvokeNative(
                context,
                Selected,
                module,
                function,
                arguments,
                callerArguments
            );

        internal ValueTask<Term> Wrapper(ProcessContext context, IReadOnlyList<Term> arguments)
            => RuntimeExceptionCapture.InvokeWrapper(
                context,
                Selected,
                module,
                function,
                arguments
            );

        internal ValueTask<Term> Handler(ProcessContext context, IReadOnlyList<Term> arguments)
            => RuntimeExceptionCapture.InvokeHandler(
                context,
                Selected,
                module,
                function,
                arguments,
                hostHandler
            );
    }

    private static ErlangFunction TraceEntry(ErlangFunction callback)
        => callback.Target is SelectedBoundary boundary ? boundary.Selected : callback;
}
