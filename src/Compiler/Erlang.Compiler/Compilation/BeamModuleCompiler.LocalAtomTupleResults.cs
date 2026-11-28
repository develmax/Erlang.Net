namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private const int LocalAtomOrTupleType = AtomTypeBits | TupleTypeBits;

    private int? ReadLocalAtomTupleClauses(IReadOnlyList<Clause> clauses)
    {
        int result = 0;
        foreach (Clause clause in clauses)
        {
            if (ReadLocalAtomTupleResult(clause.Body) is not int type)
            {
                return null;
            }

            result |= type;
        }

        return result;
    }

    private int? ReadLocalAtomTupleResult(Expr expression) => expression switch
    {
        Expr.Literal { Value: Atom } => AtomTypeBits,
        Expr.Tuple or Expr.Literal { Value: TupleTerm } => TupleTypeBits,
        Expr.Sequence { Items.Count: > 0 } sequence => ReadLocalAtomTupleResult(sequence.Items[^1]),
        Expr.Block block => ReadLocalAtomTupleResult(block.Body),
        Expr.Match match => ReadLocalAtomTupleResult(match.Value),
        Expr.Case decision => ReadLocalAtomTupleClauses(decision.Clauses),
        Expr.If decision => ReadLocalAtomTupleClauses(decision.Clauses),
        Expr.Call call when IsKnownNonreturningLocalResult(call) => 0,
        _ => null
    };

    private sealed partial class GeneralEmitter
    {
        private const int MaximumCaseResultContexts = 256;

        [Flags]
        private enum CaseResultKind
        {
            None = 0,
            ExpectedAtom = 1,
            Tuple = 2,
            Unknown = 4
        }

        private bool HasClosedLocalAtomTupleResult(Expr.Call selector, Atom alternative)
        {
            const CaseResultKind closed = CaseResultKind.ExpectedAtom | CaseResultKind.Tuple;
            var pending = new Stack<(Expr Body, IReadOnlyDictionary<string, CaseResultKind> Arguments)>();
            var visited = new HashSet<(string Function, string Arguments)>();
            var empty = new Dictionary<string, CaseResultKind>(StringComparer.Ordinal);
            if (!FollowLocalCall(selector, empty))
            {
                return false;
            }

            CaseResultKind returned = CaseResultKind.None;
            while (pending.TryPop(out var path))
            {
                switch (path.Body)
                {
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push((sequence.Items[^1], path.Arguments));
                        break;
                    case Expr.Block block:
                        pending.Push((block.Body, path.Arguments));
                        break;
                    case Expr.Match match:
                        pending.Push((match.Value, path.Arguments));
                        break;
                    case Expr.Case decision:
                        PushBranches(decision.Clauses, path.Arguments);
                        break;
                    case Expr.If decision:
                        PushBranches(decision.Clauses, path.Arguments);
                        break;
                    case Expr.Call call:
                        if (!owner.IsKnownNonreturningLocalResult(call) && !FollowLocalCall(call, path.Arguments))
                        {
                            return false;
                        }

                        break;
                    default:
                        returned |= KindOf(path.Body, path.Arguments);
                        if ((returned & CaseResultKind.Unknown) != 0)
                        {
                            return false;
                        }

                        break;
                }
            }

            return returned == closed;

            bool FollowLocalCall(Expr.Call call, IReadOnlyDictionary<string, CaseResultKind> bindings)
            {
                var signature = (call.Function, call.Arguments.Count);
                if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative(signature)
                    || !localFunctions.TryGetValue(signature, out var definition))
                {
                    return false;
                }

                // Arguments are abstracted without following calls inside
                // them. Only actual tail delegation enters the worklist.
                var arguments = call.Arguments.Select(value => KindOf(value, bindings)).ToArray();
                string key = string.Concat(arguments.Select(kind => (char)('0' + (int)kind)));
                if (!visited.Add((call.Function, key)))
                {
                    return true;
                }

                if (visited.Count > MaximumCaseResultContexts)
                {
                    return false;
                }

                foreach (Clause clause in definition.Clauses)
                {
                    var bound = new Dictionary<string, CaseResultKind>(StringComparer.Ordinal);
                    for (int index = 0; index < clause.Patterns.Count; index++)
                    {
                        if (clause.Patterns[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable
                            && !bound.TryAdd(variable.Name, arguments[index]))
                        {
                            bound[variable.Name] |= arguments[index];
                        }
                    }

                    pending.Push((clause.Body, bound));
                }

                return true;
            }

            void PushBranches(IReadOnlyList<Clause> clauses, IReadOnlyDictionary<string, CaseResultKind> bindings)
            {
                foreach (Clause clause in clauses)
                {
                    pending.Push((clause.Body, bindings));
                }
            }

            CaseResultKind KindOf(Expr expression, IReadOnlyDictionary<string, CaseResultKind> bindings) => expression switch
            {
                Expr.Literal { Value: Atom atom } when atom.Equals(alternative) => CaseResultKind.ExpectedAtom,
                Expr.Tuple or Expr.RecordConstruction or Expr.Literal { Value: TupleTerm } => CaseResultKind.Tuple,
                Expr.Variable variable => bindings.GetValueOrDefault(variable.Name, CaseResultKind.Unknown),
                _ => CaseResultKind.Unknown
            };
        }
    }
}
