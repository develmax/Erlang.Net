using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedResultEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: var steps } } row])
            {
                return false;
            }

            if (row.Patterns is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable payload] }]
                && steps is [
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call prepare },
                    Expr.Case
                {
                    Value: Expr.Call check, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable extra] }], Body: var accepted },
                    { Guard: null, Patterns: [var other], Body: Expr.Call invoke }
                    ]
                }]
                && DistinctBindings(source, payload, saved) && IndependentVariables(
                    [extra],
                    source,
                    payload,
                    saved
                )
                && IsEffectWildcard(other) && MatchesVariables(prepare.Arguments, source)
                && MatchesVariables(check.Arguments, saved) && MatchesVariables(invoke.Arguments, saved, payload)
                && TryFoldSourceConstant(accepted, out var answer) && BindActionCall(ref prepare)
                && BindActionCall(ref check) && BindActionCall(ref invoke))
            {
                int missing = Label();
                owner.EmitTupleCheck(0, 2, failure);
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(prepare, location);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(check, at);
                EmitDetailRecordTest(
                    0,
                    2,
                    kind,
                    missing
                );
                owner.EmitConstant(answer, 0);
                owner.EmitFrameReturn(2);
                Mark(missing);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(invoke, 2, at);

                return true;
            }

            if (row.Patterns is [Erlang.Pattern.Literal operation, Erlang.Pattern.Variable name] && !IsWildcard(name)
                && steps is [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Tuple match] },
                    Value: Expr.Call { Arguments: [var table, Expr.Variable arg] } lookup
                } read,
                    var result
                ]
                && arg.Name == name.Name && BindActionCall(ref lookup) && TryFoldSourceConstant(table, out var key)
                && IndependentVariables(match.Items, name)
                && match.Items.OfType<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v)).ToArray() is [var item]
                && result is not Expr.Sequence && ReadValueLayers(result, item) is { } layers)
            {
                int invalid = Label();
                EmitColumnComparison(0, operation.Value, failure);
                EmitFrameAllocation(2, 0);
                owner.EmitConstant(key, 0);
                var at = EmitBranchCall(lookup, location);
                EmitProjectList(
                    0,
                    1,
                    2,
                    invalid
                );
                owner.EmitTupleCheck(1, match.Items.Count, invalid);
                EmitProjectionTest(IsNil, 2, invalid);
                EmitOwnedRecordHeap(layers.Sum(layer => layer.Words), 2);
                owner.EmitTuplePart(1, match.Items.ToList().IndexOf(item), 0);
                EmitValueLayers(layers, 0, 0);
                owner.EmitFrameReturn(0);
                Mark(invalid);
                if (read.SourceLine > 0 && read.SourceLine != at.Line)
                {
                    owner.EmitLine(new BeamSourceLocation(read.PreprocessorFile ?? location.File, read.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }

            if (row.Patterns is not [Erlang.Pattern.Variable input] || IsWildcard(input) || steps.Count < 3
                || !TryFoldSourceConstant(steps[^1], out var value))
            {
                return false;
            }

            Expr.Call? query = null;
            Term? bypass = null;
            var work = steps;
            int used = 2;
            if (steps[0] is Expr.Case
                {
                    Value: Expr.Call { Arguments: [] } inspect, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal exempt], Body: var ignored },
                    { Guard: null, Patterns: [var fallback], Body: Expr.Sequence { Items.Count: 2 } effects }
                ]
                })
            {
                if (!IsEffectWildcard(fallback) || !TryFoldSourceConstant(ignored, out _) || !BindActionCall(ref inspect))
                {
                    return false;
                }

                query = inspect;
                bypass = exempt.Value;
                work = effects.Items;
                used = 1;
            }

            if (work is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call load },
                    Expr.Call { Arguments: [Expr.FunctionReference callback, Expr.Variable passed] } action, ..
                ] || !DistinctBindings(input, data) || !MatchesVariables(load.Arguments, input)
                || data.Name != passed.Name || !BindActionCall(ref load) || !BindActionCall(ref action)
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry))
            {
                return false;
            }

            var following = new List<Expr.Call>();
            foreach (var command in steps.Skip(used).SkipLast(1))
            {
                if (command is not Expr.Call follow || !BindActionCall(ref follow) || !TryReadStartConstants(follow, out _))
                {
                    return false;
                }

                following.Add(follow);
            }

            int frame = query is null ? 0 : 1;
            int join = query is null ? 0 : Label();
            var previous = location;
            EmitFrameAllocation(1, frame);
            if (query is not null)
            {
                SaveOutgoingX(0, 0);
                previous = EmitBranchCall(query, previous);
                EmitColumnComparison(
                    0,
                    bypass!,
                    join,
                    ExactNotEqualTest
                );
                ReloadOutgoingY(0, 0);
                owner.InitStackSlot(0);
            }

            previous = EmitBranchCall(load, previous);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitDeclaredFunctionReference(callback, entry, 0);
            previous = EmitBranchCall(action, previous);
            if (query is not null)
            {
                Mark(join);
                previous = default;
            }

            foreach (var command in following)
            {
                previous = EmitConstantInputEffect(command, previous);
            }

            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
