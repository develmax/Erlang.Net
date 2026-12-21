// SPDX-License-Identifier: Apache-2.0
// Copyright 1997-2006 Richard Carlsson
// Copyright Ericsson AB 2009-2025. All Rights Reserved.
// OTP-29.1.1 erl_comment_scan:file/1 and relevant epp.erl encoding reader.
// epp.erl portions: Copyright Ericsson AB 1996-2026. All Rights Reserved.
// https://github.com/erlang/otp/blob/OTP-29.1.1/lib/stdlib/src/epp.erl

namespace Erlang;

internal static partial class ErlCommentScan
{
    private const int EncodingDeclarationLines = 2;
    private const int ConversionArity = 2;
    private const string ExitTag = "EXIT";
    private const int BadFilenamePrintDepth = 25;
    private const string ErrorAtom = "error";
    private const string SuccessAtom = "ok";
    private const string CaseClauseReason = "case_clause";
    private const string ErrorLogger = "error_logger";
    private const string ErrorMessage = "error_msg";
    private const string ReadOperation = "read";
    private const string ReadFileFunction = "read_file";
    private const string BadFilenameFormat = "erl_comment_scan: bad filename: `~tP'.\n";
    private const string ReadErrorFormat = "erl_comment_scan: error reading file `~ts'.\n";

    private static async ValueTask<Term> ReadFile(ModuleRegistry registry, ProcessContext context, Term input)
    {
        Term path = input;
        while (path is Cons { Head: Integer character, Tail: var rest } && character.Value > 0)
        {
            path = rest;
        }

        if (path is not Nil)
        {
            await Report(
                registry,
                context,
                BadFilenameFormat,
                Term.List(path, Term.I(BadFilenamePrintDepth))
            );
            throw new ErlangException(Term.A(ErrorAtom), ErlangExceptionClasses.Exit);
        }

        Term read;
        try
        {
            read = await registry.Call(
                context,
                File,
                ReadFileFunction,
                input
            );
        }
        catch (ErlangException failure)
        {
            await Report(
                registry,
                context,
                ReadErrorFormat,
                Term.List(input)
            );
            if (failure.ExceptionClass == ErlangExceptionClasses.Throw)
                throw;

            Term reason = failure.ExceptionClass == ErlangExceptionClasses.Error
                ? Term.Tuple(failure.Reason, failure.StackTraceTerm ?? Nil.Value)
                : failure.Reason;
            throw new ErlangException(reason, ErlangExceptionClasses.Exit);
        }

        if (read is TupleTerm { Items: [Atom { Name: ErrorAtom }, var fileError] })
        {
            await Report(
                registry,
                context,
                ReadErrorFormat,
                Term.List(input)
            );
            throw new ErlangException(Term.Tuple(Term.A(ReadOperation), fileError), ErlangExceptionClasses.Exit);
        }

        if (read is not TupleTerm { Items: [Atom { Name: SuccessAtom }, BitString { IsBinary: true } bytes] })
            throw new ErlangException(Term.Tuple(Term.A(CaseClauseReason), read));

        string? declared = ReadDeclaredEncoding(bytes.ByteSpan);
        _ = UnicodeNative.TryCapture(
            registry,
            UnicodeNativeNames.Module,
            UnicodeNativeNames.ToList,
            ConversionArity,
            out var convert
        );
        Term decoded = await ConvertFile(
            convert,
            context,
            bytes,
            declared ?? UnicodeNativeNames.Utf8
        );
        if (decoded is Cons or Nil)
            return await ScanString(context, decoded);
        if (declared is null)
        {
            Term fallback = await ConvertFile(
                convert,
                context,
                bytes,
                UnicodeNativeNames.Latin1
            );
            if (fallback is Cons or Nil)
                return await ScanString(context, fallback);
        }

        await Report(
            registry,
            context,
            ReadErrorFormat,
            Term.List(input)
        );
        throw new ErlangException(decoded, ErlangExceptionClasses.Exit);
    }

    private static async ValueTask<Term> ConvertFile(
        ErlangFunction convert,
        ProcessContext context,
        Term bytes,
        string encoding
    )
    {
        try
        {
            return await convert(context, [bytes, Term.A(encoding)]);
        }
        catch (ErlangException failure)
        {
            if (failure.ExceptionClass == ErlangExceptionClasses.Throw)
                return failure.Reason;

            return Term.Tuple(
                Term.A(ExitTag),
                failure.ExceptionClass == ErlangExceptionClasses.Error
                ? Term.Tuple(failure.Reason, failure.StackTraceTerm ?? Nil.Value)
                : failure.Reason
            );
        }
    }

    private static async ValueTask Report(
        ModuleRegistry registry,
        ProcessContext context,
        string format,
        Term args
    )
    {
        _ = await registry.Call(
            context,
            ErrorLogger,
            ErrorMessage,
            Term.String(format),
            args
        );
    }

    // epp:read_encoding_from_binary/1 searches comments in the first two LF
    // lines, recognizes the case-sensitive keyword and tolerates ASCII space.
    private static string? ReadDeclaredEncoding(ReadOnlySpan<byte> input)
    {
        bool inComment = false;
        int lines = 0;
        int cursor = 0;
        while (cursor < input.Length && lines < EncodingDeclarationLines)
        {
            byte current = input[cursor++];
            if (current == '\n')
            {
                inComment = false;
                lines++;
            }
            else if (!inComment)
            {
                inComment = current == '%';
            }
            else if (current == 'c' && input[cursor..].StartsWith("oding"u8))
            {
                cursor += "oding"u8.Length;
                while (cursor < input.Length && input[cursor] == ' ')
                    cursor++;
                if (cursor == input.Length || input[cursor] is not ((byte)':' or (byte)'='))
                    continue;
                cursor++;
                while (cursor < input.Length && input[cursor] == ' ')
                    cursor++;
                var first = ReadEncodingPart(input, ref cursor);
                if (cursor == input.Length || input[cursor++] != '-')
                    return null;
                var second = ReadEncodingPart(input, ref cursor);
                if (EqualsAsciiIgnoreCase(first, "latin"u8) && second.SequenceEqual("1"u8))
                    return UnicodeNativeNames.Latin1;
                if (EqualsAsciiIgnoreCase(first, "utf"u8) && second.SequenceEqual("8"u8))
                    return UnicodeNativeNames.Utf8;

                return null;
            }
        }

        return null;
    }

    private static ReadOnlySpan<byte> ReadEncodingPart(ReadOnlySpan<byte> input, ref int cursor)
    {
        int start = cursor;
        while (cursor < input.Length && input[cursor] is >= (byte)'a' and <= (byte)'z'
            or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9')
        {
            cursor++;
        }

        return input[start..cursor];
    }

    private static bool EqualsAsciiIgnoreCase(ReadOnlySpan<byte> input, ReadOnlySpan<byte> lower)
    {
        if (input.Length != lower.Length)
            return false;
        for (int i = 0; i < input.Length; i++)
        {
            byte item = input[i] is >= (byte)'A' and <= (byte)'Z' ? (byte)(input[i] + ('a' - 'A')) : input[i];
            if (item != lower[i])
                return false;
        }

        return true;
    }
}
