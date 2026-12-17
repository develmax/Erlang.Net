using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionalTaggedList(
            int First,
            int Second,
            int Tail,
            Atom Single,
            Atom Leading,
            Atom Last,
            Term[] Prefix,
            Expr.Binary Append
        );

        // A case on a pair of columns whose patterns only distinguish nil
        // need not construct the selector tuple. The tail is taken as is,
        // including improper lists, after the conditional prefix.
        private OptionalTaggedList? ReadOptionalTaggedList(Expr expression, EventRecord input)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Append,
                    Left: Expr.Case
                    {
                        Value: Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] },
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var nilA, var nilB] }], Body: var none },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var any, var nil] }],
                            Body: Expr.List
                            {
                                Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom single }, Expr.Variable x] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var left, var right] }],
                            Body: Expr.List
                            {
                                Tail: null, Items: [
                                        Expr.Tuple { Items: [Expr.Literal { Value: Atom leading }, Expr.Variable y] },
                                        Expr.Tuple { Items: [Expr.Literal { Value: Atom last }, Expr.Variable z] }]
                            }
                        }]
                    },
                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var front, Right: Expr.Variable tail }
                } append
                || !IsEmptyListPattern(nilA) || !IsEmptyListPattern(nilB) || !IsNilExpression(none)
                || !IsEffectWildcard(any) || !IsEmptyListPattern(nil) || !IsEffectWildcard(left) || !IsEffectWildcard(right)
                || x.Name != a.Name || y.Name != a.Name || z.Name != b.Name
                || !input.Fields.TryGetValue(a.Name, out int first) || !input.Fields.TryGetValue(b.Name, out int second)
                || !input.Fields.TryGetValue(tail.Name, out int suffix) || first >= second
                || AppendPrefix(front) is not { Count: > 0 } parts || ReadConstantArguments(parts) is not { } literals)
            {
                return null;
            }

            return new(
                first,
                second,
                suffix,
                single,
                leading,
                last,
                literals,
                append
            );
        }

        private BeamSourceLocation EmitOptionalTaggedList(OptionalTaggedList list, int register, int slot)
        {
            int one = Label();
            int both = Label();
            int done = Label();
            owner.EmitTuplePart(register, list.First, 0);
            owner.EmitTuplePart(register, list.Second, 1);
            EmitProjectionTest(IsNil, 0, one);
            EmitProjectionTest(IsNil, 1, both);
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(done);
            Mark(one);
            EmitProjectionTest(IsNil, 1, both);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            EmitWrappingPair(list.Single, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            JumpTo(done);
            Mark(both);
            EmitOwnedRecordHeap(2 * (3 + ConsHeapWords), 2);
            EmitMessagePair(
                list.Last,
                XRegisterTag,
                1,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitWrappingPair(list.Leading, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            Mark(done);
            EmitOwnedRecordHeap(ConsHeapWords * list.Prefix.Length, 1);
            EmitSavedRecordField(slot, list.Tail, 1);
            for (int i = list.Prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(list.Prefix[i]), 1, 1);
            }

            var at = location;
            int line = list.Append.PreprocessorLine != 0 ? list.Append.PreprocessorLine : list.Append.SourceLine;
            owner.EmitArithmeticLine(line, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);

            return at;
        }

        private bool TryEmitThreadedFieldPipeline(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, _],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match source,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable adjusted,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable field,
                                Clauses: [
                                { Guard: null, Patterns: [var nil], Body: var defaultValue },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }]
                            }
                        },
                                Expr.Match { Pattern: Erlang.Pattern.Variable options, Value: var list },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom started }, var skip] },
                            Value: Expr.Call { Arguments: [var seed] } initialize
                        } first,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable outer]
                            },
                            Value: Expr.Call { Arguments: [Expr.Call convert, Expr.Variable chosen, Expr.Variable settings] } open
                        } second,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom acquired }, Erlang.Pattern.Variable inner]
                            },
                            Value: Expr.Call { Arguments: [Expr.Variable handle, var limit] } obtain
                        } third,
                                Expr.Call { Arguments: [Expr.Variable d, Expr.Variable e, Expr.Variable extra] } prepare,
                                Expr.Call
                        {
                            Arguments: [Expr.Variable f, Expr.Variable g,
                                        Expr.Call { Arguments: [Expr.Variable value, Expr.Variable used] } build, var timeout]
                        } finish]
                    }
                } row]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(defaultValue, out var missing)
                || !IsEffectWildcard(skip) || !TryFoldSourceConstant(seed, out var initial)
                || !TryFoldSourceConstant(limit, out var bound) || !TryFoldSourceConstant(timeout, out var last)
                || other.Name != identity.Name || chosen.Name != adjusted.Name || settings.Name != options.Name
                || handle.Name != outer.Name || !MatchesVariables(convert.Arguments, a) || value.Name != b.Name
                || d.Name != outer.Name || e.Name != inner.Name || f.Name != outer.Name || g.Name != inner.Name
                || !BindActionCall(ref initialize) || !BindActionCall(ref convert) || !BindActionCall(ref open)
                || !BindActionCall(ref obtain) || !BindActionCall(ref prepare) || !BindActionCall(ref build) || !BindActionCall(ref finish)
                || ReadThreadedProjection(
                    function,
                    row,
                    source,
                    other,
                    adjusted,
                    options,
                    outer,
                    inner
                ) is not { } record
                || !record.Fields.TryGetValue(field.Name, out int defaultIndex)
                || !record.Fields.TryGetValue(extra.Name, out int early) || !record.Fields.TryGetValue(used.Name, out int late)
                || ReadOptionalTaggedList(list, record) is not { } plan)
            {
                return false;
            }

            // Inputs retained until conversion, final construction and
            // both late projections. The two intermediate results fill
            // slots 1 and 0 before the first checked effect.
            int keep = Label();
            int join = Label();
            int badThird = Label();
            int badSecond = Label();
            int badFirst = Label();
            EmitBranchFrame(3, 2);
            owner.EmitTuplePart(2, defaultIndex, 0);
            EmitProjectionTest(IsNil, 0, keep);
            owner.instructions.WriteByte(Move);
            owner.LiteralOperand(missing);
            owner.Operand(YRegisterTag, 1);
            JumpTo(join);
            Mark(keep);
            SaveOutgoingX(0, 1);
            Mark(join);
            var at = EmitOptionalTaggedList(plan, 2, 2);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(initial, 0);
            var initAt = EmitBranchCall(initialize, at);
            EmitDetailRecordTest(
                0,
                2,
                started,
                badFirst
            );
            ReloadOutgoingY(4, 0);
            owner.EmitSlotKills([4]);
            at = EmitBranchCall(convert, initAt);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            EmitRangeTrim(1, 4);
            var openAt = EmitBranchCall(open, at);
            EmitDetailRecordTest(
                0,
                2,
                accepted,
                badSecond
            );

            // Reuse the retired input slot for the outer result, and the
            // remaining low scratch slot for the inner result.
            SaveRequestField(0, 1, 3);
            owner.EmitConstant(bound, 1);
            ReloadOutgoingY(3, 0);
            var obtainedAt = EmitBranchCall(obtain, openAt);
            EmitDetailRecordTest(
                0,
                2,
                acquired,
                badThird
            );
            SaveRequestField(0, 1, 0);
            EmitSavedRecordField(1, early, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(prepare, obtainedAt);
            EmitSavedRecordField(1, late, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            at = EmitBranchCall(build, at);
            owner.EmitOrderedTailMoves([(2, 0)], [(3, last)], [(1, 0), (0, 1)]);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                finish.Module,
                [],
                []
            ), at, 2);
            EmitTaggedCallMatchFailure(
                third,
                badThird,
                obtainedAt,
                CallLocation(finish, at)
            );
            EmitTaggedCallMatchFailure(
                second,
                badSecond,
                openAt,
                obtainedAt,
                forceLine: true
            );
            EmitTaggedCallMatchFailure(
                first,
                badFirst,
                initAt,
                openAt,
                forceLine: true
            );

            return true;
        }
    }
}
