using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedCallRegions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.Clauses is [{ Guard: null } row] && HasUnconditionalParameters(row))
            {
                return TryEmitResolvedPairResult(row) || TryEmitCheckedLiteralBranch(row)
                    || TryEmitDictionaryEffects(row) || TryEmitSingletonSelfArgument(row);
            }

            return TryEmitDelayedFieldTail(function);
        }

        // Drop an identity clause only if its key cannot reach the rewritten row.
        private bool TryEmitResolvedPairResult(Clause row)
        {
            if (row.Body is not Expr.Case
                {
                    Value: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom unchanged }, Erlang.Pattern.Variable field] }],
                        Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable same] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom changed },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Variable input] }
                                ]
                        }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom output }, Expr.Variable replacement] }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable result }
                    ]
                }
                || !unchanged.Equals(tag.Value) || unchanged.Equals(changed) || field.Name != same.Name
                || replacement.Name != input.Name || result.Name != fallback.Name)
            {
                return false;
            }

            string[] names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            if (new[] { field, input, fallback }.Any(v => IsWildcard(v) || names.Contains(v.Name))
                || ReadEntryCall(read, names) is not { } plan)
            {
                return false;
            }

            int identity = Label();
            EmitFrameAllocation(names.Length, 0);
            EmitEntryCall(plan);
            owner.EmitTupleCheck(0, 2, identity);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, changed.Name, identity);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                identity,
                XRegisterTag,
                1,
                nested,
                2
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 1, 0);
            EmitWrappingPair(output, 0);
            owner.EmitFrameReturn(0);
            Mark(identity);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitCheckedLiteralBranch(Clause row)
        {
            if (row.Patterns.Count != 0 || row.Body is not Expr.Case
                {
                    Value: Expr.Call probe, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom gate }],
                        Body: Expr.Sequence { Items: [_, .., Expr.Literal success] } region
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal fallback }
                    ]
                }
                || ReadEntryCall(probe, []) is not { } start)
            {
                return false;
            }

            var literals = new Dictionary<string, Term>(StringComparer.Ordinal);
            var steps = new List<(EntryCall Plan, Atom Tag)>();
            foreach (var item in region.Items.SkipLast(1))
            {
                if (item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var value }
                    && !IsWildcard(name) && AttributeLiteral.TryNormalizeConstant(value, out var term) && literals.TryAdd(name.Name, term))
                {
                    continue;
                }

                if (item is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom expected }, var ignore] },
                        Value: Expr.Call call
                    } || !IsEffectWildcard(ignore))
                {
                    return false;
                }

                var args = call.Arguments.Select(arg => arg is Expr.Variable input && literals.TryGetValue(input.Name, out var literal)
                    ? new Expr.Literal(literal) : arg).ToArray();
                if (ReadEntryCall(call with { Arguments = args }, []) is not { } check)
                {
                    return false;
                }

                steps.Add((check, expected));
            }

            if (steps.Count == 0)
            {
                return false;
            }

            int skip = Label();
            var failures = new Stack<(int Label, BeamSourceLocation At)>();
            EmitFrameAllocation(0, 0);
            EmitEntryCall(start);
            var at = CallLocation(probe, location);
            owner.EmitAtomTest(0, gate.Name, skip);
            foreach (var (plan, tag) in steps)
            {
                EmitEntryCall(plan, at);
                at = CallLocation(plan.Call, at);
                int failed = Label();
                failures.Push((failed, at));
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
            }

            owner.EmitConstant(success.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);
            foreach (var (label, source) in failures)
            {
                Mark(label);
                if (source != at)
                {
                    owner.EmitLine(source);
                }
                owner.Op(BadMatch, XRegisterTag, 0);
                at = source;
            }

            return true;
        }

        private bool TryEmitDelayedFieldTail(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                    Body: Expr.Sequence { Items: [Expr.Call { Arguments.Count: 0 } effect, Expr.Call tail] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable result }
            ]
                || !ReadOnlyField(tuple, out int index, out var tag) || tuple.Items[index] is not Erlang.Pattern.Variable field
                || !DistinctBindings(field) || IsWildcard(fallback) || result.Name != fallback.Name
                || ReadEntryCall(effect, []) is not { } run
                || tail.Arguments.OfType<Expr.Tuple>().Where(t => t.Items.Any(v => v is Expr.Variable)).ToArray() is not
                    [Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable input] } pair]
                || input.Name != field.Name)
            {
                return false;
            }

            int destination = Array.IndexOf(tail.Arguments.ToArray(), pair);
            if (destination <= 0 || ReadEntryCall(tail, [], preparedOperand: destination) is not { } plan)
            {
                return false;
            }

            int identity = Label();
            owner.EmitRecordTest(
                identity,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            EmitBranchFrame(1, 0);
            EmitEntryCall(run);
            EmitOwnedRecordHeap(3, 0);
            EmitSavedRecordField(0, index, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, destination);
            owner.LiteralOperand(marker.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants);
            EmitPreparedFrameTail(plan, CallLocation(effect, location), 1);
            Mark(identity);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitDictionaryProbe(int key, int destination)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.Operand(XRegisterTag, key);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitDictionaryEffects(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable input]
                || row.Body is not Expr.Case
                {
                    Value: var probe, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal absent },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable found],
                        Body: Expr.Sequence { Items: [Expr.Call use, Expr.Call notify, Expr.Literal done] }
                    }
                    ]
                }
                || !DistinctBindings(input, found) || !IsDirectStateBif(probe, AutoImportNames.Get, input.Name)
                || !MatchesVariables(use.Arguments, found, input) || !TryResolveOrdinaryCallTarget(use, out var module)
                || !MatchesVariables(notify.Arguments, input)
                || !TryResolveOrdinaryCallTarget(notify, out var target)
                    && !IsDirectStateBif(notify, AutoImportNames.Unlink, input.Name))
            {
                return false;
            }

            int present = Label();
            EmitDictionaryProbe(0, 1);
            owner.EmitAtomTest(1, missing.Name, present);
            owner.EmitLiteralReturn(absent.Value);
            Mark(present);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(use with { Module = module }, location);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(notify with { Module = IsDirectStateBif(notify, AutoImportNames.Unlink, input.Name) ? ErlangModuleNames.Module : target }, at);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitSingletonSelfArgument(Clause row)
        {
            if (row.Patterns.Count == 0 || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable self,
                        Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } read
                    },
                        Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [var primitive, Expr.List { Items: [Expr.Variable caller], Tail: null }]
                        } start,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                            Body: Expr.Call tail
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                            Body: Expr.Tuple { Items: [Expr.Variable rejected, Expr.Variable retained] }
                        }
                            ]
                    }
                    ]
                }
                || !owner.ResolvesErlangBif(read) || !AttributeLiteral.TryNormalizeConstant(primitive, out var fixedValue)
                || !TryResolveOrdinaryCallTarget(start, out var module)
                || caller.Name != self.Name || other.Name != rejected.Name)
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().Reverse().ToArray();
            string[] saved = args.Select(v => v.Name).ToArray();
            int last = Array.IndexOf(saved, retained.Name);
            int prepared = Array.FindIndex(tail.Arguments.ToArray(), arg => arg is Expr.Variable v && v.Name == field.Name);
            if (last < 0 || prepared < 0 || !DistinctBindings([.. args, self, field]) || !DistinctBindings([.. args, self, other])
                || ReadEntryCall(
                    tail,
                    [],
                    saved,
                    preparedOperand: prepared
                ) is not { } plan)
            {
                return false;
            }

            int alternate = Label();
            EmitFrameAllocation(args.Length, args.Length, 2);
            for (int index = 0; index < args.Length; index++)
            {
                SaveOutgoingX(args.Length - 1 - index, index);
            }

            EmitReceiverSelf(0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(fixedValue, 0);
            var at = EmitBranchCall(start with { Module = module }, location);
            owner.EmitRecordTest(
                alternate,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, prepared);
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, plan.SavedInputs);
            EmitPreparedFrameTail(plan, at, args.Length);
            Mark(alternate);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, last);
            owner.EmitFrameReturn(args.Length);

            return true;
        }
    }
}
