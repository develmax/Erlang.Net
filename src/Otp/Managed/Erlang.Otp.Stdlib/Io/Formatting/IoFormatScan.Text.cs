// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using Erlang.Otp;
using N = Erlang.IoFormatScanNames;
using M = Erlang.IoFormatTextNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    // The public io_lib wrapper rewrites comparator exceptions to badarg.
    // The same io_lib_format call made directly must preserve them. Carry
    // only a flag across the selected MFA call, never terms or a process.
    private sealed class LibraryRequest
    {
        internal bool ComparatorFailed;
    }

    private static readonly AsyncLocal<LibraryRequest?> Pending = new();
    private LibraryRequest? request;

    private bool UseAtomWriter { get; init; }

    internal static void RegisterText(ModuleRegistry registry, bool library, bool writer = false)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            var module = library ? Library : N.Formatter;
            var exports = library ? M.LibraryExports : M.FormatterExports;
            foreach (var (function, arity) in exports)
                target.RegisterReviewedManagedLibrary789(
                    module,
                    function,
                    arity,
                    (caller, args) => library
                        ? new IoFormatScan(caller).LibraryText(function, args)
                        : new IoFormatScan(caller) { UseAtomWriter = writer }.FormatterText(function, args)
                );
        }));

    private async ValueTask<Term> LibraryText(string function, IReadOnlyList<Term> args)
    {
        // OTP io_lib:nl/0 always returns a single LF, including on Windows.
        if (function == M.NewLine)
            return String("\n");

        bool build = function == M.BuildText;
        var previous = Pending.Value;
        var call = new LibraryRequest();
        Pending.Value = call;
        try
        {
            return await context.Runtime.Modules.Call(
                context,
                N.Formatter,
                build ? M.Build : M.Fwrite,
                args.ToArray()
            );
        }
        catch (ErlangException exception) when (call.ComparatorFailed
            || exception.ExceptionClass != ErlangExceptionClasses.Error
            || exception.Reason is not Atom { Name: ErlangErrorReasons.UndefinedFunction or ErlangErrorReasons.SystemLimit })
        {
            // Do not turn an unavailable dependency into an ordinary syntax error.
            bool longForm = args.Count == (build ? 2 : 3);
            int line = build ? longForm ? 485 : 472 : longForm ? 390 : 375;
            throw RuntimeExceptionCapture.Call(
                context,
                new ErlangException(ErlangErrorReasons.BadArgument),
                context.CaptureExecutionChain(),
                Library,
                build ? M.BuildText : M.Format,
                build ? args.ToArray() : [args[0], args[1]],
                false,
                Location(N.LibrarySource, line)
            );
        }
        finally
        {
            Pending.Value = previous;
        }
    }

    private async ValueTask<Term> FormatterText(string function, IReadOnlyList<Term> args)
    {
        // A callback can invoke a direct formatter, even on this actor.
        // Only the immediate callee belongs to the current wrapper.
        request = Pending.Value;
        Pending.Value = null;
        switch (function)
        {
            case M.FwriteG:
                return await Builtin(M.FloatList, args[0], Term.List(A(M.Short)));
            case M.Indent:
                return await Indentation(args[0], args[1]);
            case M.Build:
                return await BuildText(args[0], args.Count > 1 ? args[1] : Nil.Value);
            default:
                Term scanned = await Scan(args[0], args[1]);
                if (scanned is not TupleTerm { Items: [var list, Nil] })
                    throw new ErlangException(Term.Tuple(A(ErlangErrorReasons.BadMatch), scanned));

                return await BuildText(list, args.Count > 2 ? args[2] : Nil.Value);
        }
    }

    private async ValueTask<BigInteger> Limit(Term options)
    {
        if (options is Nil) return -1;
        var found = await context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            M.Keyfind,
            A(M.Limit),
            I(1),
            options
        );

        return found switch
        {
            TupleTerm { Items: [_, Integer limit] } => limit.Value,
            TupleTerm { Items: [_, _] } => throw new ErlangException(ErlangErrorReasons.BadArithmetic),
            _ => -1
        };
    }

    private static BigInteger Subtract(BigInteger left, BigInteger right)
        => left.Sign < 0 ? left : BigInteger.Max(0, left - right);

    private static int Number(Term value)
        => value is Integer integer && integer.Value >= int.MinValue && integer.Value <= int.MaxValue
            ? (int)integer.Value : throw Invalid();

    private static ErlangException Invalid() => new(ErlangErrorReasons.FunctionClause);

    private static ErlangException TooLarge() => new(ErlangErrorReasons.SystemLimit);

    private ValueTask<Term> StringCall(string function, params Term[] values)
        => context.Runtime.Modules.Call(
            context,
            StringFloatNativeNames.Module,
            function,
            values
        );
}
