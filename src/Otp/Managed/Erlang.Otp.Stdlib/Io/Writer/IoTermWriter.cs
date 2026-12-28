// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using W = Erlang.IoTermWriterNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoTermWriter(ProcessContext context)
{
    private const string Library = IoLibraryDependencies.Formatter;

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            foreach (var (function, arity) in W.Exports)
                target.RegisterReviewedManagedLibrary789(
                    Library,
                    function,
                    arity,
                    (caller, args) => new IoTermWriter(caller).Invoke(function, args)
                );
        });

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var entry = context.EnterSourceTailCall(Library, function);
        Term input = args[0];
        switch (function)
        {
            case W.Write:
                return await WriteTerm(input);
            case W.WriteAtom:
            case W.AtomLatin:
                return await WriteAtom(input, function == W.AtomLatin);
            case W.QuoteAtom:
                return Boolean(await Quote(input, args[1]));
            case W.WriteString:
            case W.UnicodeString:
            case W.LatinString:
            case W.EscapeString:
                return await WriteString(
                    input,
                    args.Count == 1 ? I('"') : args[1],
                    function switch
                    {
                        W.LatinString => W.AllowLatin,
                        W.EscapeString => W.EscapeUnicode,
                        _ => W.AllowUnicode
                    }
                );
            case W.WriteChar:
            case W.UnicodeChar:
            case W.LatinChar:
            case W.EscapeChar:
                return await WriteChar(input, function);
            case W.CharList:
            case W.LatinList:
            case W.DeepChars:
            case W.DeepLatin:
            case W.DeepUnicode:
            case W.PrintableLatin:
            case W.PrintableUnicode:
                return Boolean(await CharacterList(input, function));
            default:
                throw new ArgumentOutOfRangeException(nameof(function));
        }
    }

    private static Atom Boolean(bool value) => A(value ? W.True : W.False);

    private ValueTask<Term> Call(string module, string operation, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            operation,
            args
        );

    private static CollectionFrame Source(string function, int arity, int line)
        => new(
            Library,
            function,
            arity,
            line
        );

    private async ValueTask<bool> CharacterList(Term value, string function)
    {
        bool nested = function is W.DeepChars or W.DeepLatin or W.DeepUnicode;
        bool latin = function is W.LatinList or W.DeepLatin or W.PrintableLatin;
        bool printable = function is W.PrintableLatin or W.PrintableUnicode;
        var pending = new Stack<Term>();
        while (true)
        {
            await context.ReduceAsync();
            if (value is Nil)
            {
                if (pending.Count == 0)
                    return true;
                value = pending.Pop();
                continue;
            }
            if (value is not Cons cell)
                return false;
            value = cell.Tail;
            if (nested && cell.Head is Cons or Nil)
            {
                pending.Push(value);
                value = cell.Head;
                continue;
            }
            if (cell.Head is not Integer number || number.Value < 0 || number.Value > W.UnicodeMax)
                return false;
            int code = (int)number.Value;
            if (latin && code > W.LatinMax)
                return false;
            if (code is >= W.HighSurrogate and <= W.LowSurrogateEnd or > W.LastBmpCodePoint and < W.SupplementaryStart)
                return false;
            if (printable && code is < W.MinNonAscii
                && code is not (>= ' ' and <= '~' or '\n' or '\r' or '\t' or '\v' or '\b' or '\f' or 27))
                return false;
        }
    }
}
