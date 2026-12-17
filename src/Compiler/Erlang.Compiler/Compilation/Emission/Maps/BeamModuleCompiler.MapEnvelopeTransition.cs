using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ResponseEnvelope(
            Term[] Prefix,
            bool State,
            Atom Tag,
            Expr Data
        )
        {
            internal int Words => Prefix.Length + (State ? 1 : 0) + 8;
        }

        private static ResponseEnvelope? ReadResponseEnvelope(Expr value, string recipient, string? state = null)
        {
            if (value is not Expr.Tuple
                {
                    Items: [.., Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable target, var data] }]
                    }]
                } tuple || target.Name != recipient || tuple.Items.Count < (state is null ? 2 : 3)
                || state is not null && (tuple.Items[^2] is not Expr.Variable variable || variable.Name != state))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var element in tuple.Items.SkipLast(state is null ? 1 : 2))
            {
                if (!AttributeLiteral.TryNormalizeConstant(element, out var constant))
                {
                    return null;
                }

                prefix.Add(constant);
            }

            return new(
                prefix.ToArray(),
                state is not null,
                tag,
                data
            );
        }

        private void EmitResponseEnvelope(
            ResponseEnvelope envelope,
            int? recipient,
            Action payload,
            int? frame
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(envelope.Tag);
            owner.Operand(recipient.HasValue ? YRegisterTag : XRegisterTag, recipient ?? 0);
            payload();
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, envelope.Prefix.Length + (envelope.State ? 2 : 1));
            foreach (var element in envelope.Prefix)
            {
                owner.LiteralOperand(element);
            }

            if (envelope.State)
            {
                owner.Operand(XRegisterTag, 1);
            }

            owner.Operand(XRegisterTag, 0);
            if (frame is int width)
            {
                owner.EmitFrameReturn(width);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitMapEnvelopeTransition(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable recipient] },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable check, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        var shape
                    ], Body: Expr.Case choice
                },
                { Guard: null, Body: var rejected } fallback
            ]
                || !HasUnconditionalParameters(fallback) || !AttributeLiteral.TryNormalizeConstant(rejected, out var ignore)
                || ReadAliasedMapCell(shape) is not { } state || check.Name != state.Value.Name
                || !DistinctBindings(
                    recipient,
                    check,
                    a,
                    b,
                    state.Map
                ))
            {
                return false;
            }

            var names = new HashSet<string>([recipient.Name, check.Name, a.Name, b.Name, state.Map.Name], StringComparer.Ordinal);
            if (ReadPairInspection(choice, names) is not { } inspect || !MatchesVariables(inspect.Read.Arguments, a, b)
                || inspect.Otherwise is not { Patterns: [Erlang.Pattern.Variable error], Body: var exit }
                || IsWildcard(error) || names.Contains(error.Name)
                || ReadResponseEnvelope(exit, recipient.Name) is not { Data: Expr.Variable other } failure || other.Name != error.Name
                || inspect.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable filtered, Value: Expr.Call { Arguments: [var keys, Expr.Variable map] } project
                    },
                        Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: var constructed },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed,
                        Value: Expr.Map
                        {
                            Base: Expr.Variable original,
                            Fields: [{ Exact: false, Key: Expr.Literal { Value: Atom field }, Value: Expr.Variable inserted }]
                        }
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable answer, Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable value] }
                    },
                        var finish
                    ]
                }
                || !BindOnce(
                    names,
                    filtered,
                    fresh,
                    changed,
                    answer
                )
                || !TryResolveOrdinaryCallTarget(project, out var module) || !AttributeLiteral.TryNormalizeConstant(keys, out var selection)
                || map.Name != state.Map.Name || original.Name != map.Name || inserted.Name != inspect.Value.Name || value.Name != fresh.Name
                || ReadProjectionFields(constructed) is not [_, .., Expr.Variable content] descriptor || content.Name != filtered.Name
                || ReadResponseEnvelope(finish, recipient.Name, changed.Name) is not { Data: Expr.Variable result } success
                || result.Name != answer.Name)
            {
                return false;
            }

            var elements = new List<Term>();
            foreach (var expr in descriptor.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(expr, out var element))
                {
                    return false;
                }
                elements.Add(element);
            }

            int negative = Label();
            int skip = Label();
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                kind,
                2
            );
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                1,
                tag,
                4
            );
            EmitMapTypeTest(2, skip);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                skip,
                (state.Key, XRegisterTag, 3)
            );
            owner.EmitTuplePart(1, 1, 4);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(1, 2, 0);
            owner.EmitTuplePart(1, 3, 1);
            var at = EmitBranchCall(inspect.Read, location);
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 2);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                negative,
                XRegisterTag,
                0,
                inspect.Tag,
                2
            );
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(selection, 0);
            EmitBranchCall(project with { Module = module }, at);
            EmitOwnedRecordHeap(descriptor.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, descriptor.Count);
            foreach (var element in elements)
            {
                owner.LiteralOperand(element);
            }

            owner.Operand(XRegisterTag, 0);
            EmitSavedRecordField(0, 1, 1);
            EmitMapInstruction(
                false,
                0,
                1,
                2,
                1,
                destination: 1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(field);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(success.Words + 3, 2);
            EmitWrappingPair(wrap, 0);
            EmitResponseEnvelope(
                success,
                2,
                () => owner.Operand(XRegisterTag, 0),
                3
            );
            Mark(negative);
            EmitOwnedRecordHeap(failure.Words, 0);
            EmitResponseEnvelope(
                failure,
                2,
                () => owner.Operand(YRegisterTag, 0),
                3
            );
            Mark(skip);
            owner.EmitLiteralReturn(ignore);

            return true;
        }
    }
}
