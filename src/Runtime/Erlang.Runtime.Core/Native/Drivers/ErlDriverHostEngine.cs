using System.Runtime.InteropServices;
using System.Text.Json;

namespace Erlang;

internal sealed partial class ErlDriverHostEngine
{
    private readonly object gate = new();
    private readonly Dictionary<ulong, ErlDriverPort> ports = new();
    private readonly Dictionary<nuint, ErlDriverPort> termPorts = new();
    private readonly HashSet<ulong> admittedPortIds455 = new();
    private readonly List<Task> retirement = new();
    private readonly ErlDriverHostImages images = new();
    private readonly ErlDriverNativeThreads threads = new();
    private readonly ErlDriverTermTokens tokens = new();
    private readonly ErlDriverServiceFault fault = new();
    private readonly ErlDriverHostPeer peer;
    private readonly string session;
    private readonly ErlDriverAbiLayout layout;
    private ErlDriverPrimitiveServices? primitive;
    private ErlDriverThreadBridge? bridge;
    private ErlDriverCallbackTable? table;
    private ErlDriverPortJobs? jobs;
    private ErlDriverPdlServices? pdl;
    private ErlDriverTimerServices? timers;
    private ErlDriverSelectServices? select;
    private ErlDriverAsyncServices? async;
    private ErlDriverMonitorServices? monitors;
    private ErlDriverLinkedServices? linked;
    private ErlDriverPrimitiveAccess? memory;
    private ErlDriverStartEntry.Invoke? start;
    private ErlDriverChildServices? children455;
    private bool closing;
    private Task? close;

    private ErlDriverHostEngine(ErlDriverHostPeer peer, string session, ErlDriverAbiLayout layout)
    {
        this.peer = peer;
        this.session = session;
        this.layout = layout;
    }

    internal Task<Exception> Failure => fault.Completion;

    internal static async Task<ErlDriverHostEngine> CreateAsync(
        ErlDriverHostPeer peer, string session, ErlDriverEngineInput input)
    {
        var abi = ErlDriverAbiLayout.Read(input.LayoutJson, input.LayoutSha256);
        var measured = JsonSerializer.Deserialize<Dictionary<string, int>>(input.LayoutJson)
            ?? throw new InvalidDataException(ErlDriverAbiNames.InvalidLayout);
        var engine = new ErlDriverHostEngine(peer, session, abi);
        try
        {
            var proxy = new ErlDriverHostParentProxy(peer);
            engine.primitive = new(
                measured,
                input.NativeErrnoNames,
                new ErlDriverPrimitiveProxy(peer, input.SystemInfo),
                () => ErlDriverThreadRole.IsSchedulerThread,
                engine.fault.Record
            );
            engine.bridge = new(
                input.BridgePath,
                input.BridgeSha256,
                engine.threads,
                engine.images.WorkerImage,
                engine.fault.Record
            );
            engine.memory = new(engine.primitive.Callbacks, abi);
            engine.jobs = new(peer, engine.fault);
            engine.pdl = new(engine.AcquireRead, engine.fault);
            engine.timers = new(engine.AcquireRead, engine.jobs, engine.fault);
            engine.select = new(
                engine.AcquireRead,
                engine.jobs,
                engine.bridge,
                engine.fault
            );
            engine.async = ErlDriverAsyncServices.CreateAccounted1151(
                engine.AcquireRead,
                engine.bridge,
                engine.tokens,
                checked((uint)input.SystemInfo.AsyncThreads),
                engine.jobs,
                engine.pdl,
                engine.fault
            );
            engine.monitors = new(
                engine.AcquireRead,
                engine.pdl,
                proxy,
                engine.jobs,
                engine.tokens,
                engine.fault
            );
            engine.linked = new(
                engine.images,
                engine.bridge,
                abi,
                proxy,
                engine.fault
            );
            var program = new ErlDriverTermProgram(engine.memory, engine.tokens.Resolve,
                engine.DecodeExternal455);
            var term = new ErlDriverTermServices(
                engine.tokens,
                program,
                engine.Acquire,
                engine.AcquireTerm,
                engine.DeliverTerm,
                engine.fault
            );
            var output = new ErlDriverOutputServices(
                engine.Acquire,
                engine.DeliverOutput,
                engine.memory,
                abi,
                engine.fault
            );
            var queue = new ErlDriverQueueServices(engine.AcquireRead, engine.fault);
            var basic = new ErlDriverPortBasicServices(
                engine.Acquire,
                proxy,
                engine.tokens,
                engine.primitive.Callbacks,
                engine.fault
            );
            var callbacks = new Dictionary<string, Delegate>(StringComparer.Ordinal);
            foreach (var group in new[] { engine.primitive.Callbacks, engine.bridge.ReadCallbacks(abi),
                engine.pdl.Callbacks, engine.timers.Callbacks, engine.select.Callbacks, engine.async.Callbacks,
                engine.monitors.Callbacks, engine.linked.Callbacks, term.Callbacks, output.Callbacks, queue.Callbacks, basic.Callbacks })
                foreach (var pair in group) callbacks.Add(pair.Key, pair.Value);
            var services = new List<SafeHandle> { engine.primitive, engine.bridge };
            if (engine.async.NativeOwner is { } pool) services.Add(pool);
            engine.table = new(abi, callbacks, services);
            engine.start = Marshal.GetDelegateForFunctionPointer<ErlDriverStartEntry.Invoke>(
                engine.bridge.ExportPointer(ErlDriverHostNativeNames.StartEntry));
            engine.children455 = new(
                engine.bridge,
                engine.CreateChild455,
                engine.tokens,
                engine.fault
            );
            engine.images.Configure(
                engine.bridge,
                engine.table,
                abi,
                engine.linked.BeginInitialization435
            );

            return engine;
        }
        catch (Exception error)
        {
            try
            {
                await engine.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(error, cleanup);
            }
            throw;
        }
    }

