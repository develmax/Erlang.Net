using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Erlang.Pattern.Variable State, int Field, Erlang.Pattern Item)? ReadSelectedRecordAlias(
            Erlang.Pattern pattern,
            string record,
            int width)
        {
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var binding, out var shape)
                || IsWildcard(binding) || shape is not Erlang.Pattern.Tuple tuple || tuple.Items.Count != width
                || tuple.Items[0] is not Erlang.Pattern.Literal { Value: Atom name } || name.Name != record)
            {
                return null;
            }

            int field = 0;
            for (int i = 1; i < width; i++)
            {
                if (!IsEffectWildcard(tuple.Items[i]))
                {
                    if (field != 0)
                    {
                        return null;
                    }

                    field = i;
                }
            }

            return field == 0 ? null : (binding, field, tuple.Items[field]);
        }

        private bool TryEmitOrderedRecordInsertion(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses.Count >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }, Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.RecordConstruction { Wildcard: null } initial, Expr.Variable passed]
                    } seed
                },
                    _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable previous,
                            Value: Expr.Case { Value: Expr.Variable selector } choice
                        },
                            Expr.Call
                        {
                            Function: AutoImportNames.Exit, Arguments: [
                                Expr.Tuple { Items: [var reason, Expr.Tuple detail] }]
                        } exit]
                    }
                }]
                || seed.Function != function.Name || input.Name != passed.Name || IsWildcard(input)
                || !TryFoldSourceConstant(RecordExpressions.Create(initial), out var literal)
                || !DistinctBindings(
                    state,
                    key,
                    value,
                    previous
                ) || selector.Name != key.Name
                || !MatchesVariables(
                    detail.Items,
                    key,
                    value,
                    previous
                )
                || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(reason, out var tag))
            {
                return false;
            }

            string record = initial.Definition.Name;
            int width = initial.Definition.Fields.Count + 1;
            var tests = new List<(Atom Token, Atom Empty, int Index)>();
            var fields = new Dictionary<int, int>();
            foreach (var clause in function.Clauses.Skip(1).SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [var alias, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom token }, Erlang.Pattern.Variable item]
                        }],
                        Body: Expr.RecordUpdate { Value: Expr.Variable original, Fields: [{ Value: Expr.Variable replacement } slot] } update
                    }
                    || ReadSelectedRecordAlias(alias, record, width) is not { } selected
                    || selected.Item is not Erlang.Pattern.Literal { Value: Atom empty }
                    || !DistinctBindings(selected.State, item) || original.Name != selected.State.Name
                    || item.Name != replacement.Name || update.Arity != width || update.Name != record
                    || slot.Index != selected.Field || !fields.TryAdd(selected.Field, tests.Count + 2))
                {
                    return false;
                }

                tests.Add((token, empty, selected.Field));
            }

            var errorFields = new SortedDictionary<Atom, int>(AtomDispatchOrder);
            foreach (var branch in choice.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom option }], Body: Expr.RecordAccess read }
                    || !IsFoldField(
                        read,
                        state.Name,
                        record,
                        width
                    ) || !fields.TryGetValue(read.Index, out int register)
                    || !errorFields.TryAdd(option, register))
                {
                    return false;
                }
            }

            if (errorFields.Count < 2 || errorFields.Values.Distinct().Count() != errorFields.Count
                || !ProveRecordAlternatives(
                    function,
                    record,
                    width,
                    true,
                    onlyAtom: missing
                ))
            {
                return false;
            }

            int initialize = Label();
            int invalid = Label();
            owner.Op(IsTuple, LabelTag, initialize);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            foreach (var test in tests)
            {
                // A failed field or key test leaves the old value live until
                // the duplicate handler selects the corresponding projection.
                int next = Label();
                int register = fields[test.Index];
                owner.EmitTuplePart(0, test.Index, register);
                owner.EmitAtomTest(register, test.Empty.Name, next);
                owner.EmitRecordTest(
                    next,
                    XRegisterTag,
                    1,
                    test.Token,
                    2
                );
                EmitOwnedRecordHeap(width + 1, 2);
                owner.EmitTuplePart(1, 1, 1);
                EmitOwnedRecordUpdate(
                    width,
                    XRegisterTag,
                    0,
                    0,
                    [(test.Index, XRegisterTag, 1, null)]
                );
                owner.instructions.WriteByte(Return);
                Mark(next);
            }

            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(1, 0, 0);
            int joined = Label();
            var labels = errorFields.ToDictionary(pair => pair.Key, pair => pair.Value == 2 ? joined : Label());
            owner.EmitMembershipSelect(0, invalid, errorFields.Keys.Select(k => ((Term)k, labels[k])));
            var copies = errorFields.Reverse().Where(pair => pair.Value != 2).ToArray();
            foreach (var (name, register) in copies)
            {
                Mark(labels[name]);
                owner.MoveRegister(
                    XRegisterTag,
                    register,
                    XRegisterTag,
                    2
                );
                if (!name.Equals(copies[^1].Key))
                {
                    JumpTo(joined);
                }
            }

            Mark(joined);
            EmitOwnedRecordHeap(7, 3);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(exit with
            {
                Module = ErlangModuleNames.Module
            }, location);
            Mark(initialize);
            owner.EmitConstant(literal, 0);
            EmitPreparedTail(seed, location);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
        }
    }
}
