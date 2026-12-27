// OTP 29.2.1 lib/stdlib/src/erl_internal.erl. Copyright Ericsson AB.
// See licenses/OTP-LICENSE.txt and the retained source.
using N = Erlang.ErlInternalNames;

namespace Erlang;

internal static partial class ErlInternalModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (var name in names)
                    target.RegisterReviewedManagedLibrary789(
                        N.Module,
                        name,
                        arity,
                        (context, args) => Invoke(context, name, args)
                    );
            }

            Add(1, N.AddPredefinedFunctions);
            Add(2, N.Bif, N.GuardBif);
            Add(
                2,
                N.NewTypeTest,
                N.OldTypeTest,
                N.TypeTest,
                N.IsType
            );
            Add(
                2,
                N.ArithOp,
                N.BoolOp,
                N.CompOp,
                N.ListOp,
                N.SendOp,
                N.OpType
            );
            Add(3, N.Bif);
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string kind, IReadOnlyList<Term> args)
    {
        if (kind == N.AddPredefinedFunctions)
            return await Predefined(context, args[0]);
        if (args[^2] is not Atom function || args[^1] is not Integer number || args.Count == 3 && args[0] is not Atom)
        {
            if (kind == N.IsType)
                return CoreModules.Boolean(false);
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
        if (args.Count == 3 && args[0] is not Atom { Name: N.Erlang })
            return CoreModules.Boolean(false);
        string name = function.Name;
        int arity = number.Value >= 0 && number.Value <= int.MaxValue ? (int)number.Value : -1;
        if (kind == N.OpType)
        {
            foreach (var op in new[] { N.ArithOp, N.BoolOp, N.CompOp, N.ListOp, N.SendOp })
                if (Matches(op, name, arity))
                    return Term.A(op[..^3]);
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }

        return CoreModules.Boolean(kind switch
        {
            N.TypeTest => Matches(N.NewTypeTest, name, arity) || Matches(N.OldTypeTest, name, arity),
            N.GuardBif => Matches(N.GuardBif, name, arity) || Matches(N.NewTypeTest, name, arity),
            _ => Matches(kind, name, arity)
        });
    }

    private static Term Node(string tag, params Term[] values)
        => Term.Tuple([Term.A(tag), Term.I(0), .. values]);

    private static Term AtomNode(string name) => Node(N.Atom, Term.A(name));

    private static Term Clause(Term args, Term expression)
        => Node(
            N.Clause,
            args,
            Nil.Value,
            Term.List(expression)
        );

    private static Term AbstractList(List<TupleTerm> entries)
    {
        Term result = Node(N.Nil);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var pair = entries[i].Items;
            var value = Term.List(Node(N.Atom, pair[0]), Node(N.Integer, pair[1]));
            result = Node(N.Cons, Node(N.Tuple, value), result);
        }

        return result;
    }

    private static async ValueTask AddOptional(ProcessContext context, Term value, List<TupleTerm> entries)
    {
        int start = entries.Count;
        while (value is Cons cell)
        {
            await context.ReduceAsync();
            if (cell.Head is not TupleTerm { Items.Count: 2 } pair || pair.Items[0] is not Atom
                || pair.Items[1] is not Integer arity || arity.Value < 0)
                break;
            entries.Add(pair);
            value = cell.Tail;
        }
        if (value is not Nil)
            entries.RemoveRange(start, entries.Count - start);
    }

    private static async ValueTask<Term> Predefined(ProcessContext context, Term forms)
    {
        var result = new List<Term>();
        var callbacks = new List<TupleTerm>();
        var optional = new List<TupleTerm>();
        Term? module = null;
        bool hasCallback = false;
        while (forms is Cons cell)
        {
            await context.ReduceAsync();
            result.Add(cell.Head);
            forms = cell.Tail;
            if (cell.Head is not TupleTerm { Items.Count: 4 } attr || attr.Items[0] is not Atom { Name: N.Attribute })
                continue;
            var value = attr.Items[3];
            switch (attr.Items[2])
            {
                case Atom { Name: N.ModuleAttribute }:
                    module ??= value;
                    break;
                case Atom { Name: N.Callback }:
                    hasCallback = true;
                    if (value is TupleTerm { Items.Count: 2 } spec && spec.Items[0] is TupleTerm { Items.Count: 2 } pair)
                        callbacks.Add(pair);
                    break;
                case Atom { Name: N.OptionalCallbacks }:
                    await AddOptional(context, value, optional);
                    break;
            }
        }
        if (forms is not Nil)
            throw new ErlangException(Term.Tuple(Term.A(N.BadGenerator), forms));
        if (module is null)
            throw new ErlangException(Term.Tuple(Term.A(N.Badmatch), CoreModules.Boolean(false)));

        var exports = new List<Term>();
        int offset = result.Count;

        void Define(string name, int arity, params Term[] clauses)
        {
            exports.Add(Term.Tuple(Term.A(name), Term.I(arity)));
            result.Add(Node(
                N.Function,
                Term.A(name),
                Term.I(arity),
                Term.List(clauses)
            ));
        }

        if (hasCallback)
            Define(
                N.BehaviourInfo,
                1,
                Clause(Term.List(AtomNode(N.Callbacks)), AbstractList(callbacks)),
                Clause(Term.List(AtomNode(N.OptionalCallbacks)), AbstractList(optional))
            );
        Term mod = Node(N.Atom, module);
        Term x = Node(N.Var, Term.A(N.Variable));
        Term remote = Node(N.Remote, AtomNode(N.Erlang), AtomNode(N.GetModuleInfo));
        Define(N.ModuleInfo, 0, Clause(Nil.Value, Node(N.Call, remote, Term.List(mod))));
        Define(N.ModuleInfo, 1, Clause(Term.List(x), Node(N.Call, remote, Term.List(mod, x))));
        result.Insert(offset, Node(N.Attribute, Term.A(N.Export), Cons.From(exports)));

        return Cons.From(result);
    }
}
