using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Separate constructor classes before testing keys. All rows are
        // disjoint, with no guard or repeated binding across the columns.
        private bool TryEmitMixedTagColumn(FunctionDefinition function, int failure)
        {
            if (function.Arity == 0 || function.Clauses.Count < 2)
            {
                return false;
            }

            int selector = function.Arity;
            int payload = selector + 1;
            var groups = new Dictionary<Atom, Clause>();
            var fields = new Dictionary<Atom, Erlang.Pattern>();
            var bindings = new Dictionary<Atom, Dictionary<string, int>>();
            Atom? scalar = null;
            Action? fallback = null;
            Term? shared = null;
            bool project = false;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || row.Patterns is not [var first, ..] || !IndependentVariables(row.Patterns.Skip(1)))
                {
                    return false;
                }

                var inputs = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()
                    .Select((v, i) => (v, i)).Where(pair => !IsWildcard(pair.v))
                    .ToDictionary(pair => pair.v.Name, pair => pair.i + 1);
                if (first is AliasPattern { Left: var pattern, Right: Erlang.Pattern.Variable alias })
                {
                    if (!IsWildcard(alias) && !inputs.TryAdd(alias.Name, 0))
                    {
                        return false;
                    }

                    first = pattern;
                }

                if (first is Erlang.Pattern.Literal { Value: Atom literal })
                {
                    if (scalar is not null || PlanColumnResult(row.Body, inputs, selector) is not { } emit)
                    {
                        return false;
                    }

                    scalar = literal;
                    fallback = emit;
                    shared = TryFoldSourceConstant(row.Body, out var value) ? value : null;

                    continue;
                }

                if (first is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var field] }
                    || !groups.TryAdd(key, row))
                {
                    return false;
                }

                if (field is Erlang.Pattern.Variable variable)
                {
                    if (!IsWildcard(variable))
                    {
                        if (!inputs.TryAdd(variable.Name, payload))
                        {
                            return false;
                        }

                        project |= ColumnReadsField(row.Body, variable.Name);
                    }
                }
                else if (!IsEmptyListPattern(field))
                {
                    return false;
                }

                fields.Add(key, field);
                bindings.Add(key, inputs);
            }

            if (fallback is null || scalar is null || groups.Count == 0 || project && groups.Count < 2)
            {
                return false;
            }

            var arms = new Dictionary<Atom, Action>();
            var joining = new HashSet<Atom>();
            foreach (var (key, row) in groups)
            {
                var inputs = bindings[key];
                if (!project && fields[key] is Erlang.Pattern.Variable variable)
                {
                    // Keep the binding for equality checks even when no
                    // expression needs its projected value in a register.
                    if (!IsWildcard(variable) && row.Body is Expr.Case)
                    {
                        return false;
                    }

                    inputs.Remove(variable.Name);
                }

                if (fields[key] is Erlang.Pattern.Variable && shared is not null
                    && TryFoldSourceConstant(row.Body, out var value) && shared.Equals(value))
                {
                    joining.Add(key);

                    continue;
                }

                if (PlanColumnResult(row.Body, inputs, project ? payload + 1 : selector) is not { } emit)
                {
                    return false;
                }

                arms.Add(
                    key,
                    () =>
                {
                    if (IsEmptyListPattern(fields[key]))
                    {
                        if (!project)
                        {
                            owner.EmitTuplePart(0, 1, selector);
                        }

                        EmitProjectionTest(IsNil, project ? payload : selector, failure);
                    }

                    emit();
                }
                );
            }

            if (arms.Count == 0 || joining.Count > 0 && groups.Count == 1)
            {
                return false;
            }

            int atom = Label();
            int common = joining.Count == 0 ? 0 : Label();
            EmitProjectionTest(IsTuple, 0, atom);
            if (groups.Count == 1)
            {
                var single = arms.Single();
                EmitProvenTupleTag(
                    0,
                    single.Key,
                    2,
                    failure
                );
                single.Value();
            }
            else
            {
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, selector);
                if (project)
                {
                    owner.EmitTuplePart(0, 1, payload);
                }

                var order = arms.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                    .Select(pair => (pair.Key, Emit: pair.Value, Target: Label())).ToArray();
                var targets = order.Select(pair => (pair.Key, pair.Target)).Concat(joining.Select(key => (Key: key, Target: common)));
                EmitAtomMatrixSelection(selector, failure, targets.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)));
                foreach (var item in order)
                {
                    Mark(item.Target);
                    item.Emit();
                }
            }

            Mark(atom);
            EmitColumnComparison(0, scalar, failure);
            if (common != 0)
            {
                Mark(common);
            }

            fallback();

            return true;
        }

        private static bool ColumnReadsField(Expr expression, string name) =>
            expression switch
            {
                Expr.Variable variable => variable.Name == name,
                Expr.Call call => call.Arguments.Any(arg => ColumnReadsField(arg, name)),
                Expr.Catch caught => ColumnReadsField(caught.Operand, name),
                Expr.Case branch => ColumnReadsField(branch.Value, name),
                Expr.Sequence => true,
                _ => false
            };

        private Action? PlanColumnResult(Expr body, Dictionary<string, int> inputs, int live)
        {
            if (TryFoldSourceConstant(body, out var result))
            {
                return () =>
                {
                    owner.EmitConstant(result, 0);
                    owner.instructions.WriteByte(Return);
                };
            }

            string[] names = Enumerable.Repeat(VariableScopeNames.Wildcard, live).ToArray();
            foreach (var (name, index) in inputs)
            {
                names[index] = name;
            }

            if (body is Expr.Call call && ReadEntryCall(call, names) is { } tail)
            {
                return () =>
                {
                    EmitEntryCallArguments(tail);
                    EmitPreparedTail(call, location);
                };
            }

            if (body is Expr.Call { Arguments: [Expr.Call inner] } outer && ReadEntryCall(outer, [], preparedOperand: 0) is { } continuation
                && ReadEntryCall(inner, names) is { } first)
            {
                return () =>
                {
                    EmitFrameAllocation(live, 0);
                    EmitEntryCallArguments(first);
                    var at = EmitBranchCall(inner, location);
                    EmitPreparedFrameTail(continuation, at, 0);
                };
            }

            if (body is Expr.Catch { Operand: Expr.Call action } && ReadEntryCall(action, names, allowControlTransfer: true) is { } caught)
            {
                return () =>
                {
                    int handler = Label();
                    EmitFrameAllocation(live, 1);
                    owner.Op(CatchEnter, YRegisterTag, 0);
                    owner.Operand(LabelTag, handler);
                    EmitEntryCall(caught);
                    Mark(handler);
                    owner.Op(CatchEnd, YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            if (body is Expr.Case
                {
                    Value: Expr.Call read, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom found }, Erlang.Pattern.Variable field] }], Body: Expr.Variable use },
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom missing }, var ignore] }], Body: var absent }
            ]
                } choice && !found.Equals(missing) && !IsWildcard(field) && !inputs.ContainsKey(field.Name)
                && field.Name == use.Name && IsWildcard(ignore) && TryFoldSourceConstant(absent, out var fallback)
                && ReadEntryCall(read, names) is { } request)
            {
                return () =>
                {
                    int invalid = Label();
                    EmitFrameAllocation(live, 0);
                    EmitEntryCall(request);
                    EmitTupleArityGuard(0, 2, invalid);
                    owner.EmitTuplePart(0, 0, 1);
                    EmitAtomContinuations(
                        1,
                        invalid,
                        new Dictionary<Atom, Action>
                        {
                            [found] = () =>
                            {
                                owner.EmitTuplePart(0, 1, 0);
                                owner.EmitFrameReturn();
                            },
                            [missing] = () =>
                            {
                                owner.EmitConstant(fallback, 0);
                                owner.EmitFrameReturn();
                            }
                        }
                    );
                    Mark(invalid);
                    owner.Op(CaseEnd, XRegisterTag, 0);
                };
            }

            return PlanReadPairAction(body, inputs, live);
        }
    }
}
