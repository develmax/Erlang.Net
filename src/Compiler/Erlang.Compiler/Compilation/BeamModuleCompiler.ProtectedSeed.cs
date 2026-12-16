using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedStateSeed(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable context,
                    Erlang.Pattern.Variable source, Erlang.Pattern.Variable key],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Call attach, Expr.Call { Arguments.Count: 0 } subscribe,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable seed, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable a, Expr.Variable b, var attributes, Expr.Call { Arguments.Count: 0 } defaults]
                                } create
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call inspect }, Expr.Call register,
                        Expr.Match { Pattern: Erlang.Pattern.Variable current, Value: Expr.Call read },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Fun { SelfName: null } mapper, Expr.Variable initial, Expr.Call list]
                                } fold
                            },
                        Expr.Try
                            {
                                After: null, Clauses.Count: 0, Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.RecordConstruction { Wildcard: null, Fields: var fields } record]
                                } loop,
                                Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                    Erlang.Pattern.Variable category, Erlang.Pattern.Literal expected, var unused]
                                    }],
                                    Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Literal value] } stop
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                    Erlang.Pattern.Variable kind, Erlang.Pattern.Variable reason, var ignored]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call
                                        {
                                            Arguments: [Expr.Literal format, Expr.List
                                            {
                                                Tail: null, Items: [
                                        Expr.Literal prefix, Expr.Variable type, Expr.Variable detail]
                                            }]
                                        } report,
                                        Expr.Call { Function: AutoImportNames.Exit } abort]
                                    }
                                }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    context,
                    source,
                    key,
                    seed,
                    reference,
                    current,
                    result,
                    kind,
                    reason
                )
                || !IndependentVariables(
                    [category],
                    first,
                    context,
                    source,
                    key,
                    seed,
                    reference,
                    current,
                    result
                )
                || !IsWildcard(unused) || !IsWildcard(ignored) || type.Name != kind.Name || detail.Name != reason.Name
                || !MatchesVariables(abort.Arguments, reason) || !owner.ResolvesErlangBif(abort) || !owner.ResolvesErlangBif(stop)
                || !MatchesVariables(attach.Arguments, context) || first.Name != a.Name || key.Name != b.Name
                || !MatchesVariables(inspect.Arguments, seed) || !MatchesVariables(register.Arguments, key, reference)
                || !MatchesVariables(read.Arguments, seed, source) || !MatchesVariables(list.Arguments, source) || initial.Name != current.Name
                || !AttributeLiteral.TryNormalizeConstant(attributes, out var constant)
                || !fields.Select(field => field.Name).SequenceEqual(record.Definition.Fields.Select(field => field.Name))
                || fields.Any(field => field.Value is Expr.Variable variable
                    ? variable.Name != first.Name && variable.Name != source.Name && variable.Name != result.Name
                    : !AttributeLiteral.TryNormalizeConstant(field.Value, out _))
                || !fields.Any(field => field.Value is Expr.Variable variable && variable.Name == result.Name)
                || !TryResolveOrdinaryCallTarget(loop, out _) || !localFunctions.TryGetValue((loop.Function, 1), out var target)
                || owner.IsDeclaredNative((loop.Function, 1)) || !NeverReturns(loop, [])
                || target.Clauses.Any(clause => clause.Body is not Expr.Receive { After: null, Timeout: null } receive
                    || receive.Clauses.Any(row => !Terminates(row.Body, loop.Function)))
                || new[] { attach, subscribe, create, defaults, inspect, register, read, list, fold, report }
                    .Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            try
            {
                var bindings = new[] { first, context, source, key, seed, reference, current }
                    .ToDictionary(x => x.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                if (ClosureCaptures.Capture(mapper, bindings).Count != 0)
                {
                    return false;
                }
            }
            catch (NotSupportedException)
            {
                return false;
            }

            int handler = Label();
            int alternative = Label();
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(attach, location);
            at = EmitBranchCall(subscribe, at);
            at = EmitBranchCall(defaults, at);
            owner.EmitConstant(constant, 2);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(create, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(inspect, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(register, at);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(read, at);
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(
                mapper,
                heapChecked: true,
                destination: 1,
                destinationTag: YRegisterTag
            );
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(list, at);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([0, 1]);
            at = EmitBranchCall(fold, at);
            EmitOwnedRecordHeap(fields.Count + 2, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count + 1);
            owner.LiteralOperand(Term.A(record.Definition.Name));
            foreach (var field in fields)
            {
                if (field.Value is Expr.Variable variable)
                {
                    if (variable.Name == result.Name)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, variable.Name == first.Name ? 3 : 2);
                    }
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(field.Value, out var literal);
                    owner.LiteralOperand(literal);
                }
            }
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            owner.EmitSlotKills([2]);
            at = EmitBranchCall(loop, at);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            SaveOutgoingX(1, 3);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected.Value);
            owner.EmitConstant(value.Value, 0);
            EmitBranchTail(stop, 4, at);
            Mark(alternative);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 1);
            owner.EmitConstant(format.Value, 0);
            at = EmitBranchCall(report, at);
            ReloadOutgoingY(3, 0);
            EmitBranchTail(abort, 4, at);

            return true;

            bool Terminates(Expr body, string name)
            {
                var tail = body is Expr.Sequence { Items.Count: > 0 } sequence ? sequence.Items[^1] : body;

                return tail is Expr.Call { Arguments.Count: 1, DynamicRemote: false } call
                    && (call.Module is null && call.Function == name
                        || call.Function == AutoImportNames.Exit && owner.ResolvesErlangBif(call));
            }
        }
    }
}
