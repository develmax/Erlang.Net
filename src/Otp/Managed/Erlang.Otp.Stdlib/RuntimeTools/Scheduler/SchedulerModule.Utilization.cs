// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2018-2026. All Rights Reserved.
// Modified: lib/runtime_tools/src/scheduler.erl from OTP-29.2.1 ported to C#.
using static Erlang.SchedulerFunctionNames;
using static Erlang.Term;
using Source = Erlang.SchedulerSource;
using Stats = Erlang.RuntimeStatisticsNames;

namespace Erlang;

public static partial class SchedulerModule
{
    private static async ValueTask<Term> Calculate(ProcessContext context, Term first, Term second)
    {
        if (first is not TupleTerm { Items: [var leftKey, var left] }
            || second is not TupleTerm { Items: [var rightKey, var right] })
            throw Source.Clause(
                context,
                Utilization,
                Source.BinaryClause,
                first,
                second
            );
        if (!leftKey.Equals(rightKey))
        {
            if (leftKey is Atom { Name: Stats.SchedulerWallTime } && rightKey is Atom { Name: Stats.SchedulerWallTimeAll })
            {
                using var frame = Source.Binary(context, Source.FilterSecond);
                right = await RemoveIo(context, right);
            }
            else if (leftKey is Atom { Name: Stats.SchedulerWallTimeAll } && rightKey is Atom { Name: Stats.SchedulerWallTime })
            {
                using var frame = Source.Binary(context, Source.FilterFirst);
                left = await RemoveIo(context, left);
            }
            else
                throw Source.Clause(
                    context,
                    Utilization,
                    Source.BinaryClause,
                    first,
                    second
                );
        }

        Term differences;
        using (Source.Binary(context, Source.Generate))
            differences = await Differences(context, left, right);
        TupleTerm folded;
        using (Source.Binary(context, Source.Fold))
        {
            var fold = new FunctionTerm(2, static (execution, args) => Fold((ProcessContext)execution, (TupleTerm)args[0], (TupleTerm)args[1]));
            Term initial = Tuple(Nil.Value, Tuple(I(0), I(0), I(0)));
            folded = (TupleTerm)await Lists(
                context,
                ListModuleNames.FoldLeft,
                fold,
                initial,
                differences
            );
        }

        return await Summarize(context, folded.Items[0], (TupleTerm)folded.Items[1]);
    }

    private static ValueTask<Term> RemoveIo(ProcessContext context, Term rows)
    {
        var keep = new FunctionTerm(1, static (_, args) => ValueTask.FromResult(CoreModules.Boolean(
            args[0] is not TupleTerm { Items: [Atom { Name: Io }, _, _, _] })));

        return Lists(
            context,
            ListModuleNames.Filter,
            keep,
            rows
        );
    }

    // The two relaxed generators advance together. A non-matching pair is
    // skipped. Unequal lengths and improper tails expose both remainders.
    private static async ValueTask<Term> Differences(ProcessContext context, Term left, Term right)
    {
        var differences = new List<Term>();
        while (left is Cons a && right is Cons b)
        {
            await context.ReduceAsync();
            if (a.Head is TupleTerm { Items: [var tag, var id, var active0, var total0] }
                && b.Head is TupleTerm { Items: [var nextTag, var nextId, var active1, var total1] }
                && tag.Equals(nextTag) && id.Equals(nextId))
            {
                // All pending matching iterations share one return address.
                using var pending = differences.Count == 0 ? null : Source.Scope(
                    context,
                    Source.ZipFunction,
                    2,
                    Source.Generate
                );
                using var current = Source.Scope(
                    context,
                    Source.ZipFunction,
                    2,
                    Source.Subtract
                );
                var active = await Bif(
                    context,
                    ErlangOperators.Minus,
                    active1,
                    active0
                );
                var total = await Bif(
                    context,
                    ErlangOperators.Minus,
                    total1,
                    total0
                );
                differences.Add(Tuple(
                    tag,
                    id,
                    active,
                    total
                ));
            }
            left = a.Tail;
            right = b.Tail;
        }
        if (left is not Nil || right is not Nil)
        {
            using var pending = differences.Count == 0 ? null : Source.Scope(
                context,
                Source.ZipFunction,
                2,
                Source.Generate
            );
            using var current = Source.Scope(
                context,
                Source.ZipFunction,
                2,
                Source.Generate
            );

            throw context.CaptureSourceFailure(new ErlangException(Tuple(A(BadGenerators), Tuple(left, right))));
        }

        return Cons.From(differences);
    }

