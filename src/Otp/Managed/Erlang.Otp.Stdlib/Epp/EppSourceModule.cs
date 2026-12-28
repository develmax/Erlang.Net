// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/epp.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using E = Erlang.EppSourceNames;
using N = Erlang.EppSourceTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class EppSourceModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(string function, int arity)
                => target.RegisterReviewedManagedLibrary789(
                    E.Module,
                    function,
                    arity,
                    (caller, args) => new EppSourceModule(caller).Invoke(function, args)
                );

            Add(E.DefaultEncoding, 0);
            Add(E.EncodingText, 1);
            Add(E.BinaryEncoding, 1);
            Add(E.BinaryEncoding, 2);
            Add(E.Normalize, 1);
            Add(E.Restore, 1);
        });

    private static CollectionFrame Source(string function, int arity, int line)
        => new(
            E.Module,
            function,
            arity,
            line
        );

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var entry = context.EnterSourceTailCall(E.Module, function);

        return await Dispatch(function, args);
    }

    private ValueTask<Term> Dispatch(string function, IReadOnlyList<Term> args) => function switch
    {
        E.DefaultEncoding => ValueTask.FromResult<Term>(A(N.Utf8)),
        E.EncodingText => ValueTask.FromResult(EncodingText(args[0])),
        E.BinaryEncoding => ReadEncoding(args[0], args.Count == 1 ? Nil.Value : args[1]),
        E.Normalize => Normalize(args[0]),
        E.Restore => Restore(args[0]),
        _ => throw new ArgumentOutOfRangeException(nameof(function))
    };

    private Term EncodingText(Term encoding) => encoding switch
    {
        Atom { Name: N.Latin1 } => Term.String(N.LatinText),
        Atom { Name: N.Utf8 } => Term.String(N.UtfText),
        _ => throw Source(E.EncodingText, 1, 521).Clause(context, [encoding])
    };

    private async ValueTask<Term> Normalize(Term fields)
    {
        if (fields is Nil)
            return Tuple(A(N.Typed), Nil.Value);
        bool typed = false;
        Term reversed = Nil.Value;
        while (fields is Cons cell)
        {
            await context.ReduceAsync();
            Term item = cell.Head;
            if (item is TupleTerm { Items: [Atom { Name: N.TypedRecordField }, var field, _] })
            {
                typed = true;
                item = field;
            }
            reversed = new Cons(item, reversed);
            fields = cell.Tail;
        }
        if (fields is not Nil)
            throw Source(E.Normalize, 3, 763).Clause(context, [fields, reversed, A(typed ? N.True : N.False)]);
        if (!typed)
            return A(N.NotTyped);
        Term normalized;
        using (Source(E.Normalize, 3, 765).Enter(context))
            normalized = await context.Runtime.Modules.Call(
                context,
                ListModuleNames.Module,
                N.Reverse,
                [reversed]
            );

        return Tuple(A(N.Typed), normalized);
    }

    private async ValueTask<Term> Restore(Term forms)
    {
        var output = new List<Term>();
        var origins = new List<int>();
        while (forms is Cons cell)
        {
            await context.ReduceAsync();
            var head = cell.Head;
            forms = cell.Tail;
            if (head is TupleTerm
                {
                    Items: [Atom { Name: N.Attribute }, var position, Atom { Name: N.Record },
                        TupleTerm { Items: [var name, _] }]
                }
                && forms is Cons tail && RecordType(tail.Head, out var restored)
                && restored.Items[1].Equals(position)
                && ((TupleTerm)restored.Items[3]).Items[0].Equals(name))
            {
                output.Add(restored);
                forms = tail.Tail;
                origins.Add(781);
            }
            else if (RecordType(head, out var single))
            {
                output.Add(single);
                origins.Add(787);
            }
            else
            {
                output.Add(head);
                origins.Add(789);
            }
        }
        if (forms is not Nil)
        {
            var frames = new Stack<IDisposable>();
            try
            {
                int previous = 0;
                foreach (int line in origins.TakeLast(Math.Max(1, context.Runtime.BacktraceDepth)))
                {
                    if (line != previous)
                        frames.Push(Source(E.Restore, 1, line).Enter(context));
                    previous = line;
                }
                throw Source(E.Restore, 1, 775).Clause(context, [forms]);
            }
            finally
            {
                while (frames.Count > 0)
                    frames.Pop().Dispose();
            }
        }

        return Cons.From(output);
    }

    private static bool RecordType(Term form, out TupleTerm restored)
    {
        if (form is TupleTerm
            {
                Items: [Atom { Name: N.Attribute }, var position, Atom { Name: N.Type },
                    TupleTerm { Items: [TupleTerm { Items: [Atom { Name: N.Record }, var name] }, var fields, Nil] }]
            })
        {
            restored = Tuple(
                A(N.Attribute),
                position,
                A(N.Record),
                Tuple(name, fields)
            );

            return true;
        }
        restored = null!;

        return false;
    }
}
