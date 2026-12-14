using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A conditional argument may use the final argument register on
        // both incoming edges. Only values needed across its call spill.
        private bool TryEmitConditionalCallArgument(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable retained],
                    Body: Expr.Call
                    {
                        Arguments: [var key, Expr.Variable saved, Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                    Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom tag }
                                }, Body: var fast
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Call { Arguments: [var arg, Expr.List { Items: [Expr.Variable item], Tail: null }] } prepare
                            }
                ]
                        }]
                    } tail
                }]
                || !DistinctBindings(input, retained) || saved.Name != retained.Name || tested.Name != input.Name
                || item.Name != input.Name || !TryFoldSourceConstant(key, out var selector)
                || !TryFoldSourceConstant(fast, out var result) || !TryFoldSourceConstant(arg, out var prefix)
                || !BindColumnCall(ref prepare) || !BindColumnCall(ref tail))
            {
                return false;
            }

            int slow = Label();
            int join = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitAtomTest(0, tag.Name, slow);
            owner.EmitConstant(result, 2);
            JumpTo(join);
            Mark(slow);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(prefix, 0);
            EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            Mark(join);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(selector, 0);
            EmitProtectedProjectionTail(tail, 1, location);

            return true;
        }

        // A non-returning edge has no live frame inputs. Move the trim
        // before the final argument move, preserving the effect and exit.
        private Action<int>? PlanDiscardedFrame(Clause branch)
        {
            if (branch.Guard is not null || branch.Patterns is not [var pattern] || !IsWildcard(pattern)
                || branch.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [var first, var second] } effect,
                    Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw,
                        Arguments: [var failure]
                    } exit]
                }
                || !owner.ResolvesErlangBif(exit) || !BindColumnCall(ref effect)
                || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(second, out var b)
                || !TryFoldSourceConstant(failure, out var reason))
            {
                return null;
            }

            return frame =>
            {
                owner.EmitConstant(b, 1);
                if (frame != 0)
                {
                    EmitRangeTrim(frame, 0);
                }

                owner.EmitConstant(a, 0);
                var at = EmitBranchCall(effect, location);
                owner.EmitConstant(reason, 0);
                EmitBranchTail(exit with
                {
                    Module = ErlangModuleNames.Module
                }, 0, at);
            };
        }

        // After the nil edge returns, the selector is non-nil. Test
        // atoms before retaining a cons and rebuilding the pure result.
        private bool TryEmitCheckedListProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var key, Expr.Variable source] } probe,
                        Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var nil },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable value],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result,
                                    Value: Expr.Case
                                    {
                                        Value: Expr.Variable selector, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }], Body: var fallback },
                                        { Guard: null, Patterns: [var unreachable] },
                                        { Guard: Expr.Call guard, Patterns: [Erlang.Pattern.Variable list], Body: Expr.Variable kept },
                                    var bad]
                                    }
                                }, var body]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(input, value, result) || input.Name != source.Name || value.Name != selector.Name
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(unreachable)
                || !TryFoldSourceConstant(nil, out var nothing) || nothing is not Nil
                || (list.Name != value.Name && list.Name == input.Name)
                || list.Name != kept.Name || !IsListGuard(guard, list.Name)
                || !TryFoldSourceConstant(key, out var option) || !TryFoldSourceConstant(fallback, out var defaultValue)
                || !BindColumnCall(ref probe) || PlanDiscardedFrame(bad) is not { } reject
                || PlanDelayedProducts(
                    body,
                    new() { [result.Name] = new ProductValue { X = 0 } },
                    [],
                    false
                ) is not { } emit)
            {
                return false;
            }

            int nonempty = Label();
            int other = Label();
            int build = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(option, 0);
            EmitBranchCall(probe, location);
            EmitProjectionTest(IsNil, 0, nonempty);
            owner.EmitFrameReturn(0);
            Mark(nonempty);
            owner.Op(IsAtom, LabelTag, other);
            owner.EmitTypedRegister(0, NonNilTypeBits);
            owner.EmitAtomTest(
                0,
                tag.Name,
                other,
                AtomTypeBits
            );
            owner.EmitConstant(defaultValue, 0);
            JumpTo(build);
            Mark(other);
            EmitProjectionTest(IsNonemptyList, 0, invalid);
            Mark(build);
            emit();
            owner.EmitFrameReturn(0);
            Mark(invalid);
            reject(0);

            return true;
        }

        // Place each call result into the slot released by its last
        // input. A checked alternate producer joins before the second
        // call, so both edges must agree on the saved value's slot.
        private bool TryEmitCheckedListPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Body: Expr.Case decision } row] || !IndependentVariables(row.Patterns)
                || row.Patterns.Any(IsWildcard) || row.Patterns.Count is not (1 or 2))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            bool optional = inputs.Length == 2;
            Expr.Call? first = null;
            Expr.Call? second = null;
            Term? key = null;
            Term? other = null;
            Term? skip = null;
            Atom? tag = null;
            Expr.Sequence chain;
            Expr.Case producer;
            if (optional)
            {
                if (decision is not
                    {
                        Value: Expr.Call { Arguments: [var a, Expr.Variable x] } probe,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom match }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Value: Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [var b, Expr.Variable y] } lookup,
                                        Clauses: [
                                        { Patterns: [Erlang.Pattern.Variable list], Guard: Expr.Call guard, Body: Expr.Variable kept },
                                        { Patterns: [var otherwise], Guard: null, Body: Expr.Case fallback }]
                                    }
                                }, _]
                            } body
                        },
                        { Patterns: [var ignore], Guard: null, Body: var done }]
                    }
                    || !DistinctBindings(inputs[0], inputs[1], list) || x.Name != inputs[1].Name || y.Name != x.Name
                    || kept.Name != list.Name || !IsListGuard(guard, list.Name) || !IsWildcard(ignore)
                    || !IsWildcard(otherwise) || !TryFoldSourceConstant(a, out key)
                    || !TryFoldSourceConstant(b, out other) || !TryFoldSourceConstant(done, out skip)
                    || !BindColumnCall(ref probe) || !BindColumnCall(ref lookup))
                {
                    return false;
                }

                chain = body;
                producer = fallback;
                first = probe;
                second = lookup;
                tag = match;
            }
            else if (decision.Clauses is [{ Body: Expr.Sequence body }, _])
            {
                chain = body;
                producer = decision;
            }
            else
            {
                return false;
            }

            if (chain.Items is not [
                Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var expression },
                Expr.Call { Arguments: [Expr.Variable prepared, Expr.Call { Arguments: [Expr.Variable original, var right] } next] } tail]
                || !DistinctBindings([.. inputs, saved]) || saved.Name != prepared.Name || original.Name != inputs[0].Name
                || producer is not
                {
                    Value: Expr.Call { Arguments: [var arg] } source, Clauses: [
                    { Patterns: [Erlang.Pattern.Variable root], Guard: Expr.Call check, Body: var success }, var failure]
                }
                || !DistinctBindings([.. inputs, root, saved]) || !IsListGuard(check, root.Name)
                || (optional ? success : expression) is not Expr.Call { Arguments: [Expr.Variable dir, var left] } build
                || dir.Name != root.Name || !TryFoldSourceConstant(left, out var suffix)
                || !TryFoldSourceConstant(right, out var value) || !TryFoldSourceConstant(arg, out var start)
                || !BindColumnCall(ref source) || !BindColumnCall(ref build) || !BindColumnCall(ref next)
                || !BindColumnCall(ref tail) || PlanDiscardedFrame(failure) is not { } reject)
            {
                return false;
            }

            int alternate = optional ? Label() : 0;
            int join = optional ? Label() : 0;
            int bad = Label();
            int ignored = optional ? Label() : 0;
            int frame = inputs.Length;
            EmitFrameAllocation(frame, frame);
            for (int i = frame - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, frame - 1 - i);
            }

            var at = location;
            if (optional)
            {
                owner.EmitConstant(key!, 0);
                at = EmitBranchCall(first!, at);
                owner.EmitAtomTest(0, tag!.Name, ignored);
                ReloadOutgoingY(0, 1);
                owner.EmitSlotKills([0]);
                owner.EmitConstant(other!, 0);
                at = EmitBranchCall(second!, at);
                SaveOutgoingX(0, 0);
                EmitProjectionTest(IsList, 0, alternate);
                JumpTo(join);
                Mark(alternate);
                owner.EmitSlotKills([0]);
            }

            owner.EmitConstant(start, 0);
            at = EmitBranchCall(source, at);
            EmitProjectionTest(IsList, 0, bad);
            owner.EmitConstant(suffix, 1);
            at = EmitBranchCall(build, at);
            if (optional)
            {
                SaveOutgoingX(0, 0);
                Mark(join);
                owner.EmitConstant(value, 1);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(value, 1);
            }

            at = EmitBranchCall(next, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(tail, 1, at);
            Mark(bad);
            reject(frame);
            if (optional)
            {
                Mark(ignored);
                owner.EmitConstant(skip!, 0);
                owner.EmitFrameReturn(frame);
            }

            return true;
        }
    }
}