    private static async ValueTask<Term> Fold(ProcessContext context, TupleTerm diff, TupleTerm state)
    {
        var tag = diff.Items[0];
        var active = diff.Items[2];
        var elapsed = diff.Items[3];
        Term ratio;
        using (Source.Scope(
            context,
            Source.FoldFunction,
            2,
            Source.Ratio
        ))
            ratio = SafeDivide(context, active, elapsed);
        Term text;
        using (Source.Scope(
            context,
            Source.FoldFunction,
            2,
            Source.FormatRatio
        ))
            text = await Format(context, ratio);
        var rows = new Cons(Tuple(
            tag,
            diff.Items[1],
            ratio,
            text
        ), state.Items[0]);
        var totals = (TupleTerm)state.Items[1];
        using var frame = Source.Scope(
            context,
            Source.FoldFunction,
            2,
            Source.Add
        );
        if (tag is Atom { Name: Io })
            return Tuple(rows, totals);
        if (tag is not Atom { Name: Normal or Cpu })
            throw Source.Clause(
                context,
                Source.Accumulate,
                Source.AccClause,
                tag,
                active,
                elapsed,
                totals
            );
        using var sum = Source.Scope(
            context,
            Source.Accumulate,
            4,
            Source.Sum
        );

        return Tuple(
            rows,
            Tuple(
                await Bif(
                    context,
                    ErlangOperators.Plus,
                    active,
                    totals.Items[0]
                ),
                await Bif(
                    context,
                    ErlangOperators.Plus,
                    elapsed,
                    totals.Items[1]
                ),
                await Bif(
                    context,
                    ErlangOperators.Plus,
                    totals.Items[2],
                    I(1)
                )
            )
        );
    }

    private static async ValueTask<Term> Summarize(ProcessContext context, Term reversed, TupleTerm totals)
    {
        Term ratio;
        using (Source.Binary(context, Source.Total))
            ratio = SafeDivide(context, totals.Items[0], totals.Items[1]);
        Term rows;
        using (Source.Binary(context, Source.Reverse))
            rows = await Lists(context, ListModuleNames.Reverse, reversed);
        Term available;
        using (Source.Binary(context, Source.Available))
            available = await Info(context, ProcessorCapacityNames.Available);
        if (available is not Atom { Name: ProcessorCapacityNames.Unknown })
        {
            Term quota;
            using (Source.Binary(context, Source.Quota))
                quota = await Info(context, ProcessorCapacityNames.Quota);
            Term capacity = quota is Integer limit && limit.Value.Sign > 0
                ? await Bif(
                    context,
                    ErlangBasicBifNames.Minimum,
                    available,
                    quota
                )
                : available;
            Term weighted;
            using (Source.Binary(context, Source.Weight))
            {
                var scale = FloatOperation(
                    context,
                    ErlangOperators.Divide,
                    totals.Items[2],
                    capacity
                );
                weighted = FloatOperation(
                    context,
                    ErlangOperators.Multiply,
                    ratio,
                    scale
                );
            }
            using (Source.Binary(context, Source.FormatWeight))
                rows = new Cons(Tuple(A(Weighted), weighted, await Format(context, weighted)), rows);
        }
        using var frame = Source.Binary(context, Source.FormatTotal);

        return new Cons(Tuple(A(Total), ratio, await Format(context, ratio)), rows);
    }

    // The pinned image uses fconv, fdiv and fmul at these three sites.
    // Conversion and overflow failures belong to the current source frame.
    private static Term FloatOperation(
        ProcessContext context,
        string operation,
        Term left,
        Term right
    )
    {
        try
        {
            return CoreModules.Arithmetic(operation, left, right);
        }
        catch (ErlangException error)
        {
            throw context.CaptureSourceFailure(error);
        }
    }

    private static Term SafeDivide(ProcessContext context, Term numerator, Term denominator)
    {
        if (denominator.NumericEquals(I(0)))
            return new FloatTerm(0.0);
        using var frame = Source.Scope(
            context,
            Source.SafeDivide,
            2,
            Source.Divide
        );

        return FloatOperation(
            context,
            ErlangOperators.Divide,
            numerator,
            denominator
        );
    }

    private static async ValueTask<Term> Format(ProcessContext context, Term ratio)
    {
        using var frame = Source.Scope(
            context,
            Source.Percent,
            1,
            Source.Format
        );
        var number = FloatOperation(
            context,
            ErlangOperators.Multiply,
            ratio,
            I(PercentMultiplier)
        );
        var options = List(Tuple(A(ErlangFloatBifNames.Decimals), I(PercentPrecision)));
        var text = await Bif(
            context,
            ErlangFloatBifNames.ToList,
            number,
            options
        );

        return await Bif(
            context,
            ErlangOperators.Append,
            text,
            List(I(PercentSuffix))
        );
    }
}
