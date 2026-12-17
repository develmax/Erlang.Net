using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove a record invariant across recursive arguments and returning
        // branches. Every edge must preserve it. Non-returning paths add no
        // values. A record access that fails in a guard takes the next row.
        private bool ProveRecordAlternatives(
            FunctionDefinition function,
            string tag,
            int width,
            bool admitAtoms,
            Func<int, Expr, bool>? acceptsField = null,
            Atom? onlyAtom = null
        )
        {
            var visited = new HashSet<(string Name, int Arity, int Input)>();
            bool seeded = false;

            return Check(function, 0) && seeded;

            bool Check(FunctionDefinition target, int input)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }
                if (!visited.Add((target.Name, target.Arity, input)))
                {
                    return true;
                }
                if (input < 0)
                {
                    return target.Clauses.All(row => Read(row.Body, new(target, row, [])));
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, invocation) =>
                {
                    var row = caller.Clauses.FirstOrDefault(item => HasUnshadowedInvocation(item, invocation));
                    if (row is null)
                    {
                        return false;
                    }

                    var prefix = new List<Expr>();
                    foreach (var sequence in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Sequence>())
                    {
                        int position = Array.FindIndex(sequence.Items.ToArray(),
                            item => LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, invocation)));
                        if (position > 0)
                        {
                            prefix.AddRange(sequence.Items.Take(position));
                        }
                    }

                    return Read(invocation.Arguments[input], new(caller, row, prefix));
                }
                );
            }

            bool Read(Expr value, RecordProofScope scope)
            {
                switch (value)
                {
                    case Expr.Literal { Value: Atom atom }:
                        return admitAtoms && (onlyAtom is null || atom.Equals(onlyAtom));
                    case Expr.RecordConstruction construction:
                        return Read(RecordExpressions.Create(construction), scope);
                    case Expr.Tuple tuple when tuple.Items.Count == width
                        && tuple.Items[0] is Expr.Literal { Value: Atom name } && name.Name == tag:
                        seeded = true;

                        return acceptsField is null || Enumerable.Range(1, width - 1).All(i => acceptsField(i, tuple.Items[i]));
                    case Expr.RecordUpdate update when update.Name == tag && update.Arity == width:
                        if (acceptsField is null)
                        {
                            // A successful update always returns a tuple of the required tag and arity.
                            seeded = true;

                            return true;
                        }

                        return update.Fields.All(field => acceptsField(field.Index, field.Value)) && Read(update.Value, scope);
                    case Expr.Match match:
                        return Read(match.Value, scope);
                    case Expr.Sequence sequence:
                        return Read(sequence.Items[^1], scope with
                        {
                            Prefix = [.. scope.Prefix, .. sequence.Items.SkipLast(1)]
                        });
                    case Expr.Block block:
                        return Read(block.Body, scope);
                    case Expr.Case choice:
                        return choice.Clauses.All(row => Read(row.Body, scope));
                    case Expr.If conditional:
                        return conditional.Clauses.All(row => Read(row.Body, scope));
                    case Expr.Call { DynamicRemote: false, Module: null } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target):
                        return Check(target, -1);
                    case Expr.Call call:
                        return IsControlTransfer(call.Function, call.Arguments.Count) && owner.ResolvesErlangBif(call);
                    case Expr.Variable variable:
                        for (int i = scope.Prefix.Count - 1; i >= 0; i--)
                        {
                            if (scope.Prefix[i] is Expr.Match { Pattern: Erlang.Pattern.Variable binding } item
                                && binding.Name == variable.Name)
                            {
                                return Read(item.Value, scope with
                                {
                                    Prefix = scope.Prefix.Take(i).ToArray()
                                });
                            }
                        }

                        int input = scope.Clause.Patterns.ToList().FindIndex(item =>
                            item is Erlang.Pattern.Variable parameter && parameter.Name == variable.Name);

                        return input >= 0 && Check(scope.Function, input);
                    default:
                        return false;
                }
            }
        }

        private void EmitAlternativeRecordTest(
            FunctionDefinition function,
            Atom tag,
            int width,
            int failure
        )
        {
            if (HasProvenRecordInput(
                function,
                0,
                tag.Name,
                width
            ))
            {
                return;
            }
            if (ProveRecordAlternatives(
                function,
                tag.Name,
                width,
                admitAtoms: true
            ))
            {
                owner.Op(IsTuple, LabelTag, failure);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);

                return;
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                width
            );
        }

        private bool TryEmitCollapsedRecord(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [_, .., { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Variable retained }]
                || IsWildcard(input) || input.Name != retained.Name)
            {
                return false;
            }
            if (function.Clauses is [{ Guard: { } guard, Patterns: [Erlang.Pattern.Variable source], Body: var result }, _]
                && !IsWildcard(source) && TryFoldSourceConstant(result, out var value)
                && ReadCollapsedRecordGuard(guard, source.Name) is { } fields)
            {
                var field = fields[0].Access;
                bool knownAtoms = ProveRecordAlternatives(
                    function,
                    field.Name,
                    field.Arity,
                    true,
                    (index, expression) => fields.All(row => row.Access.Index != index)
                        || expression is Expr.Literal { Value: Atom }
                );
                int keep = Label();
                EmitAlternativeRecordTest(
                    function,
                    Term.A(field.Name),
                    field.Arity,
                    keep
                );
                foreach (var (access, expected) in fields)
                {
                    owner.EmitTuplePart(0, access.Index, 1);
                    owner.EmitAtomTest(
                        1,
                        expected.Name,
                        keep,
                        knownAtoms ? AtomTypeBits : 0
                    );
                }

                owner.EmitLiteralReturn(value);
                Mark(keep);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple first], Body: var firstResult },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple second], Body: var secondResult }, _]
                || first.Items.Count != second.Items.Count || first.Items.Count >= FirstReservedXRegister
                || first.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, _, ..]
                || second.Items[0] is not Erlang.Pattern.Literal { Value: Atom other } || !tag.Equals(other)
                || !TryFoldSourceConstant(firstResult, out var common) || !TryFoldSourceConstant(secondResult, out var alternative)
                || !common.Equals(alternative))
            {
                return false;
            }

            var tests = new List<Atom>();
            int pivot = 0;
            for (int i = 1; i < first.Items.Count; i++)
            {
                if (first.Items[i] is not Erlang.Pattern.Literal { Value: Atom expected })
                {
                    return false;
                }
                if (IsEmptyListPattern(second.Items[i]) && pivot == 0)
                {
                    pivot = i;
                }
                else if (second.Items[i] is not Erlang.Pattern.Literal { Value: Atom same } || !same.Equals(expected))
                {
                    return false;
                }

                tests.Add(expected);
            }

            if (pivot == 0)
            {
                return false;
            }

            int empty = Label();
            int resume = Label();
            int fallback = Label();
            EmitAlternativeRecordTest(
                function,
                tag,
                first.Items.Count,
                fallback
            );
            for (int i = 1; i < pivot; i++)
            {
                owner.EmitTuplePart(0, i, 1);
                owner.EmitAtomTest(1, tests[i - 1].Name, fallback);
            }

            // The alternative test needs its own continuation. Extract the
            // suffix before branching so both successes share those reads.
            for (int i = pivot; i <= tests.Count; i++)
            {
                owner.EmitTuplePart(0, i, i - pivot + 1);
            }

            owner.Op(IsAtom, LabelTag, empty);
            owner.Operand(XRegisterTag, 1);
            owner.EmitAtomTest(
                1,
                tests[pivot - 1].Name,
                fallback,
                AtomTypeBits
            );
            JumpTo(resume);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, fallback);
            Mark(resume);
            for (int i = pivot + 1; i <= tests.Count; i++)
            {
                owner.EmitAtomTest(i - pivot + 1, tests[i - 1].Name, fallback);
            }

            owner.EmitLiteralReturn(common);
            Mark(fallback);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private static (Expr.RecordAccess Access, Atom Empty)[]? ReadCollapsedRecordGuard(Expr guard, string name)
        {
            var fields = new List<(Expr.RecordAccess Access, Atom Empty)>();

            return Read(guard) && fields.Count != 0 ? fields.ToArray() : null;

            bool Read(Expr test)
            {
                if (test is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    return Read(conjunction.Left) && Read(conjunction.Right);
                }
                if (ReadFoldGuard(test) is not { } pair
                    || pair.Access.Value is not Expr.Variable record || record.Name != name
                    || fields.Count > 0 && !IsFoldField(
                        pair.Access,
                        name,
                        fields[0].Access.Name,
                        fields[0].Access.Arity
                    ))
                {
                    return false;
                }

                fields.Add(pair);

                return true;
            }
        }
    }
}
