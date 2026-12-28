// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using N = Erlang.IoFormatScanNames;

namespace Erlang;

internal sealed partial class IoFormatScan(ProcessContext context)
{
    private const string Library = IoLibraryDependencies.Formatter;

    internal static void Register(ModuleRegistry registry, bool library)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            if (library)
            {
                target.RegisterReviewedManagedLibrary789(
                    Library,
                    N.ScanFormat,
                    2,
                    (caller, args) => new IoFormatScan(caller).ScanFormat(args)
                );
                target.RegisterReviewedManagedLibrary789(
                    Library,
                    N.UnscanFormat,
                    1,
                    (caller, args) => caller.Runtime.Modules.Call(
                        caller,
                        N.Formatter,
                        N.Unscan,
                        args[0]
                    )
                );
            }
            else
            {
                target.RegisterReviewedManagedLibrary789(
                    N.Formatter,
                    N.Scan,
                    2,
                    (caller, args) => new IoFormatScan(caller).Scan(args[0], args[1])
                );
                target.RegisterReviewedManagedLibrary789(
                    N.Formatter,
                    N.Unscan,
                    1,
                    (caller, args) => new IoFormatScan(caller).Unscan(args[0])
                );
            }
        }));

    private async ValueTask<Term> ScanFormat(IReadOnlyList<Term> args)
    {
        try
        {
            Term result = await context.Runtime.Modules.Call(
                context,
                N.Formatter,
                N.Scan,
                args[0],
                args[1]
            );
            if (result is TupleTerm { Items: [var list, Nil] }) return list;
        }
        catch (ErlangException failure) when (failure.ExceptionClass == ErlangExceptionClasses.Error
            && failure.Reason is Atom
            {
                Name: ErlangErrorReasons.FunctionClause
                or ErlangErrorReasons.BadArgument or ErlangErrorReasons.BadArithmetic
            })
        {
            // The explicitly selected in-process scanner reports syntax errors
            // as clauses or arithmetic errors. Never hide an unresolved import.
        }

        throw RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.BadArgument),
            context.CaptureExecutionChain(),
            Library,
            N.ScanFormat,
            args.ToArray(),
            false,
            Location(N.LibrarySource, 449)
        );
    }

    private static Term Location(string file, int line) => Term.List(
        Term.Tuple(Term.A(N.File), Term.String(file)),
        Term.Tuple(Term.A(N.Line), Term.I(line))
    );

    private ErlangException Clause(string name, int line, params Term[] args)
        => RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.FunctionClause),
            context.CaptureExecutionChain(),
            N.Formatter,
            name,
            args,
            false,
            Location(N.FormatterSource, line)
        );

    private ValueTask<Term> Builtin(string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            name,
            args
        );

    private async ValueTask<Term> Scan(Term format, Term arguments)
    {
        input = format switch
        {
            Atom => await Builtin(N.AtomList, format),
            BitString { IsBinary: true } => await Builtin(N.BinaryList, format),
            _ => format
        };
        remaining = arguments;
        Term reverse = Nil.Value;
        while (input is Cons)
        {
            await context.ReduceAsync();
            Term value = Take('~') ? await Control() : Pop(ref input);
            reverse = new Cons(value, reverse);
        }
        if (input is not Nil) throw Clause(
            N.Collect,
            217,
            input,
            remaining,
            reverse
        );
        var output = await context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            N.Reverse,
            reverse
        );

        return Term.Tuple(output, remaining);
    }

    private Term input = Nil.Value;
    private Term remaining = Nil.Value;

    private int Next => input is Cons { Head: Integer value } && value.Value >= 0 && value.Value <= 127
        ? (int)value.Value : -1;

    private static Term Pop(ref Term items)
    {
        var item = (Cons)items;
        items = item.Tail;

        return item.Head;
    }

    private bool Take(char token)
    {
        if (Next != token) return false;
        _ = Pop(ref input);

        return true;
    }

    private async ValueTask<Term> Field()
    {
        if (remaining is Cons { Head: Integer } && Take('*')) return Pop(ref remaining);
        if (Next is < '0' or > '9') return Term.A(N.None);
        BigInteger field = 0;
        do
        {
            await context.ReduceAsync();
            field = field * 10 + (Next - '0');
            _ = Pop(ref input);
        }
        while (Next is >= '0' and <= '9');

        return new Integer(field);
    }
}
