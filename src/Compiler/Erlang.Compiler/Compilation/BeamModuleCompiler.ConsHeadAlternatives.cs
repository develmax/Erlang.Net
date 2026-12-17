using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedConsPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: AliasPattern nested }],
                    Guard: Expr.Call { Function: AutoImportNames.IsTuple, Arguments: [Expr.Variable test] } guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.OrElse, Left: var comparison,
                            Right: Expr.Call
                            {
                                Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                                Arguments: [Expr.Tuple { Items: [var reason, Expr.Tuple { Items: [Expr.Variable bad, var expected] }] }]
                            } error
                        },
                        Expr.Tuple { Items: [Expr.Tuple { Items: [var prefix, Expr.Variable cells] }, var suffix] }]
                    }
                },
                {
                    Guard: null, Patterns: [AliasPattern tagged],
                    Body: Expr.Tuple { Items: [Expr.Variable pair, Expr.Variable field] }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable argument],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable item], Tail: null }] } predicate
                    } decision
                }]
                || !TryReadPatternAlias(nested, out var tail, out var list)
                || list is not Pattern.List { Items: [Pattern.Variable second], Tail: var ignored }
                || ignored is not (Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || !DistinctBindings(head, tail, second) || !owner.ResolvesErlangBif(guard)
                || test.Name != second.Name || bad.Name != head.Name || cells.Name != tail.Name
                || !TryReadPatternAlias(tagged, out var whole, out var tuple)
                || tuple is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }
                || !DistinctBindings(whole, value) || pair.Name != whole.Name || field.Name != value.Name
                || !DistinctBindings(argument) || item.Name != argument.Name || !HasOrdinaryClosedTryTarget(predicate)
                || !BooleanChain(predicate, []) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Tuple { Items: [Expr.Tuple { Items: [var wrap, Expr.Variable first] }, Expr.Variable last] }
                || no is not Expr.Tuple { Items: [Expr.Variable other, var fallback] }
                || first.Name != argument.Name || last.Name != argument.Name || other.Name != argument.Name
                || !TryFoldSourceConstant(reason, out var errorTag)
                || !TryFoldSourceConstant(expected, out var wanted)
                || !TryFoldSourceConstant(prefix, out var data)
                || !TryFoldSourceConstant(suffix, out var result)
                || !TryFoldSourceConstant(wrap, out var wrapper)
                || !TryFoldSourceConstant(fallback, out var alternative))
            {
                return false;
            }

            var keys = new List<(Term Value, bool Exact)>();
            if (!ReadConsHeadKeys(comparison, head.Name, keys) || keys.Count != 1)
            {
                return false;
            }

            // Reject a cons by jumping past disjoint tuple rows. A failed
            // comparison inside the selected body must raise instead.
            int raise = Label();
            int record = Label();
            int otherwise = Label();
            int negative = Label();
            owner.EmitNonemptyList(0, record);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, otherwise);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsTuple, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 3);
            owner.Op(keys[0].Exact ? ExactEqualTest : NumericEqualTest, LabelTag, raise);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(keys[0].Value);
            EmitOwnedRecordHeap(6, 3);
            Wrap(data, XRegisterTag, 2);
            AppendLiteral(XRegisterTag, 0, result);
            owner.instructions.WriteByte(Return);

            Mark(raise);
            EmitOwnedRecordHeap(6, 2);
            AppendLiteral(XRegisterTag, 1, wanted);
            Wrap(errorTag, XRegisterTag, 0);
            EmitPreparedTail(error, location);

            Mark(record);
            owner.EmitRecordTest(
                otherwise,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            // Only the catch-all row needs a continuation and a saved input.
            Mark(otherwise);
            EmitFrameAllocation(1, 1, 2);
            SaveOutgoingX(0, 0);
            EmitFormattingSingleton(XRegisterTag, 0);
            EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
            EmitOwnedRecordHeap(6, 0);
            Wrap(wrapper, YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(negative);
            EmitOwnedRecordHeap(3, 0);
            AppendLiteral(YRegisterTag, 0, alternative);
            owner.EmitFrameReturn(1);

            return true;

            void Wrap(Term literal, int registerTag, int index)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(literal);
                owner.Operand(registerTag, index);
            }

            void AppendLiteral(int registerTag, int index, Term literal)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(registerTag, index);
                owner.LiteralOperand(literal);
            }
        }

        private bool TryEmitConsHeadAlternatives(FunctionDefinition function, int functionInfo)
        {
            if (TryEmitGuardedConsPrefix(function))
            {
                return true;
            }

            if (TryEmitNestedCellScan(function, functionInfo) || TryEmitConsHeadLiteralDispatch(function, functionInfo))
            {
                return true;
            }

            if (function.Arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                { Guard: { } guard, Body: Expr.Call call } cons,
                { Guard: null } rejected,
                { Guard: null } empty
                ]
                || !AttributeLiteral.TryNormalizeConstant(rejected.Body, out Term failureValue)
                || !AttributeLiteral.TryNormalizeConstant(empty.Body, out Term emptyValue))
            {
                return false;
            }

            int input = Array.FindIndex(cons.Patterns.ToArray(), pattern => pattern is Erlang.Pattern.List);
            if (input < 0 || cons.Patterns[input] is not Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                || rejected.Patterns[input] is not Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable unusedHead], Tail: Erlang.Pattern.Variable unusedTail }
                || ListEntryTest(empty.Patterns[input]) != IsNil
                || !HasDistinctVariables(
                    cons,
                    input,
                    head,
                    tail
                )
                || !HasDistinctVariables(
                    rejected,
                    input,
                    unusedHead,
                    unusedTail
                )
                || !HasDistinctVariables(empty, input))
            {
                return false;
            }

            string[] parameters = cons.Patterns.Select((pattern, index) => index == input
                ? tail.Name : ((Erlang.Pattern.Variable)pattern).Name).ToArray();
            var keys = new List<(Term Value, bool Exact)>();
            if (!ReadConsHeadKeys(guard, head.Name, keys) || keys.Count < 2
                || ReadEntryCall(call, parameters, allowControlTransfer: true) is not { } target)
            {
                return false;
            }

            int success = Label();
            int failure = Label();
            int noCons = Label();
            int headRegister = function.Arity;
            owner.EmitNonemptyList(input, noCons);
            bool usesTail = call.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == tail.Name);
            if (usesTail)
            {
                owner.EmitListParts(
                    input,
                    XRegisterTag,
                    headRegister,
                    XRegisterTag,
                    input
                );
            }
            else
            {
                owner.Op(GetHead, XRegisterTag, input);
                owner.Operand(XRegisterTag, headRegister);
            }

            EmitConsHeadKeys(
                keys,
                headRegister,
                success,
                failure
            );
            Mark(success);
            EmitRegisterTailCall(target);
            Mark(failure);
            owner.EmitConstant(failureValue, 0);
            owner.instructions.WriteByte(Return);
            Mark(noCons);
            if (!HasProperListEntry(function, input))
            {
                owner.EmitNilTest(XRegisterTag, input, functionInfo);
            }

            owner.EmitConstant(emptyValue, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitConsHeadKeys(
            List<(Term Value, bool Exact)> keys,
            int headRegister,
            int success,
            int failure
        )
        {
            for (int index = 0; index < keys.Count; index++)
            {
                var (value, exact) = keys[index];
                bool last = index == keys.Count - 1;
                byte opcode = exact
                    ? last ? ExactEqualTest : ExactNotEqualTest
                    : last ? NumericEqualTest : NumericNotEqualTest;
                owner.Op(opcode, LabelTag, last ? failure : success);
                owner.Operand(XRegisterTag, headRegister);
                owner.LiteralOperand(value);
            }
        }

        private static bool ReadConsHeadKeys(Expr guard, string name, List<(Term Value, bool Exact)> keys)
        {
            return ReadKeys(guard);

            bool ReadKeys(Expr expression)
            {
                if (expression is Expr.GuardAlternatives guards)
                {
                    return guards.Items.All(ReadKeys);
                }

                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } alternatives)
                {
                    return ReadKeys(alternatives.Left) && ReadKeys(alternatives.Right);
                }

                if (expression is not Expr.Binary
                    { Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: var left, Right: var right } comparison)
                {
                    return false;
                }

                Expr? constant = left is Expr.Variable tested && tested.Name == name ? right
                    : right is Expr.Variable other && other.Name == name ? left : null;
                if (constant is null || !AttributeLiteral.TryNormalizeConstant(constant, out Term value)
                    || value is not (Atom or Integer))
                {
                    return false;
                }

                keys.Add((value, comparison.Operator == ErlangOperators.ExactEqual));

                return true;
            }
        }

        private bool TryEmitNestedCellScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [BitPattern
                        {
                            Segments: [
                            { Value: Erlang.Pattern.Variable octet, Specification: var size },
                            { Value: Erlang.Pattern.Variable remainder, Specification: var bytes }]
                        }],
                        Tail: Erlang.Pattern.Variable outer
                    }], Body: Expr.Call binary
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable rest }],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Call nested
                },
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } skip }],
                    Body: var stopped
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var unused], Tail: Erlang.Pattern.Variable next }],
                    Body: Expr.Call retry
                },
                { Guard: null, Patterns: [var nil], Body: var done }]
                || !IsByte(size) || !HasBinaryRemainder(bytes) || !IsEffectWildcard(skip) || !IsEffectWildcard(unused)
                || IsWildcard(head) || IsWildcard(next) || !IsEmptyListPattern(nil)
                || !TryFoldSourceConstant(stopped, out var match) || !TryFoldSourceConstant(done, out var empty)
                || !Splice(
                    binary,
                    octet,
                    remainder,
                    outer
                )
                || !Splice(
                    nested,
                    first,
                    rest,
                    tail
                )
                || retry.DynamicRemote || retry.Module is not null || retry.Function != function.Name
                || !MatchesVariables(retry.Arguments, next) || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            var keys = new List<(Term Value, bool Exact)>();
            if (!ReadConsHeadKeys(guard, head.Name, keys) || keys.Count < 2)
            {
                return false;
            }

            // Prepending a pair or continuing with the tail preserves a
            // proper list. Unknown seeds still require a nil test on exit.
            bool proper = HasOnlyLocalCalls(
                function,
                1,
                (_, call) =>
                ReferenceEquals(call, binary) || ReferenceEquals(call, nested) || ReferenceEquals(call, retry)
                || call.Arguments[0] is Expr.List { Tail: null }
            );
            int end = Label();
            int cons = Label();
            int scalar = Label();
            int accepted = Label();
            int advance = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );

            // Failing to start a match admits a cons. Once the input is a
            // bitstring, a failed width check can skip the cons alternative.
            owner.Op(StartBinaryMatch, LabelTag, cons);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 2);
            EmitBitMatchHeader(
                2,
                scalar,
                13,
                ByteMatrixWidth,
                ByteMatrixWidth
            );
            EmitBitSegment(
                size,
                ByteMatrixWidth,
                3,
                XRegisterTag,
                1
            );
            EmitByteTailOperands(3, 2);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 3);
            Prepend(1, 2);

            Mark(cons);
            owner.EmitNonemptyList(1, scalar);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            Prepend(2, 1);

            Mark(scalar);
            EmitConsHeadKeys(
                keys,
                1,
                accepted,
                advance
            );
            Mark(accepted);
            owner.EmitLiteralReturn(match);
            Mark(advance);
            EmitTailLocal(entry, 1, null);
            Mark(end);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }
            owner.EmitLiteralReturn(empty);

            return true;

            bool Splice(
                Expr.Call call,
                Erlang.Pattern.Variable a,
                Erlang.Pattern.Variable b,
                Erlang.Pattern.Variable c
            ) =>
                !call.DynamicRemote && call.Module is null && call.Function == function.Name && DistinctBindings(a, b, c)
                && call.Arguments is [Expr.List { Items: [Expr.Variable x, Expr.Variable y], Tail: Expr.Variable z }]
                && x.Name == a.Name && y.Name == b.Name && z.Name == c.Name;

            void Prepend(int a, int b)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, b), 0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, a), 0, 0);
                EmitTailLocal(entry, 1, null);
            }
        }

        private static bool HasDistinctVariables(Clause clause, int excluded, params Erlang.Pattern.Variable[] fields)
        {
            var variables = clause.Patterns.Where((_, index) => index != excluded).ToArray();

            return variables.All(pattern => pattern is Erlang.Pattern.Variable)
                && HasUnconditionalParameters(clause with { Patterns = [.. variables, .. fields] });
        }
    }
}
