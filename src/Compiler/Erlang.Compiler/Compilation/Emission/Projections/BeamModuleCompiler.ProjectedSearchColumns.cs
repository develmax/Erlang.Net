using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SearchColumn(
            Expr.Case Choice,
            Expr.Call Query,
            Term Key,
            Term Index,
            Term Default,
            Atom Tag,
            Erlang.Pattern.Variable Output
        );

        private static SearchColumn? ReadSearchColumn(Expr expression, Erlang.Pattern.Variable input, Erlang.Pattern.Variable[] active)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable output,
                    Value: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false,
                            Function: ListModuleNames.KeyFind, Arguments: [var key, var index, Expr.Variable list]
                        } call,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var fallback },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                            }], Body: Expr.Variable value
                        }]
                    } choice
                }
                || !DistinctBindings([.. active, output, field]) || field.Name != value.Name || input.Name != list.Name
                || !TryFoldSourceConstant(key, out var literal) || !TryFoldSourceConstant(index, out var position)
                || !TryFoldSourceConstant(fallback, out var absent))
            {
                return null;
            }

            return new(
                choice,
                call,
                literal,
                position,
                absent,
                tag,
                output
            );
        }

        private sealed record SearchColumns(
            SearchColumn First,
            SearchColumn Second,
            Expr.Call Membership,
            Term Key
        );

        private static SearchColumns? ReadSearchColumns(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Sequence
                    {
                        Items: [var left, var right,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Module: ListModuleNames.Module,
                                DynamicRemote: false, Function: ListModuleNames.Member, Arguments: [var constant, Expr.Variable list]
                            } member
                        },
                            Expr.Tuple tuple]
                    }
                }]
                || ReadSearchColumn(left, a, [a, b, c]) is not { } first
                || ReadSearchColumn(right, b, [a, b, c, first.Output]) is not { } second
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    first.Output,
                    second.Output,
                    result
                ) || list.Name != c.Name
                || !TryFoldSourceConstant(constant, out var key) || !MatchesVariables(
                    tuple.Items,
                    first.Output,
                    second.Output,
                    result
                ))
            {
                return null;
            }

            return new(
                first,
                second,
                member,
                key
            );
        }

        private bool TryEmitSearchColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || ReadSearchColumns(function) is not { } plan)
            {
                return false;
            }

            int miss = Label();
            int join = Label();
            int secondMiss = Label();
            int secondJoin = Label();
            int bad = Label();
            int secondBad = Label();
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var at = EmitColumn(
                plan.First,
                0,
                miss,
                join,
                bad,
                location
            );
            at = EmitColumn(
                plan.Second,
                2,
                secondMiss,
                secondJoin,
                secondBad,
                at
            );
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            owner.EmitConstant(plan.Key, 0);
            EmitBranchCall(plan.Membership, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(plan.First.Choice));
            EmitBooleanCaseFailure(secondBad, CaseSourceLocation(plan.Second.Choice));

            return true;

            BeamSourceLocation EmitColumn(
                SearchColumn column,
                int output,
                int absent,
                int next,
                int fail,
                BeamSourceLocation previous
            )
            {
                owner.EmitConstant(column.Index, 1);
                if (output == 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }
                else
                {
                    ReloadOutgoingY(output, 2);
                    EmitFrameInitialization(output, output + 1);
                }

                owner.EmitConstant(column.Key, 0);
                var source = EmitBranchCall(column.Query, previous);
                // lists:keyfind/3 returns false or a tuple. Its success
                // does not imply that that tuple has arity two or this tag.
                owner.Op(IsTuple, LabelTag, absent);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.Op(IsTaggedTuple, LabelTag, fail);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(column.Tag);
                owner.EmitTuplePart(0, 1, 0);
                SaveOutgoingX(0, output);
                owner.Op(Jump, LabelTag, next);
                Mark(absent);
                owner.EmitConstant(column.Default, output, YRegisterTag);
                Mark(next);

                return source;
            }
        }

        private Action? ReadSelectionEffect(Clause row, int column, params Erlang.Pattern.Variable[] bound)
        {
            if (row.Guard is not null || row.Patterns is not [Erlang.Pattern.Tuple { Items.Count: 3 } tuple]
                || tuple.Items.Where((_, i) => i != column).Any(item => !IsNegative(item)))
            {
                return null;
            }

            if (IsEffectWildcard(tuple.Items[column]) && row.Body is Expr.Sequence { Items: [Expr.Call issue, var result] }
                && ReadEntryCall(issue, []) is { } warning && TryFoldSourceConstant(result, out var literal))
            {
                return () =>
                {
                    EmitEntryCall(warning);
                    owner.EmitConstant(literal, 0);
                    owner.EmitFrameReturn(0);
                };
            }

            if (tuple.Items[column] is not Erlang.Pattern.Variable input || !DistinctBindings([.. bound, input]) || row.Body is not Expr.Call tail
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return null;
            }

            var plan = new EntryCall(
                tail,
                target,
                [],
                []
            );
            if (MatchesVariables(tail.Arguments, input))
            {
                return () =>
                {
                    owner.MoveToX0(XRegisterTag, column + 1);
                    EmitPreparedFrameTail(plan, location, 0);
                };
            }

            if (tail.Arguments is not [var first, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value] }, var last]
                || input.Name != value.Name || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(last, out var b))
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(3, column + 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, column + 1);
                owner.EmitConstant(b, 2);
                owner.EmitConstant(a, 0);
                EmitPreparedFrameTail(plan, location, 0);
            };

            static bool IsNegative(Pattern item) => item is Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } };
        }

        private bool TryEmitSearchColumnDecision(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } tuple], Body: var result },
                            var first, var second, var third]
                    } choice
                }]
                || !DistinctBindings(a, b, c) || !MatchesVariables(
                    query.Arguments,
                    a,
                    b,
                    c
                )
                || !HasOrdinaryClosedTryTarget(query) || ReadSearchColumns(localFunctions[(query.Function, 3)]) is null
                || tuple.Items.Any(item => item is not Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } })
                || !TryFoldSourceConstant(result, out var same)
                || ReadSelectionEffect(
                    first,
                    0,
                    a,
                    b,
                    c
                ) is not { } changed
                || ReadSelectionEffect(
                    second,
                    1,
                    a,
                    b,
                    c
                ) is not { } added
                || ReadSelectionEffect(
                    third,
                    2,
                    a,
                    b,
                    c
                ) is not { } removed)
            {
                return false;
            }

            int different = Label();
            int other = Label();
            int middle = Label();
            int invalid = Label();
            EmitFrameAllocation(3, 0);
            EmitBranchCall(query, location);
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            // Only the membership column has a boolean proof. A payload
            // from keyfind may be any term, including false itself.
            owner.EmitAtomTest(1, ErlangBooleanAtoms.False, different);
            TestRest();
            owner.EmitConstant(same, 0);
            owner.EmitFrameReturn(0);
            Mark(different);
            TestRest();
            changed();
            Mark(other);
            owner.EmitAtomTest(1, ErlangBooleanAtoms.False, invalid);
            owner.EmitAtomTest(3, ErlangBooleanAtoms.True, middle);
            owner.EmitAtomTest(2, ErlangBooleanAtoms.False, invalid);
            removed();
            Mark(middle);
            added();
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void TestRest()
            {
                owner.EmitAtomTest(2, ErlangBooleanAtoms.False, other);
                owner.Op(ExactNotEqualTest, LabelTag, other);
                owner.Operand(XRegisterTag, 3);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            }
        }
    }
}
