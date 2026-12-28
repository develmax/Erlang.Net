// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/epp.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using E = Erlang.EppSourceNames;
using N = Erlang.EppSourceTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class EppSourceModule
{
    private async ValueTask<Term> ReadEncoding(Term input, Term options)
    {
        Term comment;
        using (Source(E.BinaryEncoding, 2, 622).Enter(context))
            comment = await context.Runtime.Modules.Call(
                context,
                ProplistModuleNames.Module,
                ProplistModuleNames.GetValue,
                [A(N.InComment), options, A(N.True)]
            );
        using var frame = Source(E.BinaryEncoding, 2, 624).Enter(context);
        if (comment is not Atom { Name: N.True or N.False })
            throw Source(N.NewLine, 4, 672).Clause(context, [input, Reader(context, 0), I(0), comment]);
        bool restricted = comment is Atom { Name: N.True };
        if (input is not BitString { IsBinary: true } bytes)
        {
            var site = restricted ? Source(N.Comment, 4, 679) : Source(N.Coding, 4, 689);

            throw site.Clause(context, [input, Reader(context, 0), I(0), comment]);
        }

        // Unlike the file reader, read_encoding_from_binary starts with
        // the entire input. Only the first two lines are eligible.
        int position = 0;
        int lines = 0;
        bool scanning = !restricted;
        while (position < bytes.ByteSpan.Length && lines < 2)
        {
            await context.ReduceAsync();
            byte current = bytes.ByteSpan[position++];
            if (current == '\n')
            {
                lines++;
                scanning = !restricted;
                continue;
            }
            if (!scanning)
            {
                scanning = current == '%';
                continue;
            }
            if (current != N.Marker[0] || !Matches(bytes, position - 1))
                continue;
            position += N.Marker.Length - 1;
            while (position < bytes.ByteSpan.Length && bytes.ByteSpan[position] == ' ')
            {
                await context.ReduceAsync();
                position++;
            }
            if (position >= bytes.ByteSpan.Length || bytes.ByteSpan[position] is not ((byte)':' or (byte)'='))
                continue;
            position++;
            while (position < bytes.ByteSpan.Length && bytes.ByteSpan[position] == ' ')
            {
                await context.ReduceAsync();
                position++;
            }

            // An unknown encoding after a valid separator stops the search.
            return await EncodingName(bytes, position);
        }

        return A(N.None);
    }

    private static bool Matches(BitString bytes, int offset)
    {
        if (N.Marker.Length > bytes.ByteSpan.Length - offset)
            return false;
        for (int index = 0; index < N.Marker.Length; index++)
            if (bytes.ByteSpan[offset + index] != N.Marker[index])
                return false;

        return true;
    }

    private async ValueTask<Term> EncodingName(BitString bytes, int position)
    {
        async ValueTask<Term> Word()
        {
            Term reverse = Nil.Value;
            while (position < bytes.ByteSpan.Length)
            {
                int current = bytes.ByteSpan[position];
                if (current is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'))
                    break;
                await context.ReduceAsync();
                reverse = new Cons(I(current), reverse);
                position++;
            }
            var lower = await context.Runtime.Modules.Call(
                context,
                StringFloatNativeNames.Module,
                N.LowerCase,
                [reverse]
            );
            var chars = await context.Runtime.Modules.Call(
                context,
                UnicodeNativeNames.Module,
                N.Characters,
                [lower]
            );

            return await context.Runtime.Modules.Call(
                context,
                ListModuleNames.Module,
                N.Reverse,
                [chars]
            );
        }
        var format = await Word();
        if (position == bytes.ByteSpan.Length || bytes.ByteSpan[position++] != '-')
            return A(N.None);
        var version = await Word();
        if (format.Equals(Term.String(N.Latin)) && version.Equals(Term.String(N.LatinNumber)))
            return A(N.Latin1);
        if (format.Equals(Term.String(N.Utf)) && version.Equals(Term.String(N.UtfNumber)))
            return A(N.Utf8);

        return A(N.None);
    }

    // Malformed arguments expose fake_reader/1 as a function value in
    // the clause stack. Preserve its capture and release identity.
    private static FunctionTerm Reader(ProcessContext caller, int count)
        => DirectOtpClosure.Create(
            caller,
            E.Module,
            N.Reader,
            N.Identity,
            [I(count)],
            static (current, args) =>
            {
                int previous = (int)((Integer)args[0]).Value;
                if (previous == N.ReaderLimit)
                    throw new ErlangException(A(N.No), ErlangExceptionClasses.Throw);

                return ValueTask.FromResult<Term>(Tuple(new BitString([]), Reader(current, previous + 1)));
            },
            N.ReaderIndex,
            0
        );
}
