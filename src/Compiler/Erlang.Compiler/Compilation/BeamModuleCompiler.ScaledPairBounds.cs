using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadTaggedMeasureFailure(
            Expr body,
            Erlang.Pattern.Variable actual,
            int measured,
            params (Erlang.Pattern.Variable Name, int Register)[] limits
        )
        {
            if (body is not Expr.Call { DynamicRemote: false, Function: AutoImportNames.Exit, Arguments: [var payload] } terminate
                || !owner.ResolvesErlangBif(terminate))
            {
                return null;
            }

            var tags = new List<Term>();
            while (payload is Expr.Tuple { Items: [Expr.Literal tag, var inner] })
            {
                tags.Add(tag.Value);
                payload = inner;
            }

            if (payload is not Expr.Tuple
                {
                    Items: [
                Expr.Tuple { Items: [Expr.Literal label, Expr.Variable value] },
                Expr.Tuple { Items: [Expr.Literal message, ..] } bounds]
                }
                || value.Name != actual.Name || !MatchesVariables(bounds.Items.Skip(1).ToArray(), limits.Select(pair => pair.Name).ToArray()))
            {
                return null;
            }

            return () =>
            {
                int first = limits.Any(item => item.Register == 0) ? 1 : 0;
                int second = 1 - first;
                int live = Math.Max(measured, limits.Max(item => item.Register)) + 1;
                EmitOwnedRecordHeap(3 * (tags.Count + 2) + bounds.Items.Count + 1, live);
                EmitMatchedPair(label.Value, measured, first);
                owner.EmitTupleHeader(XRegisterTag, bounds.Items.Count, second);
                owner.LiteralOperand(message.Value);
                foreach (var (_, register) in limits)
                {
                    owner.Operand(XRegisterTag, register);
                }

                owner.EmitTagMatchTuple(0, (XRegisterTag, first), (XRegisterTag, second));
                foreach (var wrapper in tags.AsEnumerable().Reverse())
                {
                    EmitMatchedPair(wrapper, 0);
                }

                EmitPreparedTail(terminate with
                {
                    Module = ErlangModuleNames.Module
                }, owner.lastEmittedLine);
            };
        }

        private Action? ReadScaledByteDifference(Expr expression, Erlang.Pattern.Variable bytes, Erlang.Pattern.Variable padding)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Minus,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.Multiply, Left: Expr.Call size,
                        Right: Expr.Literal { Value: Integer scale }
                    } multiply, Right: Expr.Variable count
                } subtract
                || !IsUnaryBif(size, AutoImportNames.ByteSize, bytes) || count.Name != padding.Name || scale.Value.Sign <= 0)
            {
                return null;
            }

            return () =>
            {
                owner.EmitCallLine(size, owner.lastEmittedLine);
                EmitSizeInstruction(size.Function, 0, 4);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 4);
                var at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(multiply.SourceLine, ref at);
                EmitCheckedArithmetic(multiply.Operator, 5);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(scale);
                owner.Operand(XRegisterTag, 4);
                owner.EmitArithmeticLine(subtract.SourceLine, ref at);
                EmitCheckedArithmetic(subtract.Operator, 5);
                owner.EmitTypedRegister(4, IntegerTypeBits, 0);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 4);
            };
        }

        private bool HasIncomingPairProjection(FunctionDefinition function, int column) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                HasKnownArgumentBinding(
                    caller,
                    site,
                    column,
                    expr => expr is Expr.Tuple { Items.Count: 2 }
                    or Expr.Literal { Value: TupleTerm { Items.Count: 2 } }
                )
                || site.Arguments[column] is Expr.Variable variable && caller.Clauses.Any(row =>
                    HasUnshadowedInvocation(row, site) && row.Patterns.OfType<AliasPattern>().Any(alias =>
                        TryReadPatternAlias(alias, out var name, out var shape) && name.Name == variable.Name
                        && shape is Erlang.Pattern.Tuple { Items.Count: 2 }))
            );

        private bool TryEmitScaledPairBounds(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 4
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable limit,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable pad, Erlang.Pattern.Variable data] },
                    Erlang.Pattern.Variable spare, Erlang.Pattern.Variable tag],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            { Guard: null, Patterns: [var nil], Body: Expr.Call direct },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable low, Erlang.Pattern.Variable high] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable measured, Value: var computation },
                                Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Greater,
                                                Left: Expr.Variable length, Right: Expr.Variable max
                                            }, Body: var excessive
                                        },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call ok }]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable size], Body: Expr.Case
                                {
                                    Value: var again, Clauses: [
                                    {
                                        Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable input, Right: Expr.Variable bound },
                                        Patterns: [Erlang.Pattern.Variable actual], Body: Expr.Call fits
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var mismatch }]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    limit,
                    pad,
                    data,
                    tag,
                    measured,
                    high
                )
                || !IndependentVariables(
                    [spare, low],
                    limit,
                    pad,
                    data,
                    tag,
                    measured,
                    high
                )
                || !IndependentVariables(
                    [spare],
                    limit,
                    pad,
                    data,
                    tag,
                    size,
                    actual
                )
                || !IndependentVariables(
                    [spare],
                    limit,
                    pad,
                    data,
                    tag,
                    size,
                    other
                )
                || !DistinctBindings(size, actual) || IsWildcard(other) || !IsEmptyListPattern(nil)
                || selector.Name != limit.Name || length.Name != measured.Name || max.Name != high.Name
                || input.Name != actual.Name || bound.Name != size.Name
                || !MatchesVariables(
                    direct.Arguments,
                    tag,
                    pad,
                    data
                ) || !MatchesVariables(
                    ok.Arguments,
                    tag,
                    pad,
                    data
                )
                || !MatchesVariables(
                    fits.Arguments,
                    tag,
                    pad,
                    data
                ) || !HasOrdinaryClosedTryTarget(direct)
                || !HasOrdinaryClosedTryTarget(ok) || !HasOrdinaryClosedTryTarget(fits)
                || direct.Function != ok.Function || direct.Function != fits.Function
                || ReadScaledByteDifference(computation, data, pad) is not { } pair
                || ReadScaledByteDifference(again, data, pad) is not { } scalar
                || ReadTaggedMeasureFailure(
                    excessive,
                    measured,
                    4,
                    (high, 0)
                ) is not { } reject
                || ReadTaggedMeasureFailure(
                    mismatch,
                    other,
                    4,
                    (size, 0)
                ) is not { } wrong
                || !HasIncomingPairProjection(function, 1))
            {
                return false;
            }

            int notTuple = Label();
            int generic = Label();
            int accepted = Label();
            int failed = Label();
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(IsTuple, LabelTag, notTuple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, generic);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            pair();
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsLess, LabelTag, accepted);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(4, NumberTypeBits);
            reject();
            Mark(notTuple);
            EmitColumnComparison(
                0,
                Nil.Value,
                accepted,
                ExactNotEqualTest
            );
            Mark(generic);
            scalar();
            owner.Op(IsGreaterOrEqual, LabelTag, failed);
            owner.EmitTypedRegister(0, NonNilTypeBits);
            owner.EmitTypedRegister(4, NumberTypeBits);
            Mark(accepted);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(direct, owner.lastEmittedLine);
            Mark(failed);
            wrong();

            return true;
        }
    }
}
