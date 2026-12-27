// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private async ValueTask<Term> CompilePart(Term part)
    {
        var input = WrapEscapes(part);
        var tokens = new List<Term>();
        var groups = new Stack<(List<Term> Prefix, List<Term> Choices, bool Nested)>();
        List<Term>? prefix = null, choices = null;
        bool nested = false;
        while (input is Cons token)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            input = token.Tail;
            var value = token.Head;
            if (choices is not null && (Is(value, ',') || Is(value, '}')))
            {
                choices.Add(Cons.From(tokens));
                tokens = [];
                if (Is(value, '}'))
                {
                    groups.Push((prefix!, choices, nested));
                    choices = prefix = null;
                    nested = false;
                    input = WrapEscapes(input);
                }
                continue;
            }
            if (Is(value, '{'))
            {
                nested = choices is not null;
                choices = [];
                prefix = tokens;
                tokens = [];
                continue;
            }
            if (Is(value, '*'))
            {
                bool pair = input is Cons next && Is(next.Head, '*');
                if (pair)
                    input = ((Cons)input).Tail;
                tokens.Add(A(input is Nil ? pair ? DoubleStar : Accept : Star));
                continue;
            }
            if (Is(value, '['))
            {
                using var site = F.Charset.Enter(context);
                var charset = await CharacterSet(input);
                if (charset is { } set)
                {
                    tokens.Add(set.Value);
                    input = set.Remaining;
                    continue;
                }
            }

            tokens.Add(Is(value, '?') ? A(Question) : Unescape(value));
        }

        if (choices is not null)
            throw new ErlangException(Term.Tuple(A(BadPattern), A(MissingDelimiter)));
        var result = Cons.From(tokens);
        while (groups.TryPop(out var group))
        {
            // Each choice shares the compiled suffix and choices are tried in reverse order.
            var alternatives = Cons.From(group.Choices.AsEnumerable().Reverse().Select(item => Append(item, result)));
            group.Prefix.Add(Term.Tuple(A(Alternative), alternatives));
            result = Cons.From(group.Prefix);
            if (group.Nested)
            {
                using var site = F.Alternatives.Enter(context);
                throw F.AltPart.Case(context, result);
            }
        }

        return result;
    }

    private async ValueTask<(Term Value, Term Remaining)?> CharacterSet(Term input)
    {
        var set = await Call(OrdsetCoreNames.Module, OrdsetCoreNames.New);
        if (input is Cons leading && Is(leading.Head, ']'))
        {
            set = await Add(leading.Head, set);
            input = leading.Tail;
        }
        while (input is Cons item)
        {
            if (item.Tail is Cons { Tail: Cons end } dash && Is(dash.Head, '-') && item.Head.CompareTo(end.Head) <= 0)
            {
                using var site = F.AddRange.Enter(context);
                Term current = end.Head;
                while (item.Head.CompareTo(current) <= 0)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    using var range = F.Range.Enter(context);
                    set = await Add(current, set);
                    current = current is Integer integer ? new Integer(integer.Value - 1)
                        : await Call(
                            ErlangModuleNames.Module,
                            Subtract,
                            current,
                            Term.I(1)
                        );
                }
                input = end.Tail;
            }
            else if (Is(item.Head, ']'))
            {
                var tree = await Call(GbSetsNames.Module, GbSetsNames.FromOrdset, set);

                return (Term.Tuple(A(OneOf), tree), item.Tail);
            }
            else
            {
                set = await Add(Unescape(item.Head), set);
                input = item.Tail;
            }
        }

        return null;

        ValueTask<Term> Add(Term value, Term values)
            => Call(
                OrdsetCoreNames.Module,
                OrdsetCoreNames.AddElement,
                value,
                values
            );
    }

    private static Term Unescape(Term value)
        => value is TupleTerm { Items: [Atom { Name: Escaped }, var escaped] } ? escaped : value;

    private async ValueTask<bool> Match(Term pattern, Term name)
    {
        var pending = new Stack<(Term Pattern, Term Text)>();
        var visited = new Dictionary<Term, HashSet<Term>>(ReferenceEqualityComparer.Instance);
        pending.Push((pattern, name));
        while (pending.TryPop(out var pair))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var (rest, text) = pair;
            if (!visited.TryGetValue(rest, out var names))
                visited[rest] = names = new HashSet<Term>(ReferenceEqualityComparer.Instance);
            if (!names.Add(text))
                continue;
            if (rest is not Cons token)
            {
                if (text is Nil)
                    return true;
                continue;
            }
            if (token.Tail is Nil)
            {
                if (token.Head is Atom { Name: Accept or DoubleStar })
                    return true;
                if (token.Head is TupleTerm { Items: [Atom { Name: Alternative }, var alternatives] })
                {
                    foreach (var choice in Cons.Items(alternatives).Reverse())
                        pending.Push((choice, text));
                    continue;
                }
            }
            if (token.Head is Atom { Name: Star })
            {
                if (text is Cons any)
                    pending.Push((rest, any.Tail));
                pending.Push((token.Tail, text));
                continue;
            }
            if (text is not Cons next)
                continue;
            bool accepted = token.Head switch
            {
                Atom { Name: Question } => true,
                TupleTerm { Items: [Atom { Name: OneOf }, var tree] }
                    => Yes(await Call(
                        GbSetsNames.Module,
                        GbSetsNames.IsElement,
                        next.Head,
                        tree
                    )),
                Integer digit => digit.Equals(next.Head),
                _ => false
            };
            if (accepted)
                pending.Push((token.Tail, next.Tail));
        }

        return false;
    }
}
