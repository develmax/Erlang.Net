using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_call_types places the key type at a known tuple position.
        // For a singleton integer OTP 29 also removes a redundant literal
        // match. This is local to keyfind and does not change exact equality.
        private static bool ReadTaggedKeyMatch(
            Expr.Match binding,
            Erlang.Pattern.Variable input,
            out Expr.Call search,
            out Erlang.Pattern result
        )
        {
            search = null!;
            result = null!;
            if (binding is not
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal expected, var field] },
                    Value: Expr.Call
                    {
                        Module: LookupListModule, Function: KeyFindFunction, DynamicRemote: false,
                        Arguments: [Expr.Literal key, Expr.Literal { Value: Integer position }, Expr.Variable source]
                    } call
                }
                || input.Name != source.Name || !position.Value.IsOne
                || key.Value is not (Atom or Integer) || !key.Value.Equals(expected.Value))
                return false;

            search = call;
            result = field;

            return true;
        }

        private void EmitConstrainedKeyPair(Expr.Call call, int failure)
        {
            if (call.Arguments[0] is Expr.Literal { Value: Atom tag })
            {
                owner.RecordConstrainedKeyFindTupleTest(failure, 2, tag);
                EmitTupleArityGuard(0, 2, failure);

                return;
            }

            // Only atom keys narrow to a tagged tuple in beam_ssa_type.
            owner.Op(IsTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
        }

        private BeamSourceLocation EmitKeyMatchStart(Expr.Call call, int arity)
        {
            EmitFrameAllocation(arity, arity + 1);
            EmitFrameInitialization(0, 1);
            for (int i = arity - 1; i >= 0; i--)
                SaveOutgoingX(i, arity - i);

            owner.EmitConstant(((Expr.Literal)call.Arguments[1]).Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);

            return EmitBranchCall(call, location);
        }

        private bool TryEmitKeyMatchRewrite(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match start, Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable rebuilt,
                            Value: Expr.Tuple { Items: [.., Expr.List { Tail: null, Items: [Expr.Call transform] }] } tuple
                        },
                        Expr.Call
                        {
                            Arguments: [var first, var second, Expr.Variable original, Expr.Tuple
                            {
                                Items: [Expr.Literal tag, Expr.Variable changed]
                            }]
                        } forward]
                    }
                }]
                || !ReadTaggedKeyMatch(
                    start,
                    input,
                    out var search,
                    out var pattern
                )
                || pattern is not Erlang.Pattern.Tuple
                {
                    Items: [_, .., Erlang.Pattern.List
                    {
                        Tail: null, Items: [
                    Erlang.Pattern.Variable element]
                    }]
                } values
                || values.Items.Count != tuple.Items.Count || values.Items.Count >= FirstReservedXRegister
                || !DistinctBindings(
                    input,
                    context,
                    element,
                    rebuilt
                )
                || !IndependentVariables(
                    values.Items.SkipLast(1),
                    input,
                    context,
                    element,
                    rebuilt
                )
                || !MatchesVariables(transform.Arguments, element, context) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !TryResolveOrdinaryCallTarget(forward, out _) || original.Name != input.Name || changed.Name != rebuilt.Name
                || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(second, out var b))
                return false;

            var prefix = values.Items.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (prefix.Any(IsWildcard) || !MatchesVariables(tuple.Items.SkipLast(1).ToArray(), prefix))
                return false;

            int bad = Label();
            var at = EmitKeyMatchStart(search, 2);
            EmitConstrainedKeyPair(search, bad);
            SaveRequestField(0, 1, 0);
            EmitTupleShapeTest(
                YRegisterTag,
                0,
                values.Items.Count,
                bad
            );
            EmitSavedRecordField(0, prefix.Length, 1);
            owner.EmitNonemptyList(1, bad);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, bad);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(transform, at);
            EmitOwnedRecordHeap(tuple.Items.Count + 1 + ConsHeapWords + 3, 1);
            for (int i = 0; i < prefix.Length; i++)
                EmitSavedRecordField(0, i, i + 1);

            EmitWindowSingleton(XRegisterTag, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            for (int i = 0; i < prefix.Length; i++)
                owner.Operand(XRegisterTag, i + 1);

            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(b, 1);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(a, 0);
            EmitProtectedProjectionTail(forward, 2, at);
            EmitBinaryDetailBadMatch(bad, start, search);

            return true;
        }

        private bool TryEmitPairedKeyMatches(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable tag, ..],
                    Body: Expr.Sequence { Items: [Expr.Match first, Expr.Match second, ..] } body
                } clause]
                || !ReadTaggedKeyMatch(
                    first,
                    input,
                    out var left,
                    out var a
                ) || !ReadTaggedKeyMatch(
                    second,
                    input,
                    out var right,
                    out var b
                )
                || a is not Erlang.Pattern.Variable one || b is not Erlang.Pattern.Variable two || !DistinctBindings(
                    input,
                    tag,
                    one,
                    two
                ))
                return false;

            Action<BeamSourceLocation> emit;
            if (clause.Patterns.Count == 2 && body.Items is [_, _, Expr.Tuple { Items: [var message, Expr.List { Tail: null } list] }]
                && TryFoldSourceConstant(message, out var template) && MatchesVariables(
                    list.Items,
                    tag,
                    one,
                    two
                ))
            {
                emit = _ =>
                {
                    EmitOwnedRecordHeap(3 * ConsHeapWords + 3, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitSavedRecordField(1, 1, 1);
                    EmitWindowSingleton(XRegisterTag, 0, 0);
                    EmitDigitCons(XRegisterTag, 1);
                    EmitDigitCons(YRegisterTag, 0);
                    EmitMatchPair(template);
                    owner.EmitFrameReturn(2);
                };
            }
            else if (clause.Patterns is [_, _, Erlang.Pattern.Variable options]
                && ReadOptionalKeySuffix(
                    function,
                    body,
                    input,
                    tag,
                    options,
                    one,
                    two
                ) is { } plan)
                emit = plan;
            else
                return false;

            int failFirst = Label();
            int failSecond = Label();
            int count = function.Arity;
            var at = EmitKeyMatchStart(left, count);
            SaveOutgoingX(0, 0);
            EmitConstrainedKeyPair(left, failFirst);
            owner.EmitConstant(((Expr.Literal)right.Arguments[1]).Value, 1);
            ReloadOutgoingY(count, 2);
            if (count == 2)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    count
                );
                EmitRangeTrim(1, count);
            }
            else
                ClearDetailSlots(count);

            owner.EmitConstant(((Expr.Literal)right.Arguments[0]).Value, 0);
            at = EmitBranchCall(right, at);
            EmitConstrainedKeyPair(right, failSecond);
            emit(at);
            if (count == 2 && second.SourceLine == at.Line && (second.PreprocessorFile ?? at.File) == at.File)
            {
                Mark(failSecond);
                owner.Op(BadMatch, XRegisterTag, 0);
            }
            else
                EmitBinaryDetailBadMatch(failSecond, second, right);

            EmitBinaryDetailBadMatch(failFirst, first, left);

            return true;
        }

        private Action<BeamSourceLocation>? ReadOptionalKeySuffix(
            FunctionDefinition function,
            Expr.Sequence body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable tag,
            Erlang.Pattern.Variable options,
            Erlang.Pattern.Variable one,
            Erlang.Pattern.Variable two
        )
        {
            if (body.Items is not [_, _, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable args, Value: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable map] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal sentinel],
                            Body: Expr.List { Tail: null, Items: [Expr.Variable only] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable extra],
                            Body: Expr.List { Tail: null } longer
                        }]
                    }
                },
                    Expr.Tuple
                {
                    Items: [
                        Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var header,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call format, Right: var end } join
                    },
                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } prefix, Right: Expr.Variable suffix }]
                }]
                || !DistinctBindings(
                    input,
                    tag,
                    options,
                    one,
                    two,
                    extra,
                    args
                ) || !owner.CoreMapCallsEnabled
                || lookup is not { Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false }
                    && !(lookup.Function == AutoImportNames.MapGet && owner.ResolvesErlangBif(lookup))
                || options.Name != map.Name || only.Name != two.Name || !MatchesVariables(longer.Items, two, extra)
                || !MatchesVariables(prefix.Items, tag, one) || suffix.Name != args.Name || !MatchesVariables(format.Arguments, options)
                || !TryResolveOrdinaryCallTarget(format, out _) || !TryFoldSourceConstant(header, out var head)
                || !TryFoldSourceConstant(end, out var tail))
                return null;

            bool known = HasClosedMapSource(function, 2);

            return at =>
            {
                int extend = Label();
                int finish = Label();
                owner.EmitCallLine(lookup, at);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
                owner.LiteralOperand(key.Value);
                if (known)
                    owner.EmitTypedRegister(1, MapTypeBits, registerTag: YRegisterTag);
                else
                    owner.Operand(YRegisterTag, 1);

                owner.Operand(XRegisterTag, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.Op(ExactEqualTest, LabelTag, extend);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(sentinel.Value);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitWindowSingleton(XRegisterTag, 0, 0);
                SaveOutgoingX(0, 3);
                owner.Op(Jump, LabelTag, finish);
                Mark(extend);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
                EmitWindowSingleton(XRegisterTag, 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                SaveOutgoingX(0, 3);
                Mark(finish);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
                at = EmitBranchCall(format, CallLocation(lookup, at));
                EmitSurroundedResult(
                    head,
                    tail,
                    join.SourceLine,
                    ref at
                );
                EmitOwnedRecordHeap(2 * ConsHeapWords + 3, 1);
                EmitSavedRecordField(0, 1, 1);
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                owner.EmitFrameReturn(3);
            };
        }

        private void EmitSurroundedResult(
            Term prefix,
            Term suffix,
            int line,
            ref BeamSourceLocation at
        )
        {
            owner.EmitConstant(suffix, 1);
            owner.EmitArithmeticLine(line, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix, 0);
            EmitAppend();
        }
    }
}
