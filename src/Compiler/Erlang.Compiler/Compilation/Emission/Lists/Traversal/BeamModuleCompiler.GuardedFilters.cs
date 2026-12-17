using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<(string Name, int Arity, int Argument)> closedBooleanEntries = [];

    private sealed partial class GeneralEmitter
    {
        private sealed record ClosureFold(
            Expr.Fun Closure,
            Expr.Call Map,
            Expr.Call Final,
            Term Seed,
            int Entry
        );

        private ClosureFold? ReadClosureFold(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable[] scope,
            params Erlang.Pattern.Variable[] captures
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } callback },
                    Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable values] } map, var initial]
                    } finish]
                }
                || !DistinctBindings([.. scope, binding]) || binding.Name != arg.Name || values.Name != input.Name
                || !HasClosureInputs(callback, scope, captures) || !TryResolveOrdinaryCallTarget(map, out _)
                || !entries.TryGetValue((finish.Function, 2), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var seed))
            {
                return null;
            }

            return new(
                callback,
                map,
                finish,
                seed,
                entry
            );
        }

        private void EmitClosureFold(ClosureFold fold, Erlang.Pattern.Variable? key = null, Erlang.Pattern.Variable? mode = null)
        {
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            if (key is not null && mode is not null)
            {
                owner.EmitClosureHeap(2, 2, 1);
                var previous = entryCaptureOrder;
                entryCaptureOrder = new Dictionary<string, int> { [key.Name] = 0, [mode.Name] = 1 };
                EmitGeneralClosure(
                    fold.Closure,
                    heapChecked: true,
                    x0Capture: key.Name,
                    captureConstants: new Dictionary<string, Term> { [mode.Name] = Term.A(ErlangBooleanAtoms.False) }
                );
                entryCaptureOrder = previous;
            }
            else
            {
                owner.EmitClosureHeap(0, 1, 1);
                EmitGeneralClosure(fold.Closure, heapChecked: true, destination: 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }

            EmitBranchCall(fold.Map, location);
            owner.EmitConstant(fold.Seed, 1);
            EmitTailLocal(owner.LocalCallTarget(fold.Final.Function, 2, fold.Entry), 2, 0);
        }

        private bool TryEmitGuardedFilters(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Clauses is [
                { Patterns: [Erlang.Pattern.Variable list], Guard: var check, Body: var body },
                { Patterns: [var any], Guard: null, Body: var other }]
                && IsWildcard(any) && IsUnaryBif(check, AutoImportNames.IsList, list)
                && AttributeLiteral.TryNormalizeConstant(other, out var fallback)
                && ReadClosureFold(body, list, [list]) is { } fold)
            {
                int miss = Label();
                owner.Op(IsList, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                EmitClosureFold(fold);
                Mark(miss);
                owner.EmitConstant(fallback, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return true;
            }

            return function.Arity == 3 && (TryEmitSeededPredicate(function) || TryEmitSeededClosureFold(function));
        }

        private bool TryEmitSeededPredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable item, var empty, Erlang.Pattern.Literal { Value: Atom mode }], Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom match }], Guard: null,
                            Body: Expr.List { Items: [Expr.Variable retained], Tail: null }
                        },
                        { Patterns: [var any], Guard: null, Body: var fallback }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable input, Erlang.Pattern.Variable ignored], Guard: null,
                    Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null } transform, Expr.Variable values] } apply
                }]
                || IsWildcard(item) || !IsEmptyListPattern(empty) || !IsWildcard(any) || item.Name != retained.Name
                || !MatchesVariables(predicate.Arguments, item) || !AttributeLiteral.TryNormalizeConstant(fallback, out var result)
                || !DistinctBindings(key, input) || !IndependentVariables([ignored], key, input) || input.Name != values.Name
                || !HasClosureInputs(transform, [key, input, ignored], key) || !TryResolveOrdinaryCallTarget(predicate, out _)
                || !TryResolveOrdinaryCallTarget(apply, out _))
            {
                return false;
            }

            int miss = Label();
            int map = Label();
            owner.Op(IsNil, LabelTag, map);
            owner.Operand(XRegisterTag, 1);
            owner.EmitAtomTest(2, mode.Name, map);
            EmitBranchFrame(1, 0);
            EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, match.Name, miss);
            EmitOwnedRecordHeap(2, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(1);
            Mark(map);
            owner.EmitClosureAllocation(1, 2, 1);
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [key.Name] = 0 };
            EmitGeneralClosure(transform, heapChecked: true, x0Capture: key.Name);
            entryCaptureOrder = previous;
            EmitPreparedTail(apply, location);

            return true;
        }

        private bool TryEmitSeededClosureFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable unused,
                        Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable keyArg, var seed, Expr.Literal fixedArg]
                        } probe, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                            Guard: null, Body: Expr.Variable output
                        },
                        { Patterns: [var any], Guard: null, Body: var fallback }]
                    }
                },
                { Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable values, Erlang.Pattern.Variable mode], Guard: null, Body: var body }]
                || !DistinctBindings(item, value) || !IndependentVariables([unused], item, value)
                || keyArg.Name != item.Name || output.Name != value.Name || !IsWildcard(any)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out var result)
                || !AttributeLiteral.TryNormalizeConstant(seed, out var start)
                || !localFunctions.TryGetValue((probe.Function, 3), out var source) || owner.IsDeclaredNative((probe.Function, 3))
                || !TryResolveOrdinaryCallTarget(probe, out _) || ReadGuardedClosure(source) is not { } producer
                || !producer.Found.Equals(tag) || ReadClosureFold(
                    body,
                    values,
                    [key, values, mode],
                    key,
                    mode
                ) is not { } fold
                || !HasOnlyLocalCalls(function, 3, (caller, call) => BooleanFlag(call) || Propagated(caller, call)))
            {
                return false;
            }

            int miss = Label();
            int general = Label();
            owner.closedBooleanEntries.Add((function.Name, function.Arity, 2));
            owner.EmitAtomTest(2, ErlangBooleanAtoms.True, general);
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(fixedArg.Value, 2);
            owner.EmitConstant(start, 1);
            EmitBranchCall(probe, location);
            owner.Op(IsTuple, LabelTag, miss);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn();
            Mark(miss);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn();
            Mark(general);
            EmitClosureFold(fold, key, mode);

            return true;

            static bool BooleanFlag(Expr.Call call) =>
                call.Arguments is [_, _, Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }];

            bool Propagated(FunctionDefinition caller, Expr.Call call) =>
                caller.Arity == 3 && !owner.IsDeclaredNative((caller.Name, 3))
                && caller.Clauses.Any(row => ReadAnnotatedStep(row, caller.Name) is { } step && ReferenceEquals(step.Effect, call))
                && HasOnlyLocalCalls(caller, 3, (_, seedCall) => BooleanFlag(seedCall));
        }
    }
}
