// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using F = Erlang.ErlFeatureNames;
using N = Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlFeatureModule
{
    private ValueTask<Term> Format(string format, params Term[] arguments)
        => Call(
            IoLibraryDependencies.Formatter,
            N.Format,
            Term.String(format),
            List(arguments)
        );

    private ValueTask<Term> Write(string format, params Term[] arguments)
        => Call(
            IoLibraryDependencies.Formatter,
            N.Write,
            Term.String(format),
            List(arguments)
        );

    private async ValueTask<Term> Short(Term feature)
    {
        MapTerm info;
        using (Frame(F.Short, 1, 136))
            info = (MapTerm)await Info(feature);
        Term status = info.Get(A(N.Status));

        return await Format(
            N.SummaryFormat,
            info.Get(A(F.Short)),
            status,
            info.Get(status)
        );
    }

    private async ValueTask<Term> Long(Term feature)
    {
        MapTerm info;
        using (Frame(F.Long, 1, 147))
            info = (MapTerm)await Info(feature);
        var history = new List<Term>();

        async ValueTask Entry(Term status, Term label)
        {
            if (info.TryGet(status, out var release))
                history.Add(await Format(
                    N.StatusFormat,
                    label,
                    status,
                    release!
                ));
        }
        Term state = info.Get(A(N.Status));
        await Entry(state, Term.String(N.StatusCaption));
        if (state is Atom { Name: N.Permanent })
            await Entry(A(N.Approved), Nil.Value);
        if (state is Atom { Name: N.Approved or N.Permanent or N.Rejected })
            await Entry(A(N.Experimental), Nil.Value);
        Term words = info.Get(A(F.Keywords));
        Term keywordLine = words is Nil
            ? Nil.Value
            : await Format(N.KeywordsFormat, Term.String(N.KeywordsCaption), words);
        Term description = await WrapWords(info.Get(A(N.Description)));

        return List(
            await Format(N.HeadingFormat, feature, info.Get(A(F.Short))),
            await Format(N.TypeFormat, Term.String(N.TypeCaption), info.Get(A(N.Type))),
            await Format(N.TextFormat, Cons.From(history)),
            await Format(N.TextFormat, keywordLine),
            await Format(N.DescriptionFormat, description)
        );
    }

    private async ValueTask<Term> WrapWords(Term text)
    {
        var words = await Call(
            StringFloatNativeNames.Module,
            N.Tokens,
            text,
            Term.String(N.WordSeparator)
        );
        var result = new List<Term>();
        int column = 0;
        foreach (Term word in Cons.Items(words))
        {
            int width = Cons.Items(word).Count();
            if (column > 0)
            {
                bool split = column + width > N.MaxColumn;
                result.Add(Term.String(split ? N.Newline : N.WordSeparator));
                if (split)
                    column = 0;
            }
            result.Add(word);
            column += width + 1;
        }

        return Cons.From(result);
    }

    private async ValueTask<Term> Message(Term reason)
    {
        if (reason is not TupleTerm { Items: [Atom kind, var names] })
        {
            if (reason is TupleTerm { Items.Count: 2 })
                throw new CollectionFrame(
                    F.Module,
                    F.FormatError,
                    1,
                    387
                ).Case(context, reason);
            throw new CollectionFrame(
                F.Module,
                F.FormatError,
                1,
                379
            ).Clause(context, [reason]);
        }
        bool single = names is Cons { Tail: Nil };
        var format = kind.Name switch
        {
            N.InvalidFeatures => single ? N.UnknownFeature : N.UnknownFeatures,
            N.NotConfigurable => single ? N.FixedFeature : N.FixedFeatures,
            N.IncorrectFeatures => N.MixedFeatures,
            _ => throw new CollectionFrame(
                F.Module,
                F.FormatError,
                1,
                387
            ).Case(context, reason)
        };
        Term features;
        using (Frame(F.FormatError, 1, 400))
            features = await FormatNames(names);

        return await Write(format, features);
    }

    private async ValueTask<Term> FormatNames(Term features)
    {
        var prefix = new List<Term>();
        while (features is Cons { Tail: not Nil and not Cons { Tail: Nil } } cell)
        {
            await context.ReduceAsync();
            prefix.Add(cell.Head);
            features = cell.Tail;
        }
        using var recursive = prefix.Count > 0 ? Frame(N.FormatterClosure, 1, 384) : null;
        Term result = features switch
        {
            Cons { Head: var item, Tail: Nil } => await Write(N.SingleFeature, item),
            Cons { Head: var first, Tail: Cons { Head: var second, Tail: Nil } } => await Write(N.PairFeatures, first, second),
            _ => throw new CollectionFrame(
                F.Module,
                N.FormatterClosure,
                1,
                380
            ).Clause(context, [features])
        };
        for (int i = prefix.Count - 1; i >= 0; i--)
            result = await Write(N.MoreFeatures, prefix[i], result);

        return result;
    }

    private async ValueTask<Term> Describe(Term reason, Term stack)
    {
        var frame = new CollectionFrame(
            F.Module,
            F.FormatError,
            2,
            371
        );
        if (stack is not Cons { Head: TupleTerm { Items: [_, _, _, var info] } })
            throw frame.Clause(context, [reason, stack]);
        Term metadata;
        using (Frame(F.FormatError, 2, 372))
            metadata = await Call(
                ProplistModuleNames.Module,
                ProplistModuleNames.GetValue,
                A(N.ErrorInfo),
                info,
                new MapTerm([])
            );
        Term cause;
        using (Frame(F.FormatError, 2, 373))
            cause = await Call(
                ErlangModuleNames.Module,
                ErlangModuleNames.MapGet,
                A(N.Cause),
                metadata
            );
        Term message;
        using (Frame(F.FormatError, 2, 374))
            message = await Format(N.ReasonFormat, A(F.Module), reason);
        if (cause is not MapTerm details)
            throw new CollectionFrame(
                F.Module,
                F.FormatError,
                2,
                374
            ).Error(context, Tuple(A(ErlangErrorReasons.BadMap), cause));
        var fields = details.Entries.ToDictionary(item => item.Key, item => item.Value);
        fields[A(N.Reason)] = message;

        return new MapTerm(fields);
    }
}
