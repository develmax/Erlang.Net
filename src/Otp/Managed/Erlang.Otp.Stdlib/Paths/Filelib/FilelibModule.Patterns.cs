// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private async ValueTask<Term> Expand(string function, IReadOnlyList<Term> args)
    {
        var pattern = args[0];
        var cwd = Term.String(N.Dot);
        string backend = FileNameEncodingNames.Module;
        var frame = (function, args.Count) switch
        {
            (CompileWildcard, _) => IsList(pattern) ? F.Compile : throw F.CompileClause.Clause(context, args),
            (_, 1) => IsList(pattern) ? F.Pattern1 : throw F.WildcardClause1.Clause(context, args),
            (_, 2) when IsList(pattern) && args[1] is Atom => F.PatternBackend,
            (_, 2) when IsList(pattern) && IsList(args[1]) => F.Pattern2,
            (_, 2) => throw F.WildcardClause2.Clause(context, args),
            (_, 3) when IsList(pattern) && IsList(args[1]) && args[2] is Atom => F.Pattern3,
            _ => throw F.WildcardClause3.Clause(context, args)
        };
        if (args.Count > 1 && IsList(args[1]))
            cwd = args[1];
        if (args[^1] is Atom module)
            backend = module.Name;

        try
        {
            using var site = frame.Enter(context);
            (Term body, int prefix) result;
            using (function == CompileWildcard ? null : F.BuildPattern.Enter(context))
                result = await Compile(pattern, cwd);
            if (function == CompileWildcard)
                return Term.Tuple(A(Compiled), Term.Tuple(result.body, Term.I(result.prefix)));

            List<Term> files;
            using (F.WildFiles.Enter(context))
                files = await Traverse(result.body, backend);
            if (result.prefix != 0)
            {
                for (int i = 0; i < files.Count; i++)
                    files[i] = await Call(
                        ListModuleNames.Module,
                        ListModuleNames.NthTail,
                        Term.I(result.prefix),
                        files[i]
                    );
            }

            return await Call(ListModuleNames.Module, ListModuleNames.Sort, Cons.From(files));
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && error.Reason is TupleTerm { Items: [Atom { Name: BadPattern }, _] })
        {
            throw frame.Error(context, error.Reason);
        }
    }

    private async ValueTask<(Term, int)> Compile(Term pattern, Term cwd)
    {
        Term converted;
        using (F.EncodePattern.Enter(context))
            converted = ConvertEscapes(pattern);
        Term split;
        using (F.SplitPattern.Enter(context))
            split = await Name(N.Split, converted);
        if (split is not Cons first)
            throw F.SplitPattern.Error(context, Term.Tuple(A(ErlangErrorReasons.BadMatch), split));

        bool relative = await Name(N.Pathtype, first.Head) is Atom { Name: N.Relative };
        Term root = relative ? await PrepareBase(cwd) : first.Head;
        int prefix = 0;
        var components = new List<Term>();
        foreach (var part in Cons.Items(relative ? split : first.Tail))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            Term compiled;
            using ((components.Count == 0 ? F.BasePart : F.TailPart).Enter(context))
                compiled = await CompilePart(part);
            if (components.Count == 0 && Cons.Items(compiled).All(item => item is Integer))
            {
                if (relative && root.Equals(Term.String(N.Dot)))
                    root = compiled;
                else if (relative)
                {
                    var file = await Name(N.Join, Term.List(compiled));
                    root = await Name(N.Join, root, file);
                    prefix = Cons.Items(root).Count() - Cons.Items(file).Count();
                }
                else
                    root = await Name(N.Join, root, compiled);
            }
            else
            {
                if (relative)
                    prefix = Cons.Items(await PrepareBase(root)).Count();
                components.Add(compiled);
            }
            relative = false;
        }

        return components.Count == 0 ? (Term.Tuple(A(Literal), root), prefix)
            : (new Cons(root, Cons.From(components)), prefix);
    }

    private async ValueTask<Term> PrepareBase(Term path)
    {
        var withName = await Name(N.Join, path, Term.String(Placeholder));

        return Cons.From(Cons.Items(withName).SkipLast(1));
    }

    private Term ConvertEscapes(Term pattern)
    {
        var result = new List<Term>();
        var pending = new Queue<CollectionFrame>();
        CollectionFrame? previous = null;
        while (pattern is Cons cell)
        {
            var element = cell.Head;
            var site = Is(element, '@') ? F.EncodeAt : Is(element, '\\') ? F.EncodeSlash : F.EncodeChar;
            if (site != F.EncodeChar)
                result.Add(Term.I('@'));
            result.Add(site == F.EncodeSlash ? Term.I('e') : element);
            if (site != previous)
            {
                pending.Enqueue(site);
                if (pending.Count > context.Runtime.BacktraceDepth)
                    pending.Dequeue();
                previous = site;
            }
            pattern = cell.Tail;
        }
        if (pattern is Nil)
            return Cons.From(result);

        var frames = new Stack<IDisposable>();
        try
        {
            foreach (var pendingFrame in pending)
                frames.Push(pendingFrame.Enter(context));
            throw F.EscapeClause.Clause(context, [pattern]);
        }
        finally
        {
            while (frames.TryPop(out var caller))
                caller.Dispose();
        }
    }

    private static Term WrapEscapes(Term input)
    {
        var result = new List<Term>();
        while (input is Cons cell)
        {
            input = cell.Tail;
            if (Is(cell.Head, '@') && input is Cons next)
            {
                if (Is(next.Head, '@'))
                    input = next.Tail;
                else if (Is(next.Head, 'e'))
                {
                    if (next.Tail is not Cons escaped)
                        break;
                    result.Add(Term.Tuple(A(Escaped), escaped.Head));
                    input = escaped.Tail;
                    continue;
                }
            }
            result.Add(cell.Head);
        }

        return Cons.From(result);
    }
}
