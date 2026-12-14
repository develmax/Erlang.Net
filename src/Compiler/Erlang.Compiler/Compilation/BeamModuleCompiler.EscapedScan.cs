using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Merge adjacent rows with the same recursive continuation.
        // Keep the original list live if the final row can return it.
        private bool TryEmitEscapedScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 5
                || function.Clauses[0] is not { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable initial], Body: var finish }
                || !IsEmptyListPattern(nil) || IsWildcard(initial)
                || function.Clauses[1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer marker },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable rest
                    },
                        Erlang.Pattern.Variable state],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Call high, Right: Expr.Literal { Value: Integer factor }
                                } product, Right: Expr.Call low
                            } sum], Tail: Expr.Variable suffix
                        }, Expr.Variable forwarded]
                    } recurse
                }
                || !BindOnce(
                    [],
                    first,
                    second,
                    rest,
                    state
                ) || forwarded.Name != state.Name || suffix.Name != rest.Name
                || !Self(recurse) || !MatchesVariables(high.Arguments, first) || !MatchesVariables(low.Arguments, second)
                || !NumericResult(high) || !NumericResult(low)
                || ReadOrderedScan(function.Clauses.Skip(2).SkipLast(2)) is not { } scan || !Self(scan.Next)
                || function.Clauses[^2] is not
                {
                    Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable acc], Guard: { } guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call expand
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable remaining, Expr.List
                            {
                                Items: [Expr.Variable x, Expr.Variable y,
                            Expr.Literal literal], Tail: Expr.Variable keep
                            }]
                        } append]
                    }
                }
                || !BindOnce(
                    [],
                    head,
                    tail,
                    acc,
                    a,
                    b
                ) || !MatchesVariables(expand.Arguments, head)
                || !HasOrdinaryClosedTryTarget(expand) || !localFunctions[(expand.Function, 1)].Clauses.All(PairResult)
                || !Self(append) || remaining.Name != tail.Name || x.Name != b.Name || y.Name != a.Name || keep.Name != acc.Name
                || ReadConjuncts(guard) is not [var start, var end, .. var exclusions]
                || ReadInclusiveListIntegerBound(start, head.Name, true) is not long lower
                || ReadInclusiveListIntegerBound(end, head.Name, false) is not long upper || lower > upper
                || lower < BeamBinaryExtractRangeLimits.MinimumEncodedInteger || upper > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || function.Clauses[^1] is not { Guard: null } fallback)
            {
                return false;
            }

            var excluded = new SortedDictionary<long, Integer>();
            foreach (var condition in exclusions)
            {
                if (condition is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable input,
                        Right: Expr.Literal { Value: Integer key }
                    } || input.Name != head.Name
                    || key.Value < lower || key.Value > upper || !excluded.TryAdd((long)key.Value, key))
                {
                    return false;
                }
            }

            bool retain = HasUnconditionalParameters(fallback);
            Action<int, int> finishScan;
            if (retain && finish is Expr.Tuple { Items: [var empty, Expr.Variable result] }
                && IsNilExpression(empty) && initial.Name == result.Name && fallback.Body is Expr.Tuple pair
                && MatchesVariables(pair.Items, fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                finishScan = (emptyInput, reject) =>
                {
                    Mark(emptyInput);
                    EmitProjectionTest(IsNil, 0, reject);
                    ReturnPair(() => owner.LiteralOperand(Nil.Value));
                    Mark(reject);
                    ReturnPair(() => owner.Operand(XRegisterTag, 0));
                };
            }
            else if (!retain && finish is Expr.Call reverse && MatchesVariables(reverse.Arguments, initial)
                && BindColumnCall(ref reverse) && fallback.Patterns is [Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable more }, Erlang.Pattern.Variable saved]
                && IndependentVariables([item, more, saved]) && TryFoldSourceConstant(fallback.Body, out var error))
            {
                finishScan = (emptyInput, reject) =>
                {
                    Mark(reject);
                    owner.EmitLiteralReturn(error);
                    Mark(emptyInput);
                    EmitProjectionTest(IsNil, 0, failure);
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitPreparedTail(reverse, location);
                };
            }
            else
            {
                return false;
            }

            int emptyInput = Label();
            int ordinary = Label();
            int convert = Label();
            int reject = Label();
            int tailRegister = retain ? 3 : 0;
            int live = retain ? 4 : 3;
            owner.EmitNonemptyList(0, emptyInput);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, tailRegister);
            EmitExactInput(2, marker, ordinary);
            owner.EmitNonemptyList(tailRegister, ordinary);
            owner.Op(GetList, XRegisterTag, tailRegister);
            owner.Operand(XRegisterTag, live);
            owner.Operand(XRegisterTag, live + 1);
            owner.EmitNonemptyList(live + 1, ordinary);
            EmitGeneralFrame(live + 2, 3, 4);
            SaveOutgoingX(1, 3);
            owner.Op(GetList, XRegisterTag, live + 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, live);
            var at = EmitBranchCall(high, location);
            owner.EmitArithmeticLine(product.SourceLine, ref at);
            EmitCheckedArithmetic(product.Operator, 1);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(factor);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            at = EmitBranchCall(low, at);
            owner.EmitArithmeticLine(sum.SourceLine, ref at);
            EmitCheckedArithmetic(sum.Operator, 1);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            EmitTerminalCallTail(
                recurse,
                null,
                true,
                3
            );
            Mark(ordinary);
            EmitOrderedScan(scan, 2, convert);
            EmitOwnedRecordHeap(ConsHeapWords, live);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            if (retain)
            {
                owner.MoveToX0(XRegisterTag, tailRegister);
            }

            EmitPreparedTail(scan.Next, location);
            Mark(convert);
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(Term.I(lower));
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.LiteralOperand(Term.I(upper));
            owner.EmitTypedRegister(2, AnyTypeBits, lower: lower);
            if (excluded.Count > 0)
            {
                int pass = Label();
                owner.EmitMembershipSelect(
                    2,
                    pass,
                    excluded.Values.Select(key => ((Term)key, reject)),
                    NumberTypeBits,
                    (lower, upper)
                );
                Mark(pass);
            }

            EmitFrameAllocation(live, 2);
            SaveOutgoingX(tailRegister, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(expand, location);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(literal.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                append,
                null,
                true,
                2
            );
            finishScan(emptyInput, reject);

            return true;

            bool Self(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call);

            bool NumericResult(Expr.Call call) => HasOrdinaryClosedTryTarget(call)
                && localFunctions[(call.Function, 1)].Clauses.All(row => row.Body is Expr.Binary
                { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply });

            static bool PairResult(Clause row) => row.Body is Expr.Tuple { Items.Count: 2 }
                or Expr.Sequence { Items: [.., Expr.Tuple { Items.Count: 2 }] };

            void ReturnPair(Action firstField)
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                firstField();
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
