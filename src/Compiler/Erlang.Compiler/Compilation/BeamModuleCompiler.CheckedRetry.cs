using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The retry path needs the original failure and a path prefix. The
        // prefix dies before the alternative is probed, so the alternative
        // can occupy its slot. Do not speculate the second load or probe.
        private bool TryEmitCheckedRetry(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable root, Value: Expr.Call acquire },
                    Expr.Match { Pattern: Erlang.Pattern.Variable suffix, Value: Expr.Literal name },
                    Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.Call primary },
                    Expr.Match { Pattern: Erlang.Pattern.Variable status, Value: Expr.Case choice },
                    Expr.Case result
                ]
                        }
                    }] || !DistinctBindings(
                        root,
                        suffix,
                        path,
                        status
                    )
                || ReadEntryCall(acquire, []) is not { } initial
                || !ReadPath(primary, root, out var firstTail)
                || choice is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Literal flags] } load,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Literal success },
                    {
                        Guard: null, Patterns: [AliasPattern
                        {
                            Left: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom error },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom cause }, var skip] }]
                            },
                            Right: Erlang.Pattern.Variable original
                        }], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable selector, Value: Expr.Case scope },
                            Expr.Match { Pattern: Erlang.Pattern.Variable directory, Value: Expr.Call alternate },
                            Expr.Match { Pattern: Erlang.Pattern.Variable files, Value: Expr.Call search },
                            Expr.Case retry
                        ]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable keep }
                    ]
                } || input.Name != path.Name || !ok.Equals(success.Value) || !IsWildcard(skip)
                || !DistinctBindings(
                    root,
                    suffix,
                    path,
                    original,
                    selector,
                    directory,
                    files,
                    status
                )
                || !DistinctBindings(
                    root,
                    suffix,
                    path,
                    other,
                    status
                ) || other.Name != keep.Name
                || scope is not
                {
                    Value: Expr.Call { Arguments.Count: 0 } classify, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom platform }, var ignored] }],
                        Body: Expr.Literal category
                    },
                    { Guard: null, Patterns: [var any], Body: Expr.Call fallback }
                ]
                } || !IsWildcard(ignored) || !IsWildcard(any) || ReadEntryCall(fallback, []) is not { } defaultScope
                || alternate.Arguments is not [Expr.List
                {
                    Tail: null, Items: [Expr.Variable basis, Expr.Literal segment,
                    Expr.Variable key]
                }] || basis.Name != root.Name || key.Name != selector.Name
                || search.Arguments is not [Expr.Call pattern, Expr.Literal option]
                || !ReadPath(pattern, directory, out var filterTail)
                || retry is not
                {
                    Value: Expr.Variable candidates, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null }], Body: Expr.Variable propagate },
                    {
                        Guard: null, Patterns: [var found], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call candidate },
                        Expr.Call { Arguments: [Expr.Variable argument, Expr.Literal mode] } attempt
                    ]
                        }
                    }
                ]
                } || candidates.Name != files.Name || propagate.Name != original.Name || !IsWildcard(found)
                || !DistinctBindings(
                    root,
                    suffix,
                    path,
                    original,
                    selector,
                    directory,
                    files,
                    second,
                    status
                )
                || !ReadPath(candidate, directory, out var secondTail) || argument.Name != second.Name
                || result is not
                {
                    Value: Expr.Variable resolved, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal accepted], Body: Expr.Literal done },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal problem,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable code, Erlang.Pattern.Variable detail] }]
                        }], Body: Expr.Case
                        {
                            Value: Expr.Call probe, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom muted }], Body: Expr.Literal silent },
                            {
                                Guard: null, Patterns: [var enabled], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Call { Arguments: [Expr.Literal format, Expr.List { Tail: null, Items: var fields }] } report,
                                    Expr.Variable retained
                                ]
                                }
                            }
                            ]
                        }
                    }
                ]
                } || !DistinctBindings(
                    root,
                    suffix,
                    path,
                    status,
                    code,
                    detail
                )
                || !ok.Equals(accepted.Value) || !error.Equals(problem.Value) || !done.Value.Equals(silent.Value)
                || resolved.Name != status.Name || retained.Name != status.Name
                || !IsWildcard(enabled) || !MatchesVariables(fields, code, detail)
                || ReadEntryCall(probe, []) is not { } check
                || new[] { primary, load, classify, alternate, pattern, search, candidate, attempt, report }
                    .Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var constants = new Dictionary<string, Term> { [suffix.Name] = name.Value };
            if (!AttributeLiteral.TryNormalizeConstant(firstTail, out var primaryTail, constants)
                || !AttributeLiteral.TryNormalizeConstant(filterTail, out var wildcardTail, constants)
                || !AttributeLiteral.TryNormalizeConstant(secondTail, out var candidateTail, constants))
            {
                return false;
            }

            int fallbackLabel = Label();
            int common = Label();
            int atom = Label();
            int unchanged = Label();
            int join = Label();
            int scalar = Label();
            int acceptedLabel = Label();
            int invalid = Label();
            const int frame = 2;
            EmitFrameAllocation(0, frame);
            EmitFrameInitialization(0, frame);
            EmitEntryCall(initial);
            var at = CallLocation(acquire, location);
            JoinRetainingHead(primary, primaryTail);
            owner.EmitConstant(flags.Value, 1);
            Invoke(load);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                error,
                unchanged,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                cause,
                unchanged
            );
            Invoke(classify);
            EmitDetailRecordTest(
                0,
                2,
                platform,
                fallbackLabel
            );
            owner.EmitConstant(category.Value, 0);
            JumpTo(common);
            Mark(fallbackLabel);
            EmitEntryCall(defaultScope, at);
            at = CallLocation(fallback, at);
            Mark(common);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.LiteralOperand(segment.Value), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitFrameInitialization(1, frame);
            Invoke(alternate);
            JoinRetainingHead(pattern, wildcardTail);
            owner.EmitConstant(option.Value, 1);
            Invoke(search);
            Except(Nil.Value, unchanged);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.LiteralOperand(candidateTail);
            owner.Operand(XRegisterTag, 0);
            EmitFrameInitialization(0, frame);
            Invoke(candidate);
            owner.EmitConstant(mode.Value, 1);
            Invoke(attempt);
            SaveOutgoingX(0, 1);
            JumpTo(join);
            Mark(atom);
            Except(ok, acceptedLabel);
            Mark(unchanged);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            Mark(join);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(YRegisterTag, 1);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(error);
            Field(
                1,
                1,
                YRegisterTag,
                0
            );
            owner.Op(IsTuple, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitEntryCall(check, at);
            at = CallLocation(probe, at);
            Except(muted, acceptedLabel);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            Field(
                0,
                0,
                XRegisterTag,
                0
            );
            Field(
                0,
                1,
                XRegisterTag,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            EmitRangeTrim(1, 1);
            owner.EmitConstant(format.Value, 0);
            Invoke(report);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(ok);
            Mark(acceptedLabel);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn(frame);
            Mark(invalid);
            if (CaseSourceLocation(result) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, YRegisterTag, 1);

            return true;

            static bool ReadPath(Expr.Call call, Erlang.Pattern.Variable head, out Expr.List tail)
            {
                tail = null!;
                if (call.Arguments is not [Expr.List { Tail: null, Items: [Expr.Variable first, _, ..] } list]
                    || first.Name != head.Name)
                {
                    return false;
                }

                tail = list with { Items = list.Items.Skip(1).ToArray() };

                return true;
            }

            void Field(
                int slot,
                int field,
                int tag,
                int register
            )
            {
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(tag, register);
            }

            void Except(Term value, int target)
            {
                owner.Op(ExactNotEqualTest, LabelTag, target);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(value);
            }

            void JoinRetainingHead(Expr.Call call, Term tail)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(tail);
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                Invoke(call);
            }

            void Invoke(Expr.Call call)
            {
                TryResolveOrdinaryCallTarget(call, out var module);
                at = EmitBranchCall(call with { Module = module }, at);
            }
        }
    }
}
