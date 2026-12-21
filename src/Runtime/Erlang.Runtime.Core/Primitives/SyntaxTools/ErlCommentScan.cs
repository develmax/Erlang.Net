// SPDX-License-Identifier: Apache-2.0
// Copyright 1997-2006 Richard Carlsson
// Copyright Ericsson AB 2009-2025. All Rights Reserved.
// Managed port of OTP-29.1.1 lib/syntax_tools/src/erl_comment_scan.erl.
// Upstream: https://github.com/erlang/otp/blob/OTP-29.1.1/lib/syntax_tools/src/erl_comment_scan.erl

namespace Erlang;

internal static partial class ErlCommentScan
{
    private const int MaximumCodePoint = 0x10ffff;

    private const string TrimFunction = "trim";
    private const string LeadingDirection = "leading";
    private const string SubtractOperator = "-";
    private const string AddOperator = "+";

    internal const string Module = "erl_comment_scan";
    private const string ScanLines = "scan_lines";
    private const string JoinLines = "join_lines";
    private const string String = "string";
    private const string File = "file";
    private const int TabWidth = 8;
    private const int WorkSlice = 1024;

    internal static void Register(ModuleRegistry registry) => registry.InstallPreloaded(target =>
    {
        target.RegisterReviewedManagedLibrary789(
            Module,
            ScanLines,
            1,
            (context, args) => Scan(context, args[0])
        );
        target.RegisterReviewedManagedLibrary789(
            Module,
            JoinLines,
            1,
            (context, args) => Join(context, args[0])
        );
        target.RegisterReviewedManagedLibrary789(
            Module,
            String,
            1,
            (context, args) => ScanString(context, args[0])
        );
        target.RegisterReviewedManagedLibrary789(
            Module,
            File,
            1,
            (context, args) => ReadFile(registry, context, args[0])
        );
    });

    private static async ValueTask<Term> ScanString(ProcessContext context, Term input)
    {
        Term scanned = await Scan(context, input);
        Term joined = await Join(context, scanned);

        return Reverse(joined);
    }

    private static async ValueTask<Term> Scan(ProcessContext context, Term input)
    {
        Term comments = Nil.Value;
        Term reversedText = Nil.Value;
        int line = 1;
        int column = 0;
        int margin = 0;
        int quote = 0;
        int steps = 0;
        var state = ScanState.Source;
        while (input is Cons cell)
        {
            if (++steps % WorkSlice == 0)
                await context.BumpReductionsAsync(WorkSlice);
            int value = AsCharacter(cell.Head);
            input = cell.Tail;
            if (value == '\\' && state is ScanState.Quoted or ScanState.Character && input is Cons escaped)
            {
                input = escaped.Tail;
                column += 2;
                if (state == ScanState.Character)
                {
                    margin = column;
                    state = ScanState.Source;
                }

                continue;
            }

            if (value is '\r' or '\n')
            {
                if (value == '\r' && input is Cons afterCr && AsCharacter(afterCr.Head) == '\n')
                    input = afterCr.Tail;
                if (state == ScanState.Comment)
                {
                    comments = await AddComment(
                        context,
                        line,
                        column,
                        margin,
                        reversedText,
                        comments
                    );
                    reversedText = Nil.Value;
                }

                if (state != ScanState.Quoted)
                    state = ScanState.Source;
                line++;
                column = 0;
                margin = 0;

                continue;
            }

            if (state == ScanState.Comment)
            {
                reversedText = new Cons(cell.Head, reversedText);

                continue;
            }

            if (state is ScanState.Quoted or ScanState.Character)
            {
                column = value == '\t' ? Tab(column) : column + 1;
                if (state == ScanState.Character || value == quote)
                {
                    state = ScanState.Source;
                    margin = column;
                }

                continue;
            }

            switch (value)
            {
                case ' ':
                    column++;
                    break;
                case '\t':
                    column = Tab(column);
                    break;
                case '%':
                    state = ScanState.Comment;
                    break;
                case '$':
                    column++;
                    state = ScanState.Character;
                    break;
                case '"' or '\'':
                    column++;
                    quote = value;
                    state = ScanState.Quoted;
                    break;
                default:
                    margin = ++column;
                    break;
            }
        }

        if (input is not Nil)
            throw Clause();

        return state == ScanState.Comment
            ? await AddComment(
                context,
                line,
                column,
                margin,
                reversedText,
                comments
            )
            : comments;
    }

    private static async ValueTask<Term> AddComment(
        ProcessContext context,
        int line,
        int column,
        int margin,
        Term reversedText,
        Term comments
    )
    {
        Term trimmed = await context.Runtime.Modules.Call(
            context,
            String,
            TrimFunction,
            reversedText,
            Term.A(LeadingDirection)
        );

        return new Cons(
            Term.Tuple(
                Term.I(line),
                Term.I(column + 1),
                Term.I(column - margin),
                Reverse(trimmed)
            ),
            comments
        );
    }

    private static async ValueTask<Term> Join(ProcessContext context, Term input)
    {
        if (input is Nil)
            return Nil.Value;
        if (input is not Cons { Head: TupleTerm { Items: [var line, var column, var indent, var text] } first, Tail: var remaining })
            throw Clause();

        Term groups = Nil.Value;
        Term lines = Term.List(text);
        int steps = 0;
        while (remaining is Cons cell)
        {
            if (++steps % WorkSlice == 0)
                await context.BumpReductionsAsync(WorkSlice);
            if (cell.Head is not TupleTerm { Items: [var nextLine, var nextColumn, var nextIndent, var nextText] })
                throw Clause();
            bool joins = line is Integer or FloatTerm
                && nextLine.Equals(ErlangOperatorValues.Binary(
                    SubtractOperator,
                    line,
                    Term.I(1),
                    context
                ))
                && nextColumn.Equals(column) && indent is Integer or FloatTerm
                && ErlangOperatorValues.Binary(
                    AddOperator,
                    indent,
                    Term.I(1),
                    context
                ).Equals(column);
            if (!joins)
            {
                groups = new Cons(Term.Tuple(
                    line,
                    column,
                    indent,
                    lines
                ), groups);
                lines = Nil.Value;
            }

            lines = new Cons(nextText, lines);
            line = nextLine;
            column = nextColumn;
            indent = nextIndent;
            remaining = cell.Tail;
        }

        if (remaining is not Nil)
            throw Clause();

        return Reverse(new Cons(Term.Tuple(
            line,
            column,
            indent,
            lines
        ), groups));
    }

    private static Term Reverse(Term items)
    {
        Term result = Nil.Value;
        while (items is Cons cell)
        {
            result = new Cons(cell.Head, result);
            items = cell.Tail;
        }

        return result;
    }

    private static int AsCharacter(Term value) =>
        value is Integer number && number.Value >= 0 && number.Value <= MaximumCodePoint ? (int)number.Value : -1;

    private static int Tab(int column) => column - (column % TabWidth) + TabWidth;

    private static ErlangException Clause() => new(ErlangErrorReasons.FunctionClause);

    private enum ScanState
    {
        Source,
        Character,
        Quoted,
        Comment
    }
}
