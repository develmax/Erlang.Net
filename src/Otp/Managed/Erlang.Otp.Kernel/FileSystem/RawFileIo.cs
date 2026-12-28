// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 lib/kernel/src/raw_file_io.erl and raw_file_io_list.erl.
// Copyright Ericsson AB 2017-2025 and 2021-2025. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class RawFileIo
{
    private const string ListMode = "list";
    private const string Delayed = "delayed_write";

    internal static void Register(ModuleRegistry registry, bool list) => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
    {
        if (!list)
        {
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Raw,
                FileFunctionNames.Open,
                2,
                (context, args) => Open(context, args[0], args[1])
            );

            return;
        }
        target.RegisterReviewedManagedLibrary789(
            LocalFileNames.List,
            LocalFileNames.Layer,
            3,
            OpenList
        );
        foreach (var (function, arity) in LocalFileNames.Operations)
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.List,
                function,
                arity,
                (context, args) => Forward(context, function, args)
            );
    }));

    private static ValueTask<Term> Open(ProcessContext context, Term name, Term requested)
    {
        var modes = Cons.Items(requested).ToList();
        if (!modes.Any(item => item is Atom { Name: FileProtocol.Write or PrimFileBuiltinNames.AppendMode or PrimFileBuiltinNames.ExclusiveMode }))
            modes.Insert(0, Term.A(FileProtocol.Read));
        if (!modes.Any(item => item is Atom { Name: FileProtocol.Binary }))
            modes.Insert(0, Term.A(ListMode));
        var options = modes.Where(item => item is Atom { Name: ListMode }).ToArray();
        if (options.Length != 0)
        {
            modes.RemoveAll(item => item is Atom { Name: ListMode });

            return context.Runtime.Modules.Call(
                context,
                LocalFileNames.List,
                LocalFileNames.Layer,
                name,
                Cons.From(modes),
                Cons.From(options)
            );
        }

        static bool IsCompressed(Term item) => item is Atom { Name: CompressedFileNames.Format or CompressedFileNames.FirstMember }
            or TupleTerm { Items: [Atom { Name: CompressedFileNames.Zstd }, _] };
        if (modes.Any(IsCompressed))
        {
            if (!context.Runtime.LibrarySelection.Modules.Any(item => item.Module == LocalFileNames.Compressed))
                throw new NotSupportedException(LocalFileNames.UnsupportedLayer);
            var compressed = Cons.From(modes.Where(IsCompressed));
            modes.RemoveAll(IsCompressed);

            return context.Runtime.Modules.Call(
                context,
                LocalFileNames.Compressed,
                LocalFileNames.Layer,
                name,
                Cons.From(modes),
                compressed
            );
        }

        static bool IsDelayed(Term item) => item is Atom { Name: Delayed }
            or TupleTerm { Items: [Atom { Name: Delayed }, _, _] };
        if (modes.Any(IsDelayed))
        {
            if (!context.Runtime.LibrarySelection.Modules.Any(item => item.Module == LocalFileNames.Delayed))
                throw new NotSupportedException(LocalFileNames.UnsupportedLayer);
            var delayed = Cons.From(modes.Where(IsDelayed));
            modes.RemoveAll(IsDelayed);

            return context.Runtime.Modules.Call(
                context,
                LocalFileNames.Delayed,
                LocalFileNames.Layer,
                name,
                Cons.From(modes),
                delayed
            );
        }

        return context.Runtime.Modules.Call(
            context,
            FileProtocol.PrimFile,
            FileFunctionNames.Open,
            name,
            Cons.From(modes)
        );
    }

    private static async ValueTask<Term> OpenList(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (arguments[2] is not Cons { Head: Atom { Name: ListMode }, Tail: Nil })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var result = await context.Runtime.Modules.Call(
            context,
            LocalFileNames.Raw,
            FileFunctionNames.Open,
            arguments[0],
            new Cons(Term.A(FileProtocol.Binary), arguments[1])
        );

        return result is TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, var fd] }
            && Cons.Items(arguments[1]).Any(value => value is Atom { Name: FileProtocol.Read })
            ? Success(Term.Tuple(Term.A(FileProtocol.Descriptor), Term.A(LocalFileNames.List), fd))
            : result;
    }

    private static Term Success(Term value) => Term.Tuple(Term.A(FileProtocol.Ok), value);

    private static async ValueTask<Term> Forward(ProcessContext context, string operation, IReadOnlyList<Term> arguments)
    {
        if (arguments[0] is not TupleTerm
            {
                Items: [Atom { Name: FileProtocol.Descriptor }, _,
            TupleTerm { Items: [Atom { Name: FileProtocol.Descriptor }, Atom module, _] } descriptor]
            })
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var args = arguments.ToArray();
        args[0] = descriptor;
        var result = await context.Runtime.Modules.Call(
            context,
            module.Name,
            operation,
            args
        );
        if (result is not TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, var payload] }) return result;
        if (operation == FileFunctionNames.Pread && arguments.Count == 2)
            return Success(Cons.From(Cons.Items(payload).Select(item => item is BitString ? ErlangIoData.ToList(item, false) : item)));
        if (operation is FileFunctionNames.Read or FileFunctionNames.ReadLine or FileFunctionNames.Pread)
            return Success(ErlangIoData.ToList(payload, false));
        if (operation == FileFunctionNames.IpreadS32buP32bu && payload is TupleTerm { Items: [var size, var pointer, BitString data] })
            return Success(Term.Tuple(size, pointer, ErlangIoData.ToList(data, false)));

        return result;
    }
}
