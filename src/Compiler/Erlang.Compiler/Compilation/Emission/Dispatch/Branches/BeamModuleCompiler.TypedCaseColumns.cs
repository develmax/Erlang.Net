using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A joined argument can select either a scalar column or a tagged
        // pair. Keep the selector for case_clause until its last failing test.
        // Nested cases can then reuse the dead head and tail registers.
        private bool TryEmitTypedCaseColumns(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || !CanUseEntryTypeFacts() || !CanEmitClosedTryTuple(function))
            {
                return false;
            }

            var results = new Dictionary<Term, int>();
            var shared = new Dictionary<Term, int>();
            var exits = new List<(Expr.Case Decision, int Target, int Register)>();
            var atoms = new Dictionary<Atom, PrefixDispatch>();
            var pairs = new Dictionary<Atom, PrefixDispatch>();
            Expr.Case? single = null;
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable item] }
                    || IsWildcard(item) || SkipIgnoredLiterals(row.Body) is not Expr.Case decision)
                {
                    return false;
                }

                if (pattern is Erlang.Pattern.Variable scope && function.Clauses.Count == 1
                    && DistinctBindings(scope, item) && decision.Value is Expr.Variable input && input.Name == scope.Name
                    && decision.Clauses is [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.Case inner
                    }] && Plan(inner, item, null) is { } column)
                {
                    atoms.Add(key, column);
                    single = decision;
                }
                else if (pattern is Erlang.Pattern.Literal { Value: Atom plain }
                    && Plan(decision, item, null) is { } direct && atoms.TryAdd(plain, direct))
                {
                    continue;
                }
                else if (pattern is Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field
                ]
                } && DistinctBindings(field, item) && Plan(decision, field, item) is { } nested && pairs.TryAdd(tag, nested))
                {
                    continue;
                }
                else
                {
                    return false;
                }
            }

            if (atoms.Count == 0 || single is null && pairs.Count == 0 || ReadAtomOrTupleEntryType(function, 0) == 0
                || pairs.Count > 1 && ReadForwardedKeyShape(function, 0, requireTaggedPair: true) != (AtomTypeBits | TupleTypeBits))
            {
                return false;
            }

            foreach (var result in results.Where(entry => entry.Value > 1))
            {
                shared.Add(result.Key, Label());
            }

            if (single is not null)
            {
                int miss = Label();
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                var scalar = atoms.Single();
                owner.LiteralOperand(scalar.Key);
                scalar.Value.Emit(1);
                exits.Add((single, miss, 0));
            }
            else
            {
                int plain = Label();
                owner.Op(IsTuple, LabelTag, plain);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                if (pairs.Count == 1)
                {
                    var pair = pairs.Single();
                    owner.Op(IsTaggedTuple, LabelTag, failure);
                    owner.EmitTypedRegister(0, TupleTypeBits);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.LiteralOperand(pair.Key);
                    owner.EmitTuplePart(0, 1, 0);
                    pair.Value.Emit(0);
                }
                else
                {
                    owner.EmitTuplePart(0, 0, 2);
                    owner.EmitTuplePart(0, 1, 3);
                    Select(pairs, 2, 3);
                }

                Mark(plain);
                Select(atoms, 0, 1);
            }

            foreach (var exit in exits)
            {
                Mark(exit.Target);
                if (CaseSourceLocation(exit.Decision) is { } at && at != owner.lastEmittedLine)
                {
                    owner.EmitLine(at);
                }

                owner.Op(CaseEnd, XRegisterTag, exit.Register);
            }

            return true;

            void Select(Dictionary<Atom, PrefixDispatch> columns, int selector, int argument)
            {
                if (columns.Count == 1)
                {
                    var only = columns.Single();
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.EmitTypedRegister(selector, AtomTypeBits);
                    owner.LiteralOperand(only.Key);
                    only.Value.Emit(argument);

                    return;
                }

                var labels = columns.OrderByDescending(pair => pair.Key, AtomDispatchOrder)
                    .Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
                owner.EmitMembershipSelect(
                    selector,
                    failure,
                    labels.Reverse().Select(row => ((Term)row.Key, row.Target)),
                    AtomTypeBits
                );
                foreach (var target in labels)
                {
                    Mark(target.Target);
                    target.Value.Emit(argument);
                }
            }

            PrefixDispatch? Plan(Expr.Case test, Erlang.Pattern.Variable input, Erlang.Pattern.Variable? next)
            {
                if (test.Value is not Expr.Variable selector || input.Name != selector.Name)
                {
                    return null;
                }

                var values = new Dictionary<Term, PrefixDispatch>();
                foreach (var branch in test.Clauses)
                {
                    if (branch is not { Guard: null, Patterns: [var pattern] }
                        || ReadClosedListPattern(pattern) is not { } key || key is not (Cons or Nil) || values.ContainsKey(key))
                    {
                        return null;
                    }

                    if (next is not null && branch.Body is Expr.Case inner && Plan(inner, next, null) is { } plan)
                    {
                        values.Add(key, new(plan.Labels, _ => plan.Emit(1)));
                    }
                    else if (TryFoldSourceConstant(branch.Body, out var literal))
                    {
                        results[literal] = results.GetValueOrDefault(literal) + 1;
                        values.Add(
                            key,
                            new(
                                0,
                                _ =>
                        {
                            if (shared.TryGetValue(literal, out int target))
                            {
                                if (--results[literal] > 0)
                                {
                                    owner.Op(Jump, LabelTag, target);

                                    return;
                                }

                                Mark(target);
                            }

                            owner.EmitLiteralReturn(literal);
                        }
                            )
                        );
                    }
                    else
                    {
                        return null;
                    }
                }

                int miss = 0;
                bool preserveFirst = next is not null && function.Clauses.Count(row =>
                    row.Patterns[0] is Erlang.Pattern.Tuple) == 1;
                if (values.Count == 0 || PlanPrefixDispatch(
                    values,
                    preserveFirst ? 2 : 0,
                    () => miss,
                    root: false,
                    tail: preserveFirst ? 3 : 2
                ) is not { } split)
                {
                    return null;
                }

                return new(split.Labels + 1, register =>
                {
                    miss = Label();
                    split.Emit(register);
                    exits.Add((test, miss, register));
                });
            }
        }
    }
}
