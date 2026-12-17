using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedClosure(
            Expr.Call Source,
            Atom Match,
            Expr.Call Compile,
            Term Options,
            Atom Compiled,
            Erlang.Pattern.Variable Context,
            Erlang.Pattern.Variable Mode,
            Erlang.Pattern.Variable Handle,
            Expr.Fun Callback,
            Expr.Call Map,
            Atom Found,
            Atom Missing
        );

        private GuardedClosure? ReadGuardedClosure(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable context, Erlang.Pattern.Variable mode], Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call source, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom match }, Erlang.Pattern.Variable list] }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater, Left: var length,
                                Right: Expr.Literal { Value: Integer bound }
                            },
                            Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable input, var options] } compile,
                                Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ready }, Erlang.Pattern.Variable handle] }],
                                    Guard: null, Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure },
                                            Expr.Tuple
                                        {
                                            Items: [Expr.Literal { Value: Atom found },
                                                Expr.Call { Arguments: [Expr.Variable fun, Expr.Variable values] } apply]
                                        }]
                                    }
                                },
                                { Patterns: [var other], Guard: null, Body: Expr.Literal { Value: Atom missing } }]
                            }
                        },
                        { Patterns: [var fallback], Guard: null, Body: Expr.Literal { Value: Atom failure } }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    context,
                    mode,
                    list,
                    handle,
                    callback
                )
                || !IsWildcard(other) || !IsWildcard(fallback) || !missing.Equals(failure)
                || !MatchesVariables(source.Arguments, context) || !IsUnaryBif(length, AutoImportNames.Length, list)
                || !bound.Value.IsZero || input.Name != key.Name || callback.Name != fun.Name || values.Name != list.Name
                || !AttributeLiteral.TryNormalizeConstant(options, out var literal)
                || !HasClosureInputs(
                    closure,
                    [key, context, mode, list, handle],
                    context,
                    mode,
                    handle
                )
                || !TryResolveOrdinaryCallTarget(source, out _) || !TryResolveOrdinaryCallTarget(compile, out _)
                || !TryResolveOrdinaryCallTarget(apply, out _))
            {
                return null;
            }

            return new(
                source,
                match,
                compile,
                literal,
                ready,
                context,
                mode,
                handle,
                closure,
                apply,
                found,
                missing
            );
        }

        private bool TryEmitGuardedClosure(FunctionDefinition function)
        {
            if (owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (recursiveClosure is { SelfName: null, GuardFailure: null, CaptureCount: 3 })
            {
                return TryEmitMatchedElement(function);
            }
            if (recursiveClosure is not null || function.Arity != 3 || ReadGuardedClosure(function) is not { } plan)
            {
                return false;
            }

            int miss = Label();
            EmitBranchFrame(3, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Source, location);
            owner.EmitCatchTagTest(0, plan.Match.Name, miss);
            SaveRequestField(0, 1, 0);
            owner.Op(GcBifOne, LabelTag, miss);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, miss);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(Term.I(1));
            owner.EmitConstant(plan.Options, 1);
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([3]);
            at = EmitBranchCall(plan.Compile, at);
            owner.EmitCatchTagTest(0, plan.Compiled.Name, miss);
            owner.EmitClosureAllocation(3, 1, 1);
            owner.EmitTuplePart(0, 1, 0);
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [plan.Context.Name] = 0, [plan.Mode.Name] = 1, [plan.Handle.Name] = 2 };
            variables.Add(plan.Context.Name, 2);
            variables.Add(plan.Mode.Name, 1);
            EmitGeneralClosure(plan.Callback, heapChecked: true, x0Capture: plan.Handle.Name);
            variables.Remove(plan.Context.Name);
            variables.Remove(plan.Mode.Name);
            entryCaptureOrder = previous;
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(4, 0);
            EmitBranchCall(plan.Map, at);
            EmitTaggedRegisterResult(plan.Found);
            owner.EmitFrameReturn();
            Mark(miss);
            owner.EmitConstant(plan.Missing, 0);
            owner.EmitFrameReturn(4);

            return true;
        }

        private bool TryEmitMatchedElement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable context, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable handle],
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Arguments: [Expr.Variable input, Expr.Variable key, var options] } run, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.List { Items: [Erlang.Pattern.Variable match], Tail: null }]
                            }],
                            Guard: null, Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable joined, Value: Expr.Call join },
                                Expr.Case
                                {
                                    Value: Expr.Call predicate, Clauses: [
                                    {
                                        Patterns: [Erlang.Pattern.Literal { Value: Atom condition }], Guard: null,
                                        Body: Expr.Tuple { Items: [Expr.Literal success, Expr.Variable value] }
                                    },
                                    { Patterns: [var any], Guard: null, Body: Expr.Literal failure }]
                                }]
                            }
                        },
                        { Patterns: [var other], Guard: null, Body: Expr.Literal fallback }]
                    }
                }]
                || !DistinctBindings(
                    item,
                    context,
                    mode,
                    handle,
                    joined
                ) || !IsWildcard(any) || !IsWildcard(other)
                || input.Name != item.Name || handle.Name != key.Name || match.Name != item.Name || joined.Name != value.Name
                || !failure.Value.Equals(fallback.Value) || !AttributeLiteral.TryNormalizeConstant(options, out var literal)
                || !MatchesVariables(
                    join.Arguments,
                    context,
                    item,
                    mode
                ) || !MatchesVariables(predicate.Arguments, joined)
                || !TryResolveOrdinaryCallTarget(run, out _) || !TryResolveOrdinaryCallTarget(join, out _)
                || !TryResolveOrdinaryCallTarget(predicate, out _))
            {
                return false;
            }

            int miss = Label();
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitConstant(literal, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(run, location);
            owner.EmitCatchTagTest(0, tag.Name, miss);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsNil, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([0, 1, 2]);
            at = EmitBranchCall(join, at);
            SaveOutgoingX(0, 2);
            EmitBranchCall(predicate, at);
            owner.EmitAtomTest(0, condition.Name, miss);
            EmitSavedStateResult(success.Value, 3, 2);
            Mark(miss);
            owner.EmitConstant(failure.Value, 0);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
