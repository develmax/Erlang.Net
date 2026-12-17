using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Check nested evidence where the value was defined. A tuple
        // proof for the outer record alone cannot validate a child read.
        private bool HasClosedNestedReplacement(
            FunctionDefinition function,
            Atom outer,
            int width,
            int column,
            Atom child,
            int arity
        )
        {
            if (!CanEmitClosedTryTuple(function) || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            return HasOnlyLocalCalls(function, 1, Incoming);

            bool Incoming(FunctionDefinition caller, Expr.Call invocation)
            {
                if (ProvesArgument(invocation.Arguments[0]))
                {
                    return true;
                }

                if (invocation.Arguments[0] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard
                    || caller.Clauses.FirstOrDefault(item => HasUnshadowedInvocation(item, invocation)) is not { } row)
                {
                    return false;
                }

                foreach (var sequence in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Sequence>())
                {
                    for (int index = 1; index < sequence.Items.Count; index++)
                    {
                        if (LocalFunctionEntries.Walk(sequence.Items[index]).Any(expr => ReferenceEquals(expr, invocation))
                            && sequence.Items.Take(index).Any(expr => expr is Expr.Match
                            { Pattern: Erlang.Pattern.Variable binding, Value: var value }
                                && binding.Name == input.Name && ProvesArgument(value)))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }

            bool ProvesArgument(Expr expression) => IsUpdated(expression)
                || expression is Expr.Call produce && HasOrdinaryClosedTryTarget(produce)
                && localFunctions[(produce.Function, produce.Arguments.Count)].Clauses.All(row =>
                    IsUpdated(row.Body is Expr.Sequence { Items.Count: > 0 } body ? body.Items[^1] : row.Body));

            bool IsUpdated(Expr expression) =>
                expression is Expr.RecordUpdate update && update.Name == outer.Name && update.Arity == width
                && update.Fields.Where(field => field.Index == column).ToArray() is [{ Value: Expr.RecordUpdate nested }]
                && nested.Name == child.Name && nested.Arity == arity;
        }

        // Collapse a matched, immediately reconstructed pair. The unused
        // map field is still mandatory and every rejection reports the
        // original unprojected value. No map result is assumed on entry.
        private bool TryEmitNestedProjectionProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null, Patterns: [var shape], Body: var body }]
                || !ReadSingletonRecordPattern(
                    shape,
                    out var tag,
                    out int width,
                    out int index,
                    out var part
                )
                || !ReadSingletonRecordPattern(
                    part,
                    out var nested,
                    out int arity,
                    out int field,
                    out var variable
                )
                || variable is not Erlang.Pattern.Variable input || IsWildcard(input))
            {
                return false;
            }

            Expr.Call query;
            Atom? required = null;
            Atom? fetched = null;
            Expr.Match? failure = null;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable value]
                        },
                        Value: Expr.Block
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: MapPattern
                                    {
                                        Fields: [
                                        { Key: Expr.Literal { Value: Atom check }, Value: Erlang.Pattern.Variable a },
                                        { Key: Expr.Literal { Value: Atom take }, Value: Erlang.Pattern.Variable b }]
                                    },
                                    Value: Expr.Call producer
                                } match,
                                    Expr.Tuple pair]
                            }
                        }
                    },
                        Expr.Tuple { Items: [_, Expr.Variable returned, _] } tuple]
                }
                && !check.Equals(take) && DistinctBindings(
                    input,
                    unused,
                    value,
                    a,
                    b
                )
                && MatchesVariables(pair.Items, a, b) && value.Name == returned.Name)
            {
                required = check;
                fetched = take;
                query = producer;
                body = tuple;
                failure = match;
            }
            else if (body is Expr.Tuple { Items: [_, Expr.Call direct, _] })
            {
                query = direct;
            }
            else
            {
                return false;
            }

            if (body is not Expr.Tuple { Items: [var head, _, var tail] }
                || !TryFoldSourceConstant(head, out var before) || !TryFoldSourceConstant(tail, out var after)
                || ReadSingleProjectionCall(query, item =>
                    item is Expr.Variable source && source.Name == input.Name) is not { } call
                || !HasClosedNestedReplacement(
                    function,
                    tag,
                    width,
                    index,
                    nested,
                    arity
                ))
            {
                return false;
            }

            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, index, 0);
            owner.EmitTuplePart(0, field, call.Slot);
            var at = EmitSingleProjectionCall(call);
            int register = 0;
            int invalid = 0;
            if (required is not null && fetched is not null)
            {
                invalid = Label();
                register = 1;
                EmitMapTypeTest(0, invalid);
                owner.Op(HasMapFields, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.LiteralOperand(required);
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    invalid,
                    (fetched, XRegisterTag, register)
                );
            }

            EmitOwnedRecordHeap(4, register + 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(before);
            owner.Operand(XRegisterTag, register);
            owner.LiteralOperand(after);
            owner.EmitFrameReturn(0);
            if (failure is not null)
            {
                Mark(invalid);
                owner.EmitArithmeticLine(failure.SourceLine, ref at);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }
    }
}
