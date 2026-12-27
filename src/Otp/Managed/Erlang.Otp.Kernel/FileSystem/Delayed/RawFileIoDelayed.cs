// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/raw_file_io_delayed.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.DelayedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;

namespace Erlang;

internal sealed partial class RawFileIoDelayed(ProcessContext source) : RawFileLayer(source)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            void Add(string name, int arity)
                => target.RegisterReviewedManagedLibrary789(
                    Module,
                    name,
                    arity,
                    (caller, args) => new RawFileIoDelayed(caller).Invoke(name, args)
                );

            foreach (var (name, arity) in F.Operations) Add(name, arity);
            Add(F.Layer, 3);
            Add(Init, 1);
            Add(CallbackMode, 0);
            Add(Terminate, 3);
            Add(Opening, 3);
            Add(Opened, 3);
            Add(SendFile, 8);
            Add(InternalResource, 1);
        }));

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, name);

        return name switch
        {
            F.Layer => (await OpenWorker(Module, args)).Result,
            Init => await Initialize(args[0]),
            CallbackMode => Term.A(StateFunctions),
            Terminate => Term.A(F.Ok),
            Opening => await OpenRequested(args[0], args[1], args[2]),
            Opened => await HandleEvent(args[0], args[1], args[2]),
            F.Write or F.Pwrite => await WriteRequest(name, args),
            SendFile or InternalResource => Failure(FileProtocol.Enotsup),
            _ => await Forward(args[0], new Cons(Term.A(name), Cons.From(args.Skip(1))))
        };
    }

    private async ValueTask<Term> Initialize(Term input)
    {
        if (input is not TupleTerm { Items: [var owner, var token, var options] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var monitor = await Call(
            FileProtocol.Erlang,
            FileProtocol.Monitor,
            Term.A(FileProtocol.Process),
            owner
        );
        var fields = new Dictionary<Term, Term>
        {
            [Term.A(F.Owner)] = owner,
            [Term.A(FileProtocol.Monitor)] = monitor,
            [Term.A(Secret)] = token,
            [Term.A(TimerKey)] = Term.A(None),
            [Term.A(PidKey)] = context.Self,
            [Term.A(BufferKey)] = await Prim(B.New),
            [Term.A(Size)] = Term.I(DefaultSize),
            [Term.A(Time)] = Term.I(DefaultTime)
        };
        while (options is Cons cell)
        {
            if (cell.Head is TupleTerm { Items: [Atom { Name: DelayedWrite }, var size, var delay] })
            {
                fields[Term.A(Size)] = size;
                fields[Term.A(Time)] = delay;
            }
            options = cell.Tail;
        }
        if (options is not Nil) throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return Term.Tuple(Term.A(F.Ok), Term.A(Opening), new MapTerm(fields));
    }

    protected override ValueTask<Term> Accept(Term from, Term handle, Term data)
    {
        // Only this gen_statem process owns the underlying raw descriptor.
        var shared = new MapTerm(((MapTerm)data).Entries.Where(entry => entry.Key is Atom
        { Name: F.Owner or BufferKey or Size or PidKey }));
        var fd = Term.Tuple(Term.A(F.Descriptor), Term.A(Module), shared);
        var reply = Replies(from, Term.Tuple(Term.A(F.Ok), fd));

        return ValueTask.FromResult<Term>(Term.Tuple(
            Term.A(NextState),
            Term.A(Opened),
            Updated(data, F.Handle, handle),
            reply
        ));
    }
}
