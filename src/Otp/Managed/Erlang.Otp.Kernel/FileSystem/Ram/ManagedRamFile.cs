// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/ram_file.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using static Erlang.RamFileNames;
using F = Erlang.LocalFileNames;
using P = Erlang.RamFileDriverProtocol;
using K = Erlang.FileProtocol;

namespace Erlang;

internal sealed partial class ManagedRamFile(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity, line) in Exports)
                target.RegisterReviewedManagedLibrary789(
                    F.Ram,
                    name,
                    arity,
                    (caller, args) => new ManagedRamFile(caller).Invoke(name, line, args)
                );
        }));

    private async ValueTask<Term> Invoke(string name, int line, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(F.Ram, name);

        ErlangException Clause() => FileSource.Error(
            context,
            name,
            args,
            Term.A(ErlangErrorReasons.FunctionClause),
            line,
            module: F.Ram,
            source: Source
        );

        if (name == F.Open)
        {
            if (args[1] is not (Cons or Nil)) throw Clause();

            return await Open(args[0], args[1]);
        }
        if (args[0] is not TupleTerm { Items: [Atom { Name: F.Descriptor }, var owner, var port] })
            throw Clause();
        if (owner is not Atom { Name: F.Ram })
            return name is GetFile or GetSize or F.Advise or F.Allocate ? Error(K.Enotsup) : throw Clause();
        if (name == F.Close) return await Close(port);
        if (name == F.Copy)
        {
            if (args[1] is not TupleTerm { Items: [Atom { Name: F.Descriptor }, Atom { Name: F.Ram }, _] }
                || !(args[2] is Atom || args[2] is Integer size && size.Value.Sign >= 0))
                throw Clause();

            return await FileCall(F.CopyOpened, args);
        }
        if (name == F.Indirect) return await FileCall(FileFunctionNames.IpreadS32buP32buInt, args);
        if (name == F.Read && !(args[1] is Integer count && count.Value.Sign >= 0)) throw Clause();
        if (name is F.Pread or F.Pwrite && args.Count == 2 && args[1] is not (Cons or Nil)) throw Clause();

        return name switch
        {
            F.Read => await Read(port, (Integer)args[1]),
            F.Write => Written(await Command(port, new Cons(Term.I(P.Write), args[1]))),
            F.Pread when args.Count == 2 => await ReadMany(port, args[1]),
            F.Pwrite when args.Count == 2 => await WriteMany(port, args[1]),
            F.Pread => await ReadAt(port, args[1], args[2]),
            F.Pwrite => await WriteAt(port, args[1], args[2]),
            F.Seek => await Seek(port, args[1]),
            F.Sync => await Command(port, Header(P.Sync)),
            F.DataSync => await Command(port, Header(P.DataSync)),
            F.Truncate => await Command(port, Header(P.Truncate)),
            F.Advise or F.Allocate => await Hint(port, name, args),
            GetFile => Unpack(await Command(port, Header(P.Get)), false),
            GetSize => await Command(port, Header(P.Size)),
            _ => throw Clause()
        };
    }

    private ValueTask<Term> FileCall(string name, IReadOnlyList<Term> args)
        => context.Runtime.Modules.Call(
            context,
            FileModule.Name,
            name,
            args.ToArray()
        );

    private ValueTask<Term> RuntimeCall(string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            K.Erlang,
            name,
            args
        );

    private static Term Ok => Term.A(F.Ok);

    private static Term Success(Term result) => Term.Tuple(Ok, result);

    private static Term Error(Term reason) => Term.Tuple(Term.A(F.Error), reason);

    private static Term Error(string reason) => Error(Term.A(reason));

    private static Term Written(Term reply)
        => reply is TupleTerm { Items: [Atom { Name: F.Ok }, _] } ? Ok : reply;

    private static Term Unpack(Term reply, bool checkEof)
    {
        if (reply is not TupleTerm { Items: [Atom { Name: F.Ok }, TupleTerm { Items: [Integer size, var data] }] })
            return reply;

        return checkEof && size.Value.IsZero ? Term.A(F.Eof) : Success(data);
    }
}
