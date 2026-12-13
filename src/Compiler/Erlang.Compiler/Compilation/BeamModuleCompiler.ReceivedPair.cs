using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsReceivedPair(Expr.Call selector)
        {
            var signature = (selector.Function, selector.Arguments.Count);

            return CanUseEntryTypeFacts() && selector is { Module: null, DynamicRemote: false }
                && !owner.IsDeclaredNative(signature) && localFunctions.TryGetValue(signature, out var target)
                && target.Clauses.All(c => c.Body is Expr.Sequence
                {
                    Items: [.., Expr.Receive
                    { Timeout: null, After: null, Clauses: { Count: > 0 } arms }]
                }
                    && arms.All(arm => arm.Body is Expr.Tuple { Items.Count: 2 }));
        }

        private bool TryEmitReceivedPairAssembly(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable config, Erlang.Pattern.Variable option, Erlang.Pattern.Variable flag,
                        Erlang.Pattern.Variable address, Erlang.Pattern.Variable port, Erlang.Pattern.Variable profile],
                    Body: Expr.Case
                    {
                        Value: Expr.Call request, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable peer, Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Variable actual, Erlang.Pattern.Variable value, Erlang.Pattern.Variable resource] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal keyTag, Expr.Variable host, Expr.Variable number, Expr.Variable group]
                                    }
                                },
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable start, Value: Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal module, Expr.Literal operation, Expr.List
                                        {
                                            Tail: null, Items: [
                                        Expr.Variable source, Expr.Variable setting, Expr.Tuple
                                            {
                                                Items: [
                                            Expr.Variable process, Expr.Variable handle]
                                            }, Expr.Variable mode]
                                        }]
                                    }
                                }, ..,
                                Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second, ..] } result]
                            } build
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable sender, Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal marker, Erlang.Pattern.Variable reason] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments: [Expr.Variable ownerArg, Expr.Literal message] } notify,
                                Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable payload] }]
                            }
                        }]
                    } choice
                }]
                || !MatchesVariables(
                    request.Arguments,
                    address,
                    port,
                    config
                ) || !ReturnsReceivedPair(request)
                || !TryResolveOrdinaryCallTarget(request, out _) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !DistinctBindings(
                    config,
                    option,
                    flag,
                    address,
                    port,
                    profile,
                    peer,
                    actual,
                    value,
                    resource,
                    key,
                    start
                )
                || !DistinctBindings(
                    config,
                    option,
                    flag,
                    address,
                    port,
                    profile,
                    sender,
                    reason
                )
                || host.Name != address.Name || number.Name != actual.Name || group.Name != profile.Name || source.Name != value.Name
                || setting.Name != option.Name || peer.Name != process.Name || handle.Name != resource.Name || mode.Name != flag.Name
                || first.Name != key.Name || second.Name != start.Name || sender.Name != ownerArg.Name
                || marker.Value is not Atom error || !error.Equals(tag.Value) || reason.Name != payload.Name)
            {
                return false;
            }

            var bound = new[] { config, option, flag, address, port, profile, peer, actual, value, resource, key, start }
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var values = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var expression in build.Items.Skip(2).SkipLast(1))
            {
                if (expression is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var initializer }
                    || IsWildcard(variable) || !bound.Add(variable.Name) || !AttributeLiteral.TryNormalizeConstant(initializer, out var constant))
                {
                    return false;
                }

                values.Add(variable.Name, constant);
            }

            var fields = new List<Term>();
            foreach (var item in result.Items.Skip(2))
            {
                if (item is Expr.Variable parameter && values.TryGetValue(parameter.Name, out var valueField))
                {
                    fields.Add(valueField);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var literal))
                {
                    fields.Add(literal);
                }
                else
                {
                    return false;
                }
            }

            int accept = Label();
            int reject = Label();
            int bad = Label();
            EmitFrameAllocation(6, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(5, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(request, location);
            SaveRequestField(0, 1, 0);
            owner.Op(IsTuple, LabelTag, bad);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(LabelTag, bad);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, reject);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, accept);
            Mark(accept);
            EmitOwnedRecordHeap(5 + 4 * ConsHeapWords + 3 + 4 + result.Items.Count + 1, 2);
            owner.EmitTuplePart(
                0,
                0,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                2,
                3,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(keyTag.Value);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), null, 4);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 4, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 4), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(module.Value);
            owner.LiteralOperand(operation.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            foreach (var field in fields)
            {
                owner.LiteralOperand(field);
            }
            owner.EmitFrameReturn(5);
            Mark(reject);
            owner.EmitTuplePart(
                0,
                0,
                2,
                YRegisterTag
            );
            owner.EmitAtomTest(2, error.Name, bad);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(message.Value, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            EmitBranchCall(notify, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
