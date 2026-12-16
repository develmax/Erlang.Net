using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryConstructors(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity == 0
                || function.Clauses is not [{ Guard: null, Body: Expr.Call call } clause]
                || !HasUnconditionalParameters(clause) || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Any(IsWildcard))
            {
                return false;
            }

            if (call.Arguments is
                [
                    Expr.Call read, Expr.Tuple { Items: [var payload, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self] },
                    ..
                ] && ReadLiteralDictionaryKey(read) is { } key && owner.ResolvesErlangBif(self)
                && parameters.Length == 1)
            {
                // Local singleton propagation may already have rewritten
                // the first tuple member. An unknown argument still occupies X0.
                var message = payload is Expr.Variable variable && variable.Name == parameters[0].Name
                    ? ReadClosedSingletonArgument(function, 0)
                    : TryFoldSourceConstant(payload, out var literal) ? literal : null;
                var tail = new List<(int Destination, Term Value)>();
                if (message is null)
                {
                    return false;
                }

                foreach (var argument in call.Arguments.Skip(2))
                {
                    if (!TryFoldSourceConstant(argument, out var value))
                    {
                        return false;
                    }

                    tail.Add((tail.Count + 2, value));
                }

                EmitOwnedRecordHeap(3, 0);
                EmitLiteralDictionaryRead(key, 0);
                EmitReceiverSelf(1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(message);
                owner.Operand(XRegisterTag, 1);
                owner.EmitOrderedTailMoves([], tail);
            }
            else if (call.Arguments is
                [
                    var first, var second, Expr.List
                {
                    Tail: null, Items: [Expr.List { Tail: null, Items: [Expr.Call lookup, ..] } elements]
                }
                ] && ReadLiteralDictionaryKey(lookup) is { } lookupKey
                && MatchesVariables(elements.Items.Skip(1).ToArray(), parameters)
                && TryFoldSourceConstant(first, out var a) && TryFoldSourceConstant(second, out var b))
            {
                int count = parameters.Length;
                EmitOwnedRecordHeap((count + 2) * ConsHeapWords, count);
                EmitLiteralDictionaryRead(lookupKey, count);
                int? tail = null;
                for (int index = count - 1; index >= 0; index--)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, index), tail, index);
                    tail = index;
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, count), tail, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                owner.EmitConstant(b, 1);
                owner.EmitConstant(a, 0);
            }
            else
            {
                return false;
            }

            EmitPreparedTail(call with { Module = module }, location);

            return true;
        }

        private Term? ReadLiteralDictionaryKey(Expr.Call call) =>
            call is { Function: AutoImportNames.Get, Arguments: [var key] }
            && owner.ResolvesErlangBif(call) && TryFoldSourceConstant(key, out var literal) ? literal : null;

        private void EmitLiteralDictionaryRead(Term key, int destination)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitDiscardedThreshold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, ..] } pair,
                        Erlang.Pattern.Variable limit
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable input, ..] } read,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, var nested]
                                }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Less, Left: Expr.Variable field, Right: Expr.Variable threshold
                                },
                                Body: var discarded
                            },
                            {
                                Guard: null, Patterns: [var fallback], Body: Expr.Call effect
                            }
                            ]
                        },
                        Expr.Variable result
                    ]
                    }
                }] || !DistinctBindings(item, limit) || !pair.Items.Skip(1).All(IsWildcard) || !IsWildcard(fallback)
                || item.Name != input.Name || threshold.Name != limit.Name || result.Name != limit.Name
                || ReadEventRecord(nested) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(field.Name, out int index) || field.Name == limit.Name || field.Name == item.Name
                || !TryFoldSourceConstant(discarded, out _) || !MatchesVariables(effect.Arguments, item)
                || !TryResolveOrdinaryCallTarget(read, out var readModule)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule))
            {
                return false;
            }

            var extras = new List<(int Destination, Term Value)>();
            foreach (var constant in read.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(constant, out var value))
                {
                    return false;
                }

                extras.Add((extras.Count + 1, value));
            }

            int failure = owner.nextLabel - 2;
            int alternative = Label();
            int done = Label();
            owner.EmitTupleCheck(0, pair.Items.Count, failure);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                0
            );
            owner.EmitOrderedTailMoves([], extras);
            ReloadOutgoingY(0, 0);
            var previous = EmitBranchCall(read with { Module = readModule }, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                alternative
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                alternative
            );
            owner.EmitTuplePart(0, index, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            Mark(alternative);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitBranchCall(effect with { Module = effectModule }, previous);
            Mark(done);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
