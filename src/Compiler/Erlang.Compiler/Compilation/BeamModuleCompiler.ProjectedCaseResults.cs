using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadNestedPreparedThrow(CursorFlow flow, NestedTailRow row, CursorBlock propagate)
        {
            if (row.Inputs.Length != 3 || row.Checks[1] is not { Width: 1, Tag: { } unit }
                || row.Checks[2] is not null || row.Inputs.Any(IsWildcard)
                || row.Source.Body is not Expr.Try
                {
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable type, Expr.Variable eventValue, Expr.Call prepare]
                    } invoke
                } attempt
                || type.Name != row.Inputs[0].Name || eventValue.Name != row.Inputs[1].Name
                || !MatchesVariables(prepare.Arguments, row.Inputs[2])
                || !TryResolveOrdinaryCallTarget(prepare, out var convert) || convert == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(invoke, out var target) || target == ErlangModuleNames.Module
                || ReadNestedTailCatch(attempt, row) is not { } handler)
            {
                return null;
            }

            var caught = new CursorBlock(() =>
            {
                owner.Op(TryCase, YRegisterTag, 1);
                owner.EmitAtomTest(
                    0,
                    handler.Class.Name,
                    propagate.Label,
                    AtomTypeBits
                );
                EmitDetailRecordTest(
                    1,
                    handler.Record.Count,
                    handler.Record.Tag,
                    propagate.Label
                );
                ReloadOutgoingY(0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(handler.Prefix, 1);
                EmitProtectedProjectionTail(handler.Call, 2, owner.lastEmittedLine);
            })
            {
                Incoming = true
            };
            flow.Place(caught);
            flow.Place(propagate);

            return () =>
            {
                EmitFrameAllocation(row.Inputs.Length, 2);
                SaveOutgoingX(2, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, caught.Label);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(prepare with
                {
                    Module = convert
                }, owner.lastEmittedLine);
                owner.EmitConstant(Term.Tuple(unit), 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(row.Key, 0);
                EmitBranchCall(invoke with
                {
                    Module = target
                }, at);
                owner.Op(TryEnd, YRegisterTag, 1);
                owner.EmitFrameReturn(2);
            };
        }

        private Action? ReadNestedMappedProduct(
            CursorFlow flow,
            NestedTailRow row,
            Expr.Case decision,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right
        )
        {
            if (row.Source.Body is not Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable saved }, _, _] }
                || decision is not
                {
                    Value: Expr.Call { Arguments: [var first, var second, Expr.Variable a, Expr.Variable b] } call,
                    Clauses:
                    [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom largeKey }, var largeValue,
                                    Erlang.Pattern.Variable x, Erlang.Pattern.Variable y]
                        }],
                        Body: Expr.Tuple { Items: [var largePrefix, Expr.Variable u, Expr.Variable v] }
                    },
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom smallKey }, var smallValue, Erlang.Pattern.Variable z]
                        }],
                        Body: Expr.Tuple { Items: [var smallPrefix, Expr.Variable w, var extra] }
                    },
                    {
                        Guard: null, Patterns: [var passthrough], Body: Expr.Variable returned
                    }
                    ]
                }
                || !TryResolveOrdinaryCallTarget(call, out var module) || module == ErlangModuleNames.Module
                || ReadCheckedEventConstant(first) is not { } prefix || ReadCheckedEventConstant(second) is not { } mode
                || a.Name != left.Name || b.Name != right.Name
                || !DistinctBindings(x, y) || IsWildcard(z)
                || new[] { x.Name, y.Name, z.Name }.Any(name => name == saved.Name || row.Names.Contains(name))
                || x.Name != u.Name || y.Name != v.Name || z.Name != w.Name
                || ReadClosedTuplePatternLiteral(largeValue) is not { } high
                || ReadClosedTuplePatternLiteral(smallValue) is not { } low
                || !TryFoldSourceConstant(largePrefix, out var largeTag) || !TryFoldSourceConstant(smallPrefix, out var smallTag)
                || !TryFoldSourceConstant(extra, out var defaultValue)
                || ReadEventRecord(passthrough) is not { Count: 3, Alias: { } original, Fields.Count: 0 } identity
                || original.Name == saved.Name || row.Names.Contains(original.Name) || returned.Name != original.Name
                || smallKey.Equals(identity.Tag))
            {
                return null;
            }

            var failed = new CursorBlock(() => EmitCaseEnd(CaseSourceLocation(decision))) { Incoming = true };
            var large = new CursorBlock(() =>
            {
                owner.EmitTupleElement(0, 1);
                owner.EmitAtomTest(1, largeKey.Name, failed.Label);
                Complete(high, largeTag, null);
            })
            {
                Incoming = true
            };
            var keep = new CursorBlock(() => owner.EmitFrameReturn(1)) { Incoming = true };
            var wrap = new CursorBlock(() => Complete(low, smallTag, defaultValue)) { Incoming = true };
            var small = new CursorBlock(() =>
            {
                owner.EmitTupleElement(0, 1);
                EmitAtomMatrixSelection(
                    1,
                    failed.Label,
                    new[] { (Key: smallKey, Target: wrap.Label), (Key: identity.Tag, Target: keep.Label) }.OrderBy(pair => pair.Key, AtomDispatchOrder)
                );
            })
            {
                Incoming = true
            };
            flow.Place(large);
            flow.Place(small);
            if (AtomDispatchOrder.Compare(identity.Tag, smallKey) > 0)
            {
                flow.Place(keep);
                flow.Place(wrap);
            }
            else
            {
                flow.Place(wrap);
                flow.Place(keep);
            }

            flow.Fail(failed);

            return () =>
            {
                owner.EmitTupleElement(0, 2);
                owner.EmitTupleElement(1, 3);
                owner.EmitConstant(mode, 1);
                owner.EmitConstant(prefix, 0);
                EmitBranchCall(call with
                {
                    Module = module
                }, owner.lastEmittedLine);
                owner.EmitTupleArityDispatch(failed.Label, [(3, small.Label), (4, large.Label)]);
            };

            void Complete(Term expected, Term tag, Term? suffix)
            {
                owner.EmitTupleElement(1, 1);
                owner.Op(ExactEqualTest, LabelTag, failed.Label);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(expected);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleElement(2, suffix is null ? 1 : 0);
                if (suffix is null)
                {
                    owner.EmitTupleElement(3, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, suffix is null ? 1 : 0);
                if (suffix is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(suffix);
                }

                owner.EmitFrameReturn(1);
            }
        }
    }
}
