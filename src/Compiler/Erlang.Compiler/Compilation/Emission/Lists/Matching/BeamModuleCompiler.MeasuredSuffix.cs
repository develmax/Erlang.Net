using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedSourcePair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: var seed },
                    Expr.Match { Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call map },
                    Expr.Match { Pattern: Erlang.Pattern.Variable filtered, Value: Expr.Call select },
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                        Erlang.Pattern.Variable context]
                                }, Value: Expr.Call { Arguments: [] } read
                            } matched,
                    Expr.Call
                            {
                                Arguments: [Expr.List
                                {
                                    Tail: null, Items: [
                        Expr.Call { Arguments: [var a, Expr.Variable x] } first,
                        Expr.Call { Arguments: [var b, Expr.Variable y] } second]
                                }, Expr.Variable env]
                            } send]
                        }
                    }]
                || !DistinctBindings(
                    initial,
                    rows,
                    filtered,
                    context
                )
                || !TryFoldSourceConstant(seed, out var data) || !TryFoldSourceConstant(a, out var left) || !TryFoldSourceConstant(b, out var right)
                || !MatchesVariables(map.Arguments, initial) || !MatchesVariables(select.Arguments, rows) || context.Name != x.Name
                || context.Name != y.Name || filtered.Name != env.Name
                || !new[] { map, select, read, first, second, send }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int bad = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            owner.EmitConstant(data, 0);
            var at = EmitBranchCall(map, location);
            at = EmitBranchCall(select, at);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(read, at);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                bad
            );
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(left, 0);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(right, 0);
            at = EmitBranchCall(second, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitDigitCons(YRegisterTag, 0);
            ReloadOutgoingY(1, 1);
            EmitProtectedProjectionTail(send, 2, at);
            EmitBinaryDetailBadMatch(bad, matched, read);

            return true;
        }

        private bool TryEmitMeasuredSuffix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadMeasuredSuffix(function) is not { } plan)
                return false;

            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(plan.Start, location);
            at = EmitBranchCall(plan.Get, at);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                bad
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitCallLine(plan.Measure, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(plan.Prepare, CallLocation(plan.Measure, at));
            at = EmitBranchCall(plan.Map, at);
            at = EmitBranchCall(plan.Convert, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            ReloadOutgoingY(1, 0);
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitBinaryDetailBadMatch(bad, plan.Match, plan.Get);

            return true;
        }

        private sealed record MeasuredSuffix(
            Expr.Match Match,
            Atom Tag,
            Expr.Call Start,
            Expr.Call Get,
            Expr.Call Measure,
            Expr.Call Prepare,
            Expr.Call Map,
            Expr.Call Convert,
            Expr.Binary Append
        );

        private MeasuredSuffix? ReadMeasuredSuffix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.Variable list]
                            }, Value: Expr.Call { Arguments: [Expr.Call { Arguments: [] } start] } get
                        } matched,
                        Expr.Match { Pattern: Erlang.Pattern.Variable size, Value: Expr.Call { Function: AutoImportNames.Length } length },
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call prepare },
                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: var suffix } append]
                    }
                }]
                || !DistinctBindings(
                    prefix,
                    input,
                    list,
                    size,
                    data
                ) || !owner.ResolvesErlangBif(length)
                || !MatchesVariables(length.Arguments, list) || !MatchesVariables(prepare.Arguments, input) || prefix.Name != left.Name)
                return null;

            var pair = suffix switch
            {
                Expr.Binary
                {
                    Operator: ErlangOperators.Append,
                    Left: Expr.List { Items: [Expr.Variable a], Tail: null },
                    Right: Expr.List { Items: [Expr.Call b], Tail: null }
                } => (a, b),
                Expr.List { Items: [Expr.Variable a, Expr.Call b], Tail: null } => (a, b),
                Expr.List { Items: [Expr.Variable a], Tail: Expr.List { Items: [Expr.Call b], Tail: null } } => (a, b),
                _ => default
            };
            if (pair is not ({ } measured, { Arguments: [Expr.Call map] } convert) || measured.Name != size.Name
                || !MatchesVariables(map.Arguments, data) || !new[] { start, get, prepare, map }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryResolveOrdinaryCallTarget(convert, out _) && !(convert.Function == AutoImportNames.IolistToBinary && owner.ResolvesErlangBif(convert)))
                return null;

            return new(
                matched,
                ok,
                start,
                get,
                length,
                prepare,
                map,
                convert,
                append
            );
        }
    }
}
