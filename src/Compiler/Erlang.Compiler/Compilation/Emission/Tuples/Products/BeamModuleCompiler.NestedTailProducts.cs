using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadNestedTailProduct(CursorFlow flow, NestedTailRow row)
        {
            if (row.Source.Body is not Expr.Sequence
                {
                    Items: [.., Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                        Value: Expr.Call read
                    } match,
                var output]
                } sequence
                || !TryResolveOrdinaryCallTarget(read, out var module) || module == ErlangModuleNames.Module
                || !BindOnce(row.Names, first) || !IsWildcard(second) && !BindOnce(row.Names, second))
            {
                return null;
            }

            bool keep = output is Expr.Case;
            Action finish;
            if (output is Expr.Tuple { Items: [var key, Expr.Variable result, ..] } tuple
                && TryFoldSourceConstant(key, out var prefix) && result.Name == first.Name)
            {
                bool both = tuple.Items.Count == 3;
                if (both ? tuple.Items[2] is not Expr.Variable other || IsWildcard(second) || other.Name != second.Name
                    : tuple.Items.Count != 2)
                {
                    return null;
                }

                finish = () =>
                {
                    EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
                    owner.EmitTupleElement(0, both ? 1 : 0);
                    if (both)
                    {
                        owner.EmitTupleElement(1, 0);
                    }

                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
                    owner.LiteralOperand(prefix);
                    if (both)
                    {
                        owner.Operand(XRegisterTag, 1);
                    }

                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(0);
                };
            }
            else if (output is Expr.Case choice && sequence.Items.Count == 3 && !IsWildcard(second)
                && ReadNestedMappedProduct(
                    flow,
                    row,
                    choice,
                    first,
                    second
                ) is { } mapped)
            {
                finish = mapped;
            }
            else
            {
                return null;
            }

            var call = read with
            {
                Module = module
            };
            Action setup;
            if (sequence.Items.Count == 2 && ReadEntryCall(call, row.Inputs.Select(v => v.Name).ToArray())
                is { ConstructedArgument: null, FunctionArgument: null, SavedInputs: null, RegisterConstructions: null } plan)
            {
                setup = () =>
                {
                    EmitFrameAllocation(row.Inputs.Length, 0);
                    EmitEntryCallArguments(plan);
                    EmitBranchCall(call, owner.lastEmittedLine);
                };
            }
            else if (sequence.Items is
                [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable temporary,
                    Value: Expr.Call { Arguments: [var argument, Expr.Variable value] } prepare
                }, _, _] && BindOnce(row.Names, temporary)
                && ReadCheckedEventConstant(argument) is { } initial
                && TryResolveOrdinaryCallTarget(prepare, out var prepareModule) && prepareModule != ErlangModuleNames.Module
                && Array.FindIndex(row.Inputs, v => !IsWildcard(v) && v.Name == value.Name) is >= 0 and var source
                && MatchesVariables(read.Arguments, row.Inputs[source], temporary))
            {
                setup = () =>
                {
                    EmitFrameAllocation(row.Inputs.Length, 1);
                    SaveOutgoingX(source, 0);
                    if (source != 1)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            source,
                            XRegisterTag,
                            1
                        );
                    }

                    owner.EmitConstant(initial, 0);
                    var at = EmitBranchCall(prepare with
                    {
                        Module = prepareModule
                    }, owner.lastEmittedLine);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    if (keep)
                    {
                        ClearDetailSlots(0);
                    }
                    else
                    {
                        EmitRangeTrim(1, 0);
                    }

                    EmitBranchCall(call, at);
                };
            }
            else
            {
                return null;
            }

            var failure = new CursorBlock(() =>
            {
                var at = match.SourceLine == 0 ? CallLocation(read, location) :
                    new BeamSourceLocation(match.PreprocessorFile, match.SourceLine);
                // beam_jump:classify_labels records handler scope on the failure edge.
                // With a protected arm, equal locations alone do not imply equal annotations.
                if (at != owner.lastEmittedLine || parentFunction is { } parent
                    && parent.Clauses.Any(clause => clause.Body is Expr.Try or Expr.Sequence { Items: [.., Expr.Try] }))
                {
                    owner.EmitLine(at);
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            })
            {
                Incoming = true
            };
            flow.Fail(failure);

            return () =>
            {
                setup();
                EmitTupleArityGuard(0, 2, failure.Label);
                finish();
            };
        }

        private Action? ReadNestedTailReplacement(NestedTailRow row, Expr.RecordUpdate update, bool guarded)
        {
            if (row.Inputs.Length != 3 || IsWildcard(row.Inputs[1])
                || ReadEventRecord(row.Source.Patterns[2]) is not { Alias: not null } record
                || row.Source.Body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable prepared,
                        Value: Expr.Call { Arguments: [Expr.Variable previous, var first] } read
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable replacement,
                        Value: Expr.Call { Arguments: [Expr.Variable forwarded, var second] } transform
                    },
                        _
                    ]
                }
                || update.Fields is not [{ Value: Expr.Variable current } edit]
                || !BindOnce(row.Names, prepared, replacement) || prepared.Name != forwarded.Name || current.Name != replacement.Name
                || !record.Fields.TryGetValue(previous.Name, out int source) || !IsProjectedUpdate(update, record)
                || edit.Index <= 0 || edit.Index >= update.Arity || update.Arity >= RecordUpdateArityLimit
                || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(second, out var b)

                || !TryResolveOrdinaryCallTarget(read, out var pre) || pre == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(transform, out var post) || post == ErlangModuleNames.Module)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(row.Inputs.Length, guarded ? 3 : 2);
                if (guarded)
                {
                    EmitFrameInitialization(2, 3);
                }

                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(2, source, 0);
                owner.EmitConstant(a, 1);
                var at = EmitBranchCall(read with
                {
                    Module = pre
                }, owner.lastEmittedLine);
                owner.EmitConstant(b, 1);
                EmitBranchCall(transform with
                {
                    Module = post
                }, at);
                EmitOwnedRecordHeap(update.Arity + 1, 1);
                EmitStackRecordUpdateTo(
                    update.Arity,
                    0,
                    guarded ? 2 : 3,
                    true,
                    (edit.Index, XRegisterTag, 0, 0)
                );
            };
        }
    }
}
