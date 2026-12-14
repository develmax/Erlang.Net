using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasSpineCalls(FunctionDefinition function, int column) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
                IsProvenConsUse(caller, call, column) || HasGuardedArgument(
                    caller,
                    call,
                    column,
                    AutoImportNames.IsList
                )
                || HasKnownArgumentBinding(
                    caller,
                    call,
                    column,
                    value => value is Expr.List { Items.Count: > 0 } or Expr.Literal { Value: Cons }
                        || ProvesProperListReturn(value, [], includeCons: true)
                )
            );

        private Action? ReadLengthBoundAlternative(
            Clause row,
            Erlang.Pattern.Variable options,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable ignored,
            Erlang.Pattern.Variable tag
        )
        {
            if (row is not
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable size],
                    Body: Expr.Case
                    {
                        Value: Expr.Call length, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable exact],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable a, Right: Expr.Variable b
                            },
                            Body: Expr.Sequence { Items: [var take, var complete] }
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable shortLength],
                            Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable c, Right: Expr.Variable d },
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable extended, Value: Expr.Call
                                    {
                                        Arguments: [
                                Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus, Left: Expr.Variable limit,
                                            Right: Expr.Variable current
                                        } difference, Expr.Variable data]
                                    } pad
                                },
                            var consume, var finish]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var error }]
                    }
                }
                || !IsUnaryBif(guard, AutoImportNames.IsInteger, size) || !IsUnaryBif(length, AutoImportNames.Length, input)
                || a.Name != exact.Name || c.Name != shortLength.Name || b.Name != size.Name || d.Name != size.Name
                || limit.Name != size.Name || current.Name != shortLength.Name || data.Name != input.Name
                || !DistinctBindings(
                    options,
                    input,
                    tag,
                    size,
                    exact
                ) || !DistinctBindings(
                    options,
                    input,
                    tag,
                    size,
                    shortLength,
                    extended
                )
                || !DistinctBindings(
                    options,
                    input,
                    tag,
                    size,
                    other
                ) || !IndependentVariables(
                    [ignored],
                    options,
                    input,
                    tag,
                    size,
                    other
                )
                || !HasOrdinaryClosedTryTarget(pad)
                || ReadCountedTripleTail(
                    take,
                    complete,
                    input,
                    tag,
                    options,
                    ignored,
                    size,
                    exact
                ) is not { } direct
                || ReadCountedTripleTail(
                    consume,
                    finish,
                    extended,
                    tag,
                    options,
                    ignored,
                    input,
                    size,
                    shortLength
                ) is not { } padded
                || ReadTaggedMeasureFailure(
                    error,
                    other,
                    2,
                    (size, 0)
                ) is not { } reject)
            {
                return null;
            }

            return () =>
            {
                int compare = Label();
                int oversized = Label();
                EmitKnownCursorLength(length, 2);
                owner.Op(ExactEqualTest, LabelTag, compare);
                EmitCursorLengthValue(2);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                BeginLengthConversion(direct);
                Mark(compare);
                owner.Op(IsLess, LabelTag, oversized);
                EmitCursorLengthValue(2);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                var at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(difference.SourceLine, ref at);
                EmitCheckedArithmetic(difference.Operator, 4);
                owner.EmitTypedRegister(0, IntegerTypeBits, 1);
                EmitCursorLengthValue(2);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(3, 0);
                EmitBranchCall(pad, at);
                padded();
                Mark(oversized);
                reject();
            };
        }

        private void BeginLengthConversion(Action finish)
        {
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.MoveToX0(XRegisterTag, 1);
            finish();
        }

        private bool TryEmitNestedLengthSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 4
                || function.Clauses is not [
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable option,
                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable tag],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable examined, Clauses: [
                            { Guard: null, Patterns: [var nil], Body: Expr.Sequence { Items: [var take, var complete] } },
                            { Guard: { } check, Patterns: [AliasPattern basic], Body: Expr.Call simple },
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [AliasPattern nested, var empty] }], Body: Expr.Call partialCall },
                            { Guard: null, Patterns: [AliasPattern both], Body: Expr.Call compound },
                        var last]
                        } decision
                    }]
                || !IsUnaryBif(guard, AutoImportNames.IsList, input) || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty)
                || examined.Name != option.Name || !DistinctBindings(option, input, tag)
                || !TryReadPatternAlias(basic, out var left, out var first)
                || first is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable min, var max] }
                || !IsUnaryBif(check, AutoImportNames.IsInteger, min) || !DistinctBindings(min, left)
                || !IndependentVariables(
                    [ignored, max],
                    option,
                    input,
                    tag,
                    left,
                    min
                )
                || !TryReadPatternAlias(nested, out var right, out var second)
                || second is not Erlang.Pattern.Tuple { Items: [var a, var b] }
                || !IndependentVariables(
                    [ignored, a, b],
                    option,
                    input,
                    tag,
                    right
                ) || IsWildcard(right)
                || !TryReadPatternAlias(both, out var full, out var pair)
                || pair is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Tuple { Items: [var c, var d] }, Erlang.Pattern.Tuple { Items: [var e, var f] }]
                }
                || !IndependentVariables(
                    [ignored, c, d, e, f],
                    option,
                    input,
                    tag,
                    full
                ) || IsWildcard(full)
                || !MatchesVariables(
                    simple.Arguments,
                    left,
                    input,
                    tag
                ) || !HasOrdinaryClosedTryTarget(simple)
                || !MatchesVariables(
                    partialCall.Arguments,
                    right,
                    input,
                    tag
                ) || !HasOrdinaryClosedTryTarget(partialCall)
                || !MatchesVariables(
                    compound.Arguments,
                    full,
                    input,
                    tag
                ) || !HasOrdinaryClosedTryTarget(compound)
                || ReadCountedTripleTail(
                    take,
                    complete,
                    input,
                    tag,
                    option,
                    ignored
                ) is not { } direct
                || ReadLengthBoundAlternative(
                    last,
                    option,
                    input,
                    ignored,
                    tag
                ) is not { } size
                || !HasSpineCalls(function, 1))
            {
                return false;
            }

            int inner = Label();
            int secondNil = Label();
            int notPair = Label();
            int scalar = Label();
            int fail = Label();
            owner.Op(IsTuple, LabelTag, notPair);
            owner.Operand(XRegisterTag, 0);
            CheckWidth(0);
            owner.EmitTuplePart(0, 0, 2);
            owner.Op(IsInteger, LabelTag, inner);
            owner.Operand(XRegisterTag, 2);
            Forward(simple);
            Mark(inner);
            owner.EmitTupleCheck(2, 2, scalar);
            owner.EmitTuplePart(0, 1, 4);
            owner.Op(IsTuple, LabelTag, secondNil);
            owner.Operand(XRegisterTag, 4);
            CheckWidth(4);
            Forward(compound);
            Mark(secondNil);
            owner.EmitNilTest(XRegisterTag, 4, scalar);
            owner.MoveToX0(XRegisterTag, 2);
            Forward(partialCall);
            Mark(notPair);
            owner.EmitNilTest(XRegisterTag, 0, scalar);
            BeginLengthConversion(direct);
            Mark(scalar);
            owner.Op(IsInteger, LabelTag, fail);
            owner.EmitTypedRegister(0, NonNilTypeBits);
            size();
            EmitBinaryCaseFailure(decision, fail, 0);

            return true;

            void CheckWidth(int register)
            {
                owner.Op(TestArity, LabelTag, scalar);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            void Forward(Expr.Call call)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                EmitPreparedTail(call, owner.lastEmittedLine);
            }
        }
    }
}
