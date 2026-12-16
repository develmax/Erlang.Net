using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairIntegrand(
            Erlang.Pattern.Variable NextRate,
            Erlang.Pattern.Variable NextPosition,
            FloatTerm Step,
            FloatTerm Damping,
            Expr.Binary Impulse,
            Expr.Binary Accelerate,
            Expr.Binary Scale,
            Expr.Binary Advance,
            Expr.Binary Displace
        );

        private static PairIntegrand? ReadPairIntegrand(
            Expr first,
            Expr second,
            Erlang.Pattern.Variable point,
            Erlang.Pattern.Variable velocity,
            Erlang.Pattern.Variable force
        )
        {
            if (first is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable rate, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Multiply,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable v, Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply,
                                Left: Expr.Literal { Value: FloatTerm step }, Right: Expr.Variable f
                            } impulse
                        } accelerate,
                        Right: Expr.Literal { Value: FloatTerm damping }
                    } scale
                }
                || second is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable position, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable p, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply,
                            Left: Expr.Literal { Value: FloatTerm amount }, Right: Expr.Variable next
                        } advance
                    } displace
                }
                || p.Name != point.Name || v.Name != velocity.Name || f.Name != force.Name || next.Name != rate.Name
                || !SameRealLiteral(step, amount))
                return null;

            return new(
                rate,
                position,
                step,
                damping,
                impulse,
                accelerate,
                scale,
                advance,
                displace
            );
        }

        private static bool SameRealLiteral(FloatTerm x, FloatTerm y) =>
            BitConverter.DoubleToInt64Bits(x.Value) == BitConverter.DoubleToInt64Bits(y.Value);

        private bool TryEmitPairIntegrator(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { CaptureCount: 3, GuardFailure: null, SelfName: null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Arity != 4
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern original, ..], Body: Expr.Variable unchanged
                } keep,
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, AliasPattern row] },
                        Erlang.Pattern.Variable source, Erlang.Pattern.Variable relation, Erlang.Pattern.Variable center],
                    Guard: var guard, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: var initial },
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call { Module: null, DynamicRemote: false } callA },
                        Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call { Module: null, DynamicRemote: false } callB },
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call { Module: null, DynamicRemote: false } callC },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable fx, Erlang.Pattern.Variable fy] },
                            Value: Expr.Variable final
                        },
                        var rateX, var rateY, var pointX, var pointY,
                        Expr.Tuple
                        {
                            Items: [Expr.Variable id, Expr.RecordUpdate
                            {
                                Value: Expr.Variable basis,
                                Fields: [{ Index: var p, Value: Expr.Tuple updatedP }, { Index: var v, Value: Expr.Tuple updatedV }]
                            } update]
                        }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable other, ..], Body: Expr.Variable fallback } last]
                || !HasUnconditionalParameters(last) || IsWildcard(other) || fallback.Name != other.Name
                || !TryReadPatternAlias(original, out var entire, out var shape) || IsWildcard(entire) || unchanged.Name != entire.Name
                || !IndependentVariables(keep.Patterns.Skip(1), entire)
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [var ignored, Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } inactive]
                } || !IsWildcard(ignored)
                || !TryReadPatternAlias(row, out var value, out var pattern)
                || pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom activeTag }, ..] } active
                || tag.Name != activeTag.Name || tag.Name != update.Name || inactive.Items.Count != update.Arity
                || active.Items.Count != update.Arity || p < 1 || v <= p || v >= update.Arity
                || active.Items[p] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable px, Erlang.Pattern.Variable py] }
                || active.Items[v] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable vx, Erlang.Pattern.Variable vy] }
                || !ChecksFloatFields(
                    guard,
                    px,
                    py,
                    vx,
                    vy
                )
                || id.Name != key.Name || basis.Name != value.Name || final.Name != result.Name
                || !TryFoldSourceConstant(initial, out var zero) || !IsFloatPairLiteral(zero)
                || !MatchesVariables(
                    callA.Arguments,
                    key,
                    value,
                    source,
                    seed
                )
                || !MatchesVariables(
                    callB.Arguments,
                    key,
                    value,
                    source,
                    relation,
                    first
                )
                || !MatchesVariables(
                    callC.Arguments,
                    key,
                    value,
                    center,
                    second
                )
                || !entries.ContainsKey((callA.Function, 4)) || !entries.ContainsKey((callB.Function, 5))
                || !entries.ContainsKey((callC.Function, 4)) || !localFunctions.TryGetValue((callC.Function, 4), out var producer)
                || producer.IsInlineFailure || owner.IsDeclaredNative((callC.Function, 4)) || ReadScaledPair(producer) is null
                || ReadPairIntegrand(
                    rateX,
                    pointX,
                    px,
                    vx,
                    fx
                ) is not { } x || ReadPairIntegrand(
                    rateY,
                    pointY,
                    py,
                    vy,
                    fy
                ) is not { } y
                || !SameRealLiteral(x.Step, y.Step) || !SameRealLiteral(x.Damping, y.Damping)
                || !MatchesVariables(updatedP.Items, x.NextPosition, y.NextPosition)
                || !MatchesVariables(updatedV.Items, x.NextRate, y.NextRate)
                || !DistinctBindings(
                    key,
                    value,
                    source,
                    relation,
                    center,
                    px,
                    py,
                    vx,
                    vy,
                    seed,
                    first,
                    second,
                    result,
                    fx,
                    fy,
                    x.NextPosition,
                    y.NextPosition,
                    x.NextRate,
                    y.NextRate
                ))
                return false;

            int selector = 0;
            for (int i = 1; i < update.Arity; i++)
            {
                if (IsWildcard(inactive.Items[i]))
                {
                    if (i != p && i != v && !IsWildcard(active.Items[i]))
                        return false;
                }
                else if (selector == 0 && i > v && inactive.Items[i] is Erlang.Pattern.Literal { Value: Atom }
                    && active.Items[i] is Erlang.Pattern.Literal { Value: Atom })
                    selector = i;
                else
                    return false;
            }

            if (selector == 0 || inactive.Items[selector] is not Erlang.Pattern.Literal { Value: Atom stop }
                || active.Items[selector] is not Erlang.Pattern.Literal { Value: Atom start } || stop.Name == start.Name)
                return false;

            int skip = Label();
            EmitTupleArityGuard(0, 2, skip);
            owner.EmitTuplePart(0, 1, 4);
            EmitDetailRecordTest(
                4,
                update.Arity,
                tag,
                skip
            );
            owner.EmitTuplePart(4, selector, 5);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 5);
            owner.Operand(AtomTag, owner.Intern(stop.Name));
            owner.EmitTuplePart(4, p, 6);
            EmitTupleArityGuard(6, 2, skip);
            owner.EmitTuplePart(4, v, 7);
            EmitTupleArityGuard(7, 2, skip);
            owner.EmitAtomTest(5, start.Name, skip);
            Project(6, 5);
            Project(7, 8);

            Erlang.Pattern.Variable[] roots = [key, vx, vy, px, py, value, center, relation, source];
            var slots = Enumerable.Range(0, roots.Length).ToList();

            int Y(Erlang.Pattern.Variable entry) => slots.IndexOf(Array.IndexOf(roots, entry));

            Expr.Call[] calls = [callA, callB, callC];
            var end = new[] { key, px, py, vx, vy, value };
            int[] lastUse = roots.Select(binding => end.Contains(binding) ? 2 * calls.Length :
                2 * Array.FindLastIndex(calls, call => call.Arguments.Any(arg => arg is Expr.Variable operand && operand.Name == binding.Name))).ToArray();
            bool[] initialized = roots.Select(_ => true).ToArray();
            EmitFrameAllocation(9, roots.Length);
            int[] live = [8, 7, 5, 6, 4, 3, 2, 1];
            for (int i = 0; i < live.Length; i++)
                SaveOutgoingX(live[i], i + 1);

            SaveRequestField(0, 0, Y(key));
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.EmitConstant(zero, 3);
            ReloadOutgoingY(Y(key), 0);
            var at = EmitBranchCall(callA, location);

            for (int index = 1; index < calls.Length; index++)
            {
                var next = calls[index];
                ReloadOutgoingY(Y(value), 1);
                for (int arg = next.Arguments.Count - 2; arg > 1; arg--)
                {
                    var input = (Expr.Variable)next.Arguments[arg];
                    ReloadOutgoingY(Y(roots.Single(variable => variable.Name == input.Name)), arg);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    next.Arguments.Count - 1
                );
                int site = index * 2 + 1;
                if (PlanCallFrameTrim(
                    slots,
                    lastUse,
                    initialized,
                    site - 2,
                    site,
                    false,
                    []
                ) is { } trim)
                {
                    // The source/destination ranges are disjoint. Schedule
                    // front to back while the key for x0 is still on stack.
                    foreach (var (from, to) in trim.Moves.Reverse())
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            from,
                            YRegisterTag,
                            to
                        );
                        slots[to] = slots[from];
                    }

                    slots.RemoveRange(0, trim.Removed);
                    EmitRangeTrim(trim.Removed, slots.Count);
                }

                ReloadOutgoingY(Y(key), 0);
                at = EmitBranchCall(next, at);
            }

            PairIntegrand[] axes = [x, y];
            for (int i = 0; i < axes.Length; i++)
            {
                int temp = i * 3;
                int old = 2 + 2 * i;
                owner.EmitTuplePart(0, i, 1 - i);
                ReadRealOperand(XRegisterTag, 1 - i, temp);
                if (i == 0)
                    ReadRealLiteral(axes[i].Step, 1);

                EmitRealBinary(
                    axes[i].Impulse,
                    temp,
                    1,
                    temp,
                    ref at
                );
                ReadRealOperand(YRegisterTag, Y(i == 0 ? vx : vy), old);
                EmitRealBinary(
                    axes[i].Accelerate,
                    old,
                    temp,
                    temp,
                    ref at
                );
                if (i == 0)
                    ReadRealLiteral(axes[i].Damping, 2);

                EmitRealBinary(
                    axes[i].Scale,
                    temp,
                    2,
                    i * 2,
                    ref at
                );
            }

            for (int i = 0; i < axes.Length; i++)
            {
                int temp = 3 - 2 * i;
                EmitRealBinary(
                    axes[i].Advance,
                    i * 2,
                    1,
                    temp,
                    ref at
                );
                ReadRealOperand(YRegisterTag, Y(i == 0 ? px : py), 4);
                EmitRealBinary(
                    axes[i].Displace,
                    4,
                    temp,
                    temp,
                    ref at
                );
            }

            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(0, update.Arity + 1 + 3 * 3, axes.Length * 2);
            SaveRealOperand(2, XRegisterTag, 0);
            SaveRealOperand(0, XRegisterTag, 1);
            SaveRealOperand(1, XRegisterTag, 2);
            SaveRealOperand(3, XRegisterTag, 3);
            owner.EmitTagMatchTuple(2, (XRegisterTag, 3), (XRegisterTag, 2));
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            EmitStackRecordUpdate(
                update.Arity,
                Y(value),
                false,
                (p, XRegisterTag, 2, TupleTypeBits),
                (v, XRegisterTag, 0, TupleTypeBits)
            );
            owner.EmitTagMatchTuple(0, (YRegisterTag, Y(key)), (XRegisterTag, 0));
            owner.EmitFrameReturn(slots.Count);
            Mark(skip);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void Project(int pair, int firstComponent)
            {
                owner.EmitTuplePart(pair, 0, firstComponent);
                EmitProjectionTest(IsFloat, firstComponent, skip);
                owner.EmitTuplePart(pair, 1, pair);
                EmitProjectionTest(IsFloat, pair, skip);
            }
        }
    }
}
