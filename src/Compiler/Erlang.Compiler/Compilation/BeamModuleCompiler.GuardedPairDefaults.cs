using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Atom? ReadPairIdentity(Clause row, params Erlang.Pattern.Variable[] outer) =>
            row is
            {
                Guard: null, Patterns: [Erlang.Pattern.Tuple
                {
                    Items: [
                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable variable]
                }],
                Body: Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable value] }
            }
            && tag.Equals(literal.Value) && variable.Name == value.Name && DistinctBindings([.. outer, variable])
                ? tag : null;

        private void ProjectResultSlot(int index, int slot)
        {
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, slot);
        }

        // Keep the scrutinee in X0 across the list and atom tests. The first
        // matching guard commits to the conversion. A failed switch needs
        // the original pair for case_clause.
        private bool TryEmitProjectedModeSwitch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode],
                    Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [var unchanged,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var prefix, Erlang.Pattern.Variable field] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                                    },
                                    Value: Expr.Call { Arguments: [Expr.Variable arg, var seed] } split
                                },
                        Expr.Tuple { Items: [Expr.Variable rest, Expr.Variable middle, Expr.Call convert] }]
                            }
                        }, ..]
                    } choice
                }]
                || !DistinctBindings(input, mode) || !MatchesVariables(select.Arguments, input)
                || !HasOrdinaryClosedTryTarget(select) || ReadPairIdentity(unchanged, input, mode) is not { } tag
                || ReadRetainedPrefix(prefix) is not { Prefix: [var key], Tail: var tail }
                || !DistinctBindings(
                    input,
                    mode,
                    tail,
                    field,
                    first,
                    second
                )
                || arg.Name != tail.Name || rest.Name != first.Name || middle.Name != field.Name
                || !TryFoldSourceConstant(seed, out var initial) || !MatchesVariables(convert.Arguments, second)
                || !HasOrdinaryClosedTryTarget(split) || !HasFixedTupleCallResult(select, 2) || !HasFixedTupleCallResult(split, 2))
            {
                return false;
            }

            if (convert.Function == AutoImportNames.ListToInteger && owner.ResolvesErlangBif(convert))
            {
                convert = convert with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref convert))
            {
                return false;
            }

            var cases = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            foreach (var row in choice.Clauses.Skip(2))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable state, Right: Expr.Literal { Value: Atom label }
                        },
                        Body: Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y, var last] }
                    }
                    || !DistinctBindings(
                        input,
                        mode,
                        a,
                        b
                    ) || state.Name != mode.Name
                    || a.Name != x.Name || b.Name != y.Name || !TryFoldSourceConstant(last, out var value)
                    || !cases.TryAdd(label, value))
                {
                    return false;
                }
            }

            if (cases.Count < 2)
            {
                return false;
            }

            int atom = Label();
            int dispatch = Label();
            int fail = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(select, location);
            owner.EmitTuplePart(0, 0, 1);
            ProjectResultSlot(1, 0);
            EmitProjectList(
                1,
                2,
                3,
                atom
            );
            EmitExactInput(2, key, dispatch);
            owner.EmitConstant(initial, 1);
            owner.EmitSlotKills([1]);
            owner.MoveToX0(XRegisterTag, 3);
            var next = EmitBranchCall(split, at);
            owner.EmitTuplePart(0, 1, 1);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(convert, next);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(
                1,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 1),
                (YRegisterTag, 0),
                (XRegisterTag, 0)
            );
            owner.EmitFrameReturn(2);

            Mark(atom);
            EmitExactInput(1, tag, dispatch);
            owner.EmitFrameReturn(2);
            Mark(dispatch);
            var blocks = cases.Reverse().Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
            int type = ReadAtomEntryType(function, 1);
            owner.instructions.WriteByte(SelectValue);
            if (type == AtomTypeBits)
            {
                owner.EmitTypedRegister(1, type, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 1);
            }

            owner.EmitMembershipSelectTable(fail, blocks.Reverse().Select(block => ((Term)block.Key, block.Entry)).ToArray());
            foreach (var block in blocks)
            {
                Mark(block.Entry);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(block.Value);
                owner.EmitFrameReturn(2);
            }

            EmitBinaryCaseFailure(choice, fail, 0);

            return true;
        }
    }
}
