namespace Erlang;

internal sealed class RuntimeVmSpawnInput : IDisposable
{
    private readonly string? module;
    private readonly string? function;
    private TupleTerm? source;
    private RuntimeProcessPayload? prepared;
    private int preparation, claimed, closed;
    private readonly bool connected;
    private long sequenceResetRevision;

    private RuntimeVmSpawnInput(
        string? module,
        string? function,
        Term callback,
        Term arguments
    )
    {
        this.module = module;
        this.function = function;
        // Retain the actual spine until the ordinary payload capture. A
        // reconstructed list would have lost its literal tail and lease.
        source = Term.Tuple(callback, arguments);
    }

    private RuntimeVmSpawnInput(string module, string function, RuntimeProcessPayload source641)
    {
        this.module = module;
        this.function = function;
        prepared = source641.Borrow641(null);
        preparation = 2;
        connected = true;
    }

    internal static Func<ProcessContext, ValueTask<Term>> ConnectedMfa641(
        string module,
        string function,
        RuntimeProcessPayload source641
    ) => new RuntimeVmSpawnInput(module, function, source641).Invoke641;

    internal static Func<ProcessContext, ValueTask<Term>> Mfa641(string module, string function, Term arguments)
        => new RuntimeVmSpawnInput(
            module,
            function,
            Nil.Value,
            arguments
        ).Invoke641;

    internal static Func<ProcessContext, ValueTask<Term>> Callback641(Term callback, IReadOnlyList<Term> arguments)
        => new RuntimeVmSpawnInput(
            null,
            null,
            callback,
            Cons.From(arguments)
        ).Invoke641;

    internal static IDisposable? PrepareBody641(ProcessRuntime runtime, Func<ProcessContext, ValueTask<Term>> body, bool outsideGate)
    {
        if (body.Target is not RuntimeVmSpawnInput input)
            return null;
        if (Volatile.Read(ref input.preparation) == 2)
            return input;
        if (!outsideGate || Interlocked.CompareExchange(ref input.preparation, 1, 0) != 0)
            throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        try
        {
            input.prepared = RuntimeProcessPayload.Prepare641(runtime, null, input.source!);
            input.source = null;
            Volatile.Write(ref input.preparation, 2);

            return input;
        }
        catch
        {
            input.prepared?.Close641();
            throw;
        }
    }

    internal void Claim641(ProcessContext context)
    {
        RuntimeProcessPayload original = prepared
            ?? throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        if (!ReferenceEquals(original.Runtime641, context.Runtime) || Volatile.Read(ref claimed) != 0 || Volatile.Read(ref closed) != 0)
            throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        RuntimeProcessPayload adopted = original.Borrow641(context);
        RuntimeProcessPayload? bridge = null;
        try
        {
            // This is process-local actual work, never a global native-domain join.
            bridge = RuntimeProcessPayload.Reserve641(context.Runtime, context);
            bridge.CloseAfter641(original.Completion641);
            prepared = adopted;
            sequenceResetRevision = context.Mailbox.SequenceResetRevision;
            context.VmSpawnInput641 = this;
            Volatile.Write(ref claimed, 1);
            original.Close641();
        }
        catch
        {
            bridge?.Close641();
            adopted.Close641();
            throw;
        }
    }

    private ValueTask<Term> Invoke641(ProcessContext child)
    {
        RuntimeProcessPayload input = prepared
            ?? throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        var values = (TupleTerm)input.Value641;
        Term[] arguments = Cons.Items(values.Items[1]).ToArray();
        if (connected)
        {
            var control = (TupleTerm)values.Items[0];
            if (((Integer)control.Items[0]).Value == DistributionControlOpcodes.SpawnRequestTrace)
            {
                SequenceTraceToken? token = DistributionSequenceTraceToken.Decode(control.Items[DistributionSpawnLayout.RequestTokenIndex]).Token;
                if (token is not null)
                    child.Runtime.SequenceTracing.Received(
                        child,
                        values.Items[1],
                        token,
                        false,
                        sequenceResetRevision
                    );
            }
        }

        return module is null
            ? child.Runtime.Modules.CallVmCallbackRoot641(
                child,
                values.Items[0],
                arguments,
                input
            )
            : child.Runtime.Modules.CallVmMfaRoot641(
                child,
                module,
                function!,
                arguments,
                input,
                values.Items[1]
            );
    }

    internal void CloseClaimed641()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0)
            prepared?.Close641();
    }

    public void Dispose()
    {
        // The outer API owns only failed/unclaimed admission. A claimed child
        // releases after real root adoption or in its actual actor finally.
        if (Volatile.Read(ref claimed) == 0)
            CloseClaimed641();
    }
}
