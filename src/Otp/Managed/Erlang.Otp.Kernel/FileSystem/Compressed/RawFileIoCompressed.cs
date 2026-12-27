// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.CompressedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;
using Z = Erlang.ZlibNames;

namespace Erlang;

internal sealed partial class RawFileIoCompressed(ProcessContext source, string module) : RawFileLayer(source)
{
    internal static void Register(ModuleRegistry registry, string selected)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            void Add(string name, int arity)
                => target.RegisterReviewedManagedLibrary789(
                    selected,
                    name,
                    arity,
                    (caller, args) => new RawFileIoCompressed(caller, selected).Invoke(name, args)
                );

            if (selected == F.Compressed)
            {
                foreach (var (name, arity) in F.Operations) Add(name, arity);
                Add(F.Layer, 3);
                Add(SendFile, 8);
                Add(InternalResource, 1);

                return;
            }
            Add(Init, 1);
            Add(CallbackMode, 0);
            Add(Terminate, 3);
            Add(Opening, 3);
            if (selected == F.Deflate) Add(Opened, 3);
            else
            {
                Add(Active, 3);
                Add(Passthrough, 3);
            }
        }));

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(module, name);

        return name switch
        {
            F.Layer => await OpenLayer(args),
            Init => await Initialize(args[0]),
            CallbackMode => Term.A(StateFunctions),
            Terminate => Term.A(F.Ok),
            Opening => await OpenRequested(
                args[0],
                args[1],
                args[2],
                module == F.Inflate ? Choose : null
            ),
            Opened or Active or Passthrough => await HandleEvent(
                name,
                args[0],
                args[1],
                args[2]
            ),
            F.Write or F.Pwrite => await WriteRequest(name, args),
            SendFile or InternalResource => Failure(FileProtocol.Enotsup),
            _ => await Forward(args[0], new Cons(Term.A(name), Cons.From(args.Skip(1))))
        };
    }

    private async ValueTask<Term> OpenLayer(IReadOnlyList<Term> args)
    {
        var modes = Cons.Items(args[1]).ToArray();
        bool read = modes.Contains(Term.A(F.Read));
        bool write = modes.Contains(Term.A(F.Write));
        if (modes.Contains(Term.A(PrimFileBuiltinNames.AppendMode)) || read && write)
            return Failure(F.Invalid);
        if (!read && !write) throw new ErlangException(ErlangErrorReasons.IfClause);
        if (args[2] is Cons { Head: TupleTerm { Items: [Atom { Name: Zstd }, _] }, Tail: Nil })
            throw new NotSupportedException(ZstdUnavailable);

        var (result, pid) = await OpenWorker(write ? F.Deflate : F.Inflate, args);
        if (result is not Atom { Name: F.Ok } || pid == null) return result;
        var descriptor = Term.Tuple(Term.A(F.Descriptor), Term.A(F.Compressed), Term.Tuple(context.Self, pid));

        return Success(descriptor);
    }

    protected override Term Server(Term descriptor)
    {
        if (descriptor is not TupleTerm { Items: [Atom { Name: F.Descriptor }, _, var data] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (data is not TupleTerm { Items: [var owner, var pid] })
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), data));
        if (!context.Self.Equals(owner)) throw new ErlangException(F.NotOwner);

        return pid;
    }

    protected override ValueTask<Term> Enqueue(Term descriptor, Term vector)
        => Forward(descriptor, Term.List(Term.A(F.Write), vector));

    private static Term Success(Term value) => Term.Tuple(Term.A(F.Ok), value);
}
