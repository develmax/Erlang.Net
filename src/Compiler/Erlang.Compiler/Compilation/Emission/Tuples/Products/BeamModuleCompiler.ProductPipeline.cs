using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProductPipeline(
            Expr.Call? Prepare,
            Expr.Match Match,
            Expr.Call Checked,
            Expr.Call Split,
            Expr.Call Finish,
            Term? First,
            Term? Second
        );

        private ProductPipeline? ReadProductPipeline(Clause row, Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: var columns, Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable cursor,
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                            }, Value: Expr.Call check
                        } match,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable next,
                        Erlang.Pattern.Variable c]
                            }, Value: Expr.Call split
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable d, Value: Expr.Call finish },
                    Expr.Tuple { Items: [Expr.Variable key, var first, var second, _, _, _, _] } output]
                    } sequence
                }
                || columns.Count is not (1 or 2) || columns[^1] is not Erlang.Pattern.Variable field || mode.Name != key.Name
                || !DistinctBindings(
                    input,
                    mode,
                    field,
                    cursor,
                    a,
                    b,
                    next,
                    c,
                    d
                )
                || !MatchesVariables(check.Arguments, field, mode) || !MatchesVariables(split.Arguments, cursor)
                || !MatchesVariables(finish.Arguments, next) || !MatchesVariables(
                    output.Items.Skip(3).ToArray(),
                    a,
                    b,
                    c,
                    d
                )
                || !HasOrdinaryClosedTryTarget(check) || !HasOrdinaryClosedTryTarget(split) || !BindColumnCall(ref finish)
                || !HasFixedTupleCallResult(split, 2) || !EveryLocalExit(check, value =>
                    value is Expr.Tuple { Items.Count: >= 2 } or Expr.Literal { Value: TupleTerm { Items.Count: >= 2 } }))
            {
                return null;
            }

            if (columns.Count == 1 && sequence.Items.Count == 4 && TryFoldSourceConstant(first, out var x)
                && TryFoldSourceConstant(second, out var y))
            {
                return new ProductPipeline(
                    null,
                    match,
                    check,
                    split,
                    finish,
                    x,
                    y
                );
            }

            if (columns is not [Erlang.Pattern.Variable extra, _] || sequence.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                    Value: Expr.Call prepare
                }, _, _, _, _]
                || !DistinctBindings(
                    input,
                    mode,
                    field,
                    cursor,
                    a,
                    b,
                    next,
                    c,
                    d,
                    extra,
                    left,
                    right
                )
                || !MatchesVariables(prepare.Arguments, extra) || !MatchesVariables([first, second], left, right)
                || !HasOrdinaryClosedTryTarget(prepare) || !HasFixedTupleCallResult(prepare, 2))
            {
                return null;
            }

            return new ProductPipeline(
                prepare,
                match,
                check,
                split,
                finish,
                null,
                null
            );
        }

        // The second column is live across the optional first call.
        // Its slot becomes the returned pair, then the checked tuple and
        // the final field occupy the next available slots in either arm.
        // After try_case, the reason already lives in X1. Nested products
        // made solely from that reason and literals need no saved values.
        private bool TryEmitCaughtProduct(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Call guard,
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Call call, Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                        Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var trace]
                                }],
                                Body: var product
                            }]
                    }
                }]
                || kind.Name is not (ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit or ErlangExceptionClasses.Error)
                || !DistinctBindings(input, reason) || !IsEffectWildcard(trace) || !IsTypeCheck(guard, AutoImportNames.IsBinary, input.Name)
                || !MatchesVariables(call.Arguments, input) || !BindActionCall(ref call)
                || ExpandTuple(product) is not { } outer)
            {
                return false;
            }

            var wrappers = new List<IReadOnlyList<(int Input, Term? Constant)>>();
            var current = outer;
            while (true)
            {
                var nested = new List<(int Input, Term? Constant)>();
                Expr.Tuple? child = null;
                foreach (var field in current.Items)
                {
                    if (AttributeLiteral.TryNormalizeConstant(field, out var item))
                    {
                        nested.Add((-1, item));
                    }
                    else if (child is null && ExpandTuple(field) is { } next)
                    {
                        child = next;
                        nested.Add((0, null));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (child is null)
                {
                    return false;
                }

                wrappers.Add(nested);
                if (ReadSerialTupleFields(child, [reason.Name]) is { } fields)
                {
                    owner.Op(IsBinary, LabelTag, failure);
                    owner.Operand(XRegisterTag, 0);
                    EmitFrameAllocation(1, 1);
                    int handler = Label();
                    int unmatched = Label();
                    owner.Op(TryEnter, YRegisterTag, 0);
                    owner.Operand(LabelTag, handler);
                    EmitBranchCall(call, location);
                    owner.Op(TryEnd, YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                    Mark(handler);
                    owner.Op(TryCase, YRegisterTag, 0);
                    owner.Op(ExactEqualTest, LabelTag, unmatched);
                    owner.EmitTypedRegister(0, AtomTypeBits);
                    owner.LiteralOperand(kind);
                    EmitOwnedRecordHeap(fields.Count + 1 + wrappers.Sum(row => row.Count + 1), 2);
                    EmitResidentProduct(fields, 1, 0);
                    foreach (var wrapper in wrappers.AsEnumerable().Reverse())
                    {
                        EmitResidentProduct(wrapper, 0, 0);
                    }

                    owner.EmitFrameReturn(1);
                    Mark(unmatched);
                    owner.Op(Raise, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);

                    return true;
                }

                current = child;
            }
        }

        private void EmitResidentProduct(IReadOnlyList<(int Input, Term? Constant)> fields, int source, int target)
        {
            owner.EmitTupleHeader(XRegisterTag, fields.Count, target);
            foreach (var field in fields)
            {
                if (field.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, source);
                }
            }
        }

        // All products depending on the same extracted value can share
        // a single heap check. The last product consumes the projection.
        private bool TryEmitProjectedProductAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable list],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: var initial },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Variable value]
                            }, Value: Expr.Call { Arguments: [var argument] } call
                        },
                    .., Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                            Right: Expr.List { Tail: null } suffix
                        } append]
                    } sequence
                }]
                || suffix.Items.Count < 2 || suffix.Items.Count >= FirstReservedXRegister
                || sequence.Items.Count != suffix.Items.Count + 3 || !DistinctBindings(seed, list, value)
                || list.Name != prefix.Name || !AttributeLiteral.TryNormalizeConstant(initial, out var constant)
                || !BindActionCall(ref call) || !ReadConstant(argument, out var parameter))
            {
                return false;
            }

            bool ReadConstant(Expr item, out Term result)
            {
                if (item is Expr.Variable variable && variable.Name == seed.Name)
                {
                    result = constant;

                    return true;
                }

                return AttributeLiteral.TryNormalizeConstant(item, out result);
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { list.Name, seed.Name, value.Name };
            var products = new List<IReadOnlyList<(int Input, Term? Constant)>>();
            for (int i = 0; i < suffix.Items.Count; i++)
            {
                if (sequence.Items[i + 2] is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var expression }
                    || IsWildcard(name) || !names.Add(name.Name) || suffix.Items[i] is not Expr.Variable element || element.Name != name.Name
                    || ExpandTuple(expression) is not { } tuple)
                {
                    return false;
                }

                var fields = tuple.Items.Select(field => field is Expr.Variable v && v.Name == seed.Name
                    ? new Expr.Literal(constant) : field).ToArray();
                if (ReadSerialTupleFields(new Expr.Tuple(fields), [value.Name]) is not { } row)
                {
                    return false;
                }

                products.Add(row);
            }

            int failure = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(parameter, 0);
            var produced = EmitBranchCall(call, location);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitOwnedRecordHeap(products.Sum(row => row.Count + 1 + ConsHeapWords), 1);
            owner.EmitTuplePart(0, 1, 0);
            for (int i = 0; i < products.Count; i++)
            {
                EmitResidentProduct(products[i], 0, i == products.Count - 1 ? 0 : i + 1);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = products.Count - 1; i > 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, i), 0, i == 1 ? 1 : 0);
            }

            ReloadOutgoingY(0, 0);
            var at = produced;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(failure);
            if (produced != at)
            {
                owner.EmitLine(produced);
            }

            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        // Keep X0 unchanged on the short-list edge. Allocate only after
        // both cons tests and finish the pair after the recursive call.
        private bool TryEmitDelayedPairResult(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Call convert, Expr.Variable field] }], Tail: Expr.Call recur }
                },
                { Guard: null, Patterns: [var nil], Body: var empty }]
                || !IsEmptyColumn(nil) || !IsNilExpression(empty) || !DistinctBindings(key, value, rest)
                || field.Name != value.Name || !MatchesVariables(convert.Arguments, key) || !BindActionCall(ref convert)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest)
                || !BindActionCall(ref recur) || recur.Module is not null)
            {
                return false;
            }

            var signature = (function.Name, function.Arity);
            bool proper = owner.HasProperListEntryFact(signature, 0) || owner.HasListEntryFactWithCallResults(signature, 0);
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            EmitFrameAllocation(3, 2);
            owner.EmitListParts(
                2,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(convert, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(recur, at);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(done);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitProductPipeline(FunctionDefinition function)
        {
            if (CanUseEntryTypeFacts() && recursiveClosure is null && function.Arity == 1
                && (TryEmitCaughtProduct(function, owner.nextLabel - 2)
                    || TryEmitProjectedProductAppend(function)
                    || TryEmitDelayedPairResult(function, owner.nextLabel - 2)))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, ..] } select,
                        Clauses: [var longer, var shorter]
                    } choice
                }]
                || !DistinctBindings(input, mode) || source.Name != input.Name || !BindColumnCall(ref select)
                || !ReadSplitConstants(select, out var constants)
                || ReadProductPipeline(longer, input, mode) is not { Prepare: { } prepare } pair
                || ReadProductPipeline(shorter, input, mode) is not { Prepare: null } single)
            {
                return false;
            }

            int one = Label();
            int badPair = Label();
            int badSingle = Label();
            int miss = Label();
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            owner.EmitIndependentCallMoves(constants);
            var at = EmitBranchCall(select, location);
            EmitProjectList(
                0,
                1,
                2,
                miss
            );
            owner.EmitNonemptyList(2, one);
            owner.EmitListParts(
                2,
                YRegisterTag,
                2,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, miss);
            owner.MoveToX0(XRegisterTag, 1);
            var next = EmitBranchCall(prepare, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitArm(
                pair,
                next,
                1,
                badPair
            );
            Mark(one);
            owner.EmitNilTest(XRegisterTag, 2, miss);
            owner.MoveToX0(XRegisterTag, 1);
            EmitArm(
                single,
                at,
                2,
                badSingle
            );

            EmitBinaryDetailBadMatch(badPair, pair.Match, pair.Checked);
            EmitBinaryDetailBadMatch(badSingle, single.Match, single.Checked);
            EmitBinaryCaseFailure(choice, miss, 0);

            return true;

            void EmitArm(
                ProductPipeline pipeline,
                BeamSourceLocation previous,
                int slot,
                int fail
            )
            {
                ReloadOutgoingY(3, 1);
                var position = EmitBranchCall(pipeline.Checked, previous);
                EmitUnaryGuardInstruction(AutoImportNames.TupleSize, 0);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, slot);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    2,
                    MaxTupleArity
                );
                owner.Operand(BeamWire.IntegerTag, 3);
                owner.EmitTuplePart(0, 0, 0);
                position = EmitBranchCall(pipeline.Split, position);
                owner.EmitTuplePart(0, 0, 1);
                ProjectResultSlot(1, slot - 1);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(pipeline.Finish, position);
                EmitOwnedRecordHeap(8, 1);
                owner.EmitTuplePart(
                    slot,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    slot,
                    2,
                    2,
                    YRegisterTag
                );
                if (pipeline.Prepare != null)
                {
                    owner.EmitTuplePart(
                        2,
                        0,
                        3,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        2,
                        1,
                        4,
                        YRegisterTag
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 7);
                owner.Operand(YRegisterTag, 3);
                if (pipeline.Prepare != null)
                {
                    owner.Operand(XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 4);
                }
                else
                {
                    owner.LiteralOperand(pipeline.First!);
                    owner.LiteralOperand(pipeline.Second!);
                }

                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, slot - 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(4);
            }
        }
    }
}
