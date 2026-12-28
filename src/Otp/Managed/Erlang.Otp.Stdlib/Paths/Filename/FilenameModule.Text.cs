// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private Term FlatAt(
        Term value,
        string caller,
        int arity,
        int line
    )
    {
        if (value is Nil || IsBinary(value))
            return value;

        using var site = Site(caller, arity, line);

        return Flat(value);
    }

    private Term Flat(Term value)
    {
        if (IsBinary(value))
            return value;

        // OTP processes the tail first. This also keeps the original tail
        // argument in a failure inside a nested or improper list.
        var pending = new Stack<(Term Head, int Line)>();
        Term result = Nil.Value;
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            while (value is Cons cell)
            {
                int line = cell.Head switch
                {
                    Cons or Nil => L.FlattenList,
                    Atom => L.FlattenAtom,
                    _ => L.FlattenTail
                };
                pending.Push((cell.Head, line));
                value = cell.Tail;
            }

            if (value is Atom name)
                result = Cons.From(Cons.Items(Term.String(name.Name)), result);
            else if (value is not Nil)
                throw At(
                    A(ErlangErrorReasons.FunctionClause),
                    DoFlatten,
                    Term.List(value, result),
                    L.FlattenClause,
                    pending.Select(item => item.Line)
                );

            while (true)
            {
                if (!pending.TryPop(out var entry))
                    return result;
                if (entry.Line == L.FlattenTail)
                {
                    result = new Cons(entry.Head, result);
                    continue;
                }
                value = entry.Head;
                break;
            }
        }
    }

    private async ValueTask<Term> Encode(Term value, string caller, int line)
    {
        using var parent = Site(caller, 2, line);
        Term result;
        using (Site(ConvertName, 1, L.Encode))
        {
            Term flat = Flat(value);
            Term encoding = await Call(FileNameEncodingNames.Module, FileNameEncodingNames.Function);
            result = await Call(
                UnicodeNativeNames.Module,
                Characters,
                flat,
                A(UnicodeNativeNames.Module),
                encoding
            );
        }
        if (IsBinary(result))
            return result;
        if (result is TupleTerm { Items: [Atom { Name: Error }, _, _] })
            throw At(
                A(ErlangErrorReasons.BadArgument),
                ConvertName,
                Term.I(1),
                L.EncodeError
            );

        throw Unexpected(
            ConvertName,
            1,
            L.Encode,
            result
        );
    }

    private async ValueTask<Term> IsValid(Term value)
    {
        if (value is not (Cons or Nil or Atom))
            throw Clause(Validate, L.ValidateClause, value);
        bool latin = await Call(FileNameEncodingNames.Module, FileNameEncodingNames.Function) is Atom { Name: Latin1 };
        bool found = false;
        var pending = new Stack<Term>();
        pending.Push(value);
        while (pending.TryPop(out var item))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            switch (item)
            {
                case Cons pair:
                    pending.Push(pair.Tail);
                    pending.Push(pair.Head);
                    break;
                case Atom name:
                    pending.Push(Term.String(name.Name));
                    break;
                case Integer number:
                    var code = number.Value;
                    if (code < 1 || code > (latin ? byte.MaxValue : windows ? char.MaxValue : 0x10ffff)
                        || !windows && code >= 0xd800 && code <= 0xdfff)
                        return CoreModules.Boolean(false);
                    found = true;
                    break;
                case Nil:
                    break;
                default:
                    return CoreModules.Boolean(false);
            }
        }

        return CoreModules.Boolean(found);
    }
}
