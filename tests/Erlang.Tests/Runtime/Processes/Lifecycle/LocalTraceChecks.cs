using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.LocalTraceNames;
using Bifs = Erlang.Tests.ProcLibGuardNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Fixtures = Erlang.Tests.NifBeamEntryHostNames;
using Session = Erlang.Tests.TraceNewProcessNames;
using Trace = Erlang.ProcessTraceNames;

namespace Erlang.Tests;

internal sealed partial class LocalTraceChecks(ProcessContext parent, RuntimeNodeFoundationHostActor target)
{
    private static readonly Atom Yes = A(Collector.True);
    private static readonly Atom No = A(ProcLibHibernateLimitNames.False);
    private static readonly Term LocalOptions = List(A(Local));
    private static readonly Term GlobalOptions = List(A(Trace.Global));
    private Pid Pid => target.Process.Pid;

    private static Task<ProcessRuntime> Create(bool managedOnly)
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Bifs.ErlangModule),
            RuntimeModuleSelection.Managed(Collector.Module)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = managedOnly, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
    }

    // Read only the existing, pinned Erlang test images. No NIF bindings
    // are installed, and every publication is an ordinary BEAM generation.
    private static byte[] Resource(string name, string expected)
    {
        var assembly = typeof(LocalTraceChecks).Assembly;
        string suffix = Fixtures.Separator + name + Fixtures.Extension;
        string path = assembly.GetManifestResourceNames().Single(value => value.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(path)!;
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        var bytes = copy.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidOperationException(Failure);

        return bytes;
    }

    private static PreparedBeamImage Publish(ProcessRuntime runtime, byte[] bytes)
    {
        var image = runtime.Modules.PrepareBeam(bytes);
        if (runtime.Modules.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
            throw new InvalidOperationException(Failure);

        return image;
    }

    private ValueTask<Term> Bif(string name, params Term[] args)
        => parent.Runtime.Modules.Call(
            parent,
            Bifs.ErlangModule,
            name,
            args
        );

    private ValueTask<Term> Internal(string name, params Term[] args)
        => parent.Runtime.Modules.Call(
            parent,
            Collector.Module,
            name,
            args
        );

    private Task<Term> Invoke(string module, string name, params Term[] args)
        => target.InvokeAsync(child => child.Runtime.Modules.Call(
            child,
            module,
            name,
            args
        ).AsTask());

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }

    private Term Event(string type, params Term[] values) => Tuple([A(Trace.Message), Pid, A(type), .. values]);

    private Term Call(string module, string function, params Term[] arguments)
        => Event(Trace.Call, Tuple(A(module), A(function), List(arguments)));

    private async Task Expect(params Term[] messages)
    {
        var delivered = await Bif(Trace.Delivered, Pid);

        async Task<Term> Receive() => await parent.ReceiveAsync<Term>(value => value, Deadline) ?? throw new TimeoutException(Failure);
        foreach (var message in messages)
            Equal(message, await Receive());
        Equal(Tuple(A(Trace.Delivered), Pid, delivered), await Receive());
    }

    private async Task Pattern(
        Term selector,
        Term spec,
        Term options,
        int count
    )
        => Equal(I(count), await Bif(
            Trace.Pattern,
            selector,
            spec,
            options
        ));

    private async Task Info(Term selector, Term traced, Term spec)
    {
        Equal(Tuple(A(Trace.Traced), traced), await Bif(Trace.Info, selector, A(Trace.Traced)));
        Equal(Tuple(A(Trace.MatchSpec), spec), await Bif(Trace.Info, selector, A(Trace.MatchSpec)));
    }

    private static Term Match(string action) => List(Tuple(A(Trace.Wildcard), Nil.Value, List(Tuple(A(action)))));

    private async Task Configure() => Equal(I(1), await Bif(
        Trace.Configure,
        Pid,
        Yes,
        List(A(Trace.Call))
    ));

    internal static async Task Managed()
    {
        await using var runtime = await Create(true);
        runtime.Modules.Register(
            Session.Worker,
            Session.Ping,
            1,
            (_, args) => ValueTask.FromResult(args[0])
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var child = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(context => new LocalTraceChecks(context, child).CheckManaged());
        runtime.AssertManagedOnly();
    }

    private async Task<bool> CheckManaged()
    {
        await Configure();
        var mfa = Tuple(A(Session.Worker), A(Session.Ping), I(1));
        await Pattern(
            mfa,
            Yes,
            LocalOptions,
            1
        );
        await Info(mfa, A(Local), Nil.Value);
        Equal(A(Session.Hello), await Invoke(Session.Worker, Session.Ping, A(Session.Hello)));
        await Expect(Call(Session.Worker, Session.Ping, A(Session.Hello)));
        await Pattern(
            mfa,
            No,
            LocalOptions,
            1
        );
        await Info(mfa, No, No);
        Equal(A(Session.Hello), await Invoke(Session.Worker, Session.Ping, A(Session.Hello)));
        await Expect();
        // A native error boundary wraps this BIF on every call. The trace
        // still belongs to the same originally selected delegate.
        var length = Tuple(A(Bifs.ErlangModule), A(Length), I(1));
        var argument = List(I(1), I(2));
        await Pattern(
            length,
            Yes,
            LocalOptions,
            1
        );
        Equal(I(2), await Invoke(Bifs.ErlangModule, Length, argument));
        await Expect(Call(Bifs.ErlangModule, Length, argument));
        await Pattern(
            length,
            No,
            LocalOptions,
            1
        );

        return true;
    }

    internal static async Task Run()
    {
        await using var runtime = await Create(false);
        Publish(runtime, Resource(Fixtures.LocalModule, Fixtures.LocalHash));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var child = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(context => new LocalTraceChecks(context, child).CheckLoop());
    }

    private async Task<bool> CheckLoop()
    {
        const string module = Fixtures.LocalModule;
        const string run = BeamPreparedHostNames.Run;
        await Configure();
        Term loop = Tuple(A(module), A(Loop), I(2));
        Term entry = Tuple(A(module), A(run), I(0));
        Term all = Tuple(A(module), A(Trace.Wildcard), A(Trace.Wildcard));
        Term answer = Tuple(A(BeamPreparedHostNames.Result), List(I(1), I(2), I(3)));
        Term[] calls = [
            Call(
                module,
                Loop,
                I(3),
                Nil.Value
            ),
            Call(
                module,
                Loop,
                I(2),
                List(I(3))
            ),
            Call(
                module,
                Loop,
                I(1),
                List(I(2), I(3))
            ),
            Call(
                module,
                Loop,
                I(0),
                List(I(1), I(2), I(3))
            )
        ];

        async Task Verify(params Term[] expected)
        {
            Equal(answer, await Invoke(module, run));
            await Expect(expected);
        }
        await Info(loop, No, No);
        await Verify();
        try
        {
            await Bif(
                Trace.Pattern,
                loop,
                Yes,
                List(A(Trace.Global), A(Local))
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            Equal(A(ErlangErrorReasons.BadArgument), error.Reason);
        }
        await Pattern(
            loop,
            Yes,
            LocalOptions,
            1
        );
        await Info(loop, A(Local), Nil.Value);
        await Verify(calls);
        await Pattern(
            loop,
            No,
            GlobalOptions,
            0
        );
        await Verify(calls);
        await Pattern(
            loop,
            Yes,
            GlobalOptions,
            0
        );
        await Info(loop, No, No);
        await Verify();
        var spec = Match(ReturnTrace);
        await Pattern(
            loop,
            spec,
            LocalOptions,
            1
        );
        await Info(loop, A(Local), spec);
        await Verify([.. calls, .. Enumerable.Repeat(Event(Trace.Return, loop, answer), 4)]);
        await Pattern(
            loop,
            No,
            LocalOptions,
            1
        );
        await Verify();
        await Pattern(
            entry,
            Yes,
            LocalOptions,
            1
        );
        await Info(entry, A(Local), Nil.Value);
        await Verify(Call(module, run));
        await Pattern(
            entry,
            Yes,
            GlobalOptions,
            1
        );
        await Info(entry, A(Trace.Global), Nil.Value);
        await Verify(Call(module, run));
        await Pattern(
            entry,
            No,
            LocalOptions,
            1
        );
        await Verify(Call(module, run));
        await Pattern(
            entry,
            No,
            GlobalOptions,
            1
        );
        await Verify();
        await Pattern(
            all,
            Yes,
            LocalOptions,
            4
        );
        await Verify([Call(module, run), .. calls]);
        await Pattern(
            all,
            No,
            LocalOptions,
            4
        );
        await Verify();

        var session = await Internal(
            Session.Create,
            A(Session.SessionName),
            parent.Self,
            Nil.Value
        );
        try
        {
            Equal(I(1), await Internal(
                Trace.Configure,
                session,
                Pid,
                Yes,
                List(A(Trace.Call), A(Trace.Arity))
            ));
            Equal(I(1), await Internal(
                Trace.Pattern,
                session,
                loop,
                Yes,
                LocalOptions
            ));
            Equal(Tuple(A(Trace.Traced), A(Local)), await Internal(
                Trace.Info,
                session,
                loop,
                A(Trace.Traced)
            ));
            await Info(loop, No, No);
            await Verify(Enumerable.Repeat(Event(Trace.Call, loop), 4).ToArray());
        }
        finally
        {
            Equal(Yes, await Internal(Session.Destroy, session));
        }
        await Verify();
        await CheckSessionOrder(loop, entry);

        return true;
    }
}