    private ErlDriverPortReadLease? AcquireRead(nint nativePort) => Acquire(nativePort).Lease;

    private ErlDriverPortAdmission Acquire(nint nativePort)
    {
        lock (gate)
        {
            if (!ports.TryGetValue(unchecked((ulong)nativePort), out var port)) return new(null, -1);
            if (port.Closing) return new(null, 0);
            var read = port.AcquireService();

            return new(read, read is null ? 0 : 1);
        }
    }

    private ErlDriverPortAdmission AcquireTerm(nuint token)
    {
        lock (gate)
        {
            if (!termPorts.TryGetValue(token, out var port)) return new(null, -1);
            if (port.Closing) return new(null, 0);
            var read = port.AcquireService();

            return new(read, read is null ? 0 : 1);
        }
    }

    private ErlDriverHostFrame Event(ErlDriverHostOperation operation, ErlDriverPortIdentity identity, byte[] data)
        => new(
            ErlDriverHostNames.Version,
            session,
            ErlDriverHostKind.Event,
            operation,
            0,
            identity.Driver,
            identity.Port,
            0,
            0,
            0,
            null,
            data
        );

    private int DeliverOutput(ErlDriverPort port, ErlDriverOutput output)
    {
        peer.SendEventAsync(Event(ErlDriverHostOperation.PortOutput, port.Identity,
            ErlDriverPrimitiveWire.Encode(output))).AsTask().GetAwaiter().GetResult();

        return 0;
    }

    private int DeliverTerm(ErlDriverPort? port, nuint recipient, Term term)
    {
        if (tokens.Resolve(recipient) is not Pid target) return -1;
        var wire = tokens.CaptureOwnTerm455(term);
        var response = peer.RequestAsync(
            ErlDriverHostOperation.PortTermOutput,
            port?.Identity.Driver ?? 0,
            port?.Identity.Port ?? 0,
            0,
            0,
            null,
            ErlDriverPrimitiveWire.Encode(new ErlDriverTermDelivery(
                tokens.ActorIdentity(recipient),
                ExternalTermFormat.Encode(target),
                wire.Bytes,
                port is null,
                wire.Bindings
            )),
            CancellationToken.None
        ).AsTask().GetAwaiter().GetResult();
        if (response.NativeResult is < 0 or > 1) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return response.NativeResult;
    }
}
