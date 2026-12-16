using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConsHeadAlternatives(FunctionDefinition function, int functionInfo)
        {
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
