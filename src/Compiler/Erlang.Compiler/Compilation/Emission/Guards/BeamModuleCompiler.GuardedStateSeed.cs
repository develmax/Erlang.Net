using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedStateSeed(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable mode, Erlang.Pattern.Variable items, Erlang.Pattern.Variable input, Erlang.Pattern.Variable timer],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable caller, Value: Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self },
                            Expr.Match { Pattern: Erlang.Pattern.Variable peer, Value: Expr.Call { Arguments: [] } start },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable table, Value: Expr.If
                                {
                                    Clauses: [
                                    { Guard: { } test, Body: Expr.Call create },
                                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var otherwise }]
                                }
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Tuple bundle },
                            Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Call factory },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable count, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Literal { Value: Integer factor }, Right: Expr.Call { Arguments: [] } measure
                                } multiply
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable pending, Value: Expr.Call launch },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable unit, Value: Expr.Case
                                {
                                    Value: Expr.Variable first, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: var yes },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable skipFirst], Body: var no }]
                                }
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable length, Value: Expr.Call total },
                            Expr.Call report,
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable initial, Value: Expr.Case
                                {
                                    Value: Expr.Variable second, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal trigger], Body: Expr.Call { Arguments: [] } initialize },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable skipSecond], Body: var defaultValue }]
                                }
                            },
                            var result]
                        }
                    }]
                || !DistinctBindings(
                    mode,
                    items,
                    input,
                    timer,
                    caller,
                    peer,
                    table,
                    context,
                    callback,
                    count,
                    pending,
                    unit,
                    length,
                    initial
                )
                || !IndependentVariables(
                    [skipFirst],
                    mode,
                    items,
                    input,
                    timer,
                    caller,
                    peer,
                    table,
                    context,
                    callback,
                    count,
                    pending
                )
                || !IndependentVariables(
                    [skipSecond],
                    mode,
                    items,
                    input,
                    timer,
                    caller,
                    peer,
                    table,
                    context,
                    callback,
                    count,
                    pending,
                    unit,
                    length
                )
                || !owner.ResolvesErlangBif(self) || !IsUnaryBif(total, AutoImportNames.Length, items) || mode.Name != first.Name || mode.Name != second.Name
                || !MatchesVariables(
                    bundle.Items,
                    caller,
                    peer,
                    table
                ) || !MatchesVariables(
                    factory.Arguments,
                    table,
                    mode,
                    input,
                    context
                )
                || !MatchesVariables(
                    launch.Arguments,
                    items,
                    callback,
                    count
                ) || !MatchesVariables(
                    report.Arguments,
                    timer,
                    length,
                    unit
                )
                || !new[] { start, create, factory, measure, launch, report, initialize }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(otherwise, out var absent) || !TryFoldSourceConstant(yes, out var accepted) || !TryFoldSourceConstant(no, out var rejected)
                || !TryFoldSourceConstant(defaultValue, out var empty) || create.Arguments.Count >= FirstReservedXRegister
                || (result is Expr.RecordConstruction construction ? RecordExpressions.Create(construction) : result) is not Expr.Tuple final)
                return false;

            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(test, mode.Name, keys) || keys.Count < 2 || keys.Distinct().Count() != keys.Count)
                return false;

            var arguments = new List<Term>();
            foreach (var argument in create.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                    return false;

                arguments.Add(literal);
            }

            var saved = new Dictionary<string, int>
            {
                [mode.Name] = 7,
                [length.Name] = 6,
                [input.Name] = 5,
                [callback.Name] = 3,
                [peer.Name] = 2,
                [table.Name] = 1,
                [pending.Name] = 0
            };
            if (final.Items.Any(field => field is not Expr.Variable && !TryFoldSourceConstant(field, out _))
                || ReadCallArgumentConstructions(
                    [final],
                    -1,
                    saved,
                    registerValue: initial.Name
                ) is not { } plan)
                return false;

            int enabled = Label();
            int disabled = Label();
            int built = Label();
            int alternate = Label();
            int ready = Label();
            int fallback = Label();
            int done = Label();
            EmitFrameAllocation(4, 8);
            EmitFrameInitialization(0, 3);
            for (int i = 3; i >= 0; i--)
                SaveOutgoingX(i, 7 - i);

            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, 3);
            var at = EmitBranchCall(start, location);
            SaveOutgoingX(0, 2);
            owner.Op(SelectValue, YRegisterTag, 7);
            owner.EmitMembershipSelectTable(disabled, keys.OrderBy(item => item, Comparer<Atom>.Create(CompareAtoms))
                .Select(item => ((Term)item, enabled)).ToArray());
            Mark(enabled);
            for (int i = arguments.Count - 1; i >= 0; i--)
                owner.EmitConstant(arguments[i], i);

            EmitBranchCall(create, at);
            SaveOutgoingX(0, 1);
            owner.Op(Jump, LabelTag, built);
            Mark(disabled);
            owner.EmitConstant(absent, 1, YRegisterTag);
            Mark(built);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTagMatchTuple(
                3,
                (YRegisterTag, 3),
                (YRegisterTag, 2),
                (YRegisterTag, 1)
            );
            ReloadOutgoingY(5, 2);
            ReloadOutgoingY(7, 1);
            ClearDetailSlots(3);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(factory, location);
            SaveOutgoingX(0, 3);
            at = EmitBranchCall(measure, at);
            owner.EmitArithmeticLine(multiply.SourceLine, ref at);
            EmitCheckedArithmetic(multiply.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(factor);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(6, 0);
            at = EmitBranchCall(launch, at);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, alternate);
            owner.Operand(YRegisterTag, 7);
            owner.LiteralOperand(key.Value);
            owner.EmitConstant(accepted, 0);
            owner.Op(Jump, LabelTag, ready);
            Mark(alternate);
            owner.EmitConstant(rejected, 0);
            Mark(ready);
            owner.EmitCallLine(total, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(YRegisterTag, 6);
            owner.Operand(YRegisterTag, 6);
            ReloadOutgoingY(6, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(4, 0);
            ClearDetailSlots(4);
            at = EmitBranchCall(report, CallLocation(total, at));
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(YRegisterTag, 7);
            owner.LiteralOperand(trigger.Value);
            EmitBranchCall(initialize, at);
            owner.Op(Jump, LabelTag, done);
            Mark(fallback);
            owner.EmitConstant(empty, 0);
            Mark(done);
            EmitCallArgumentConstructions(plan, -1);
            owner.EmitFrameReturn(8);

            return true;
        }
    }
}
