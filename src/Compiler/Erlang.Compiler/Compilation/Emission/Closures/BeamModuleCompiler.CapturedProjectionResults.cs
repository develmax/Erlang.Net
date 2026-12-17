using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairProjection(
            Expr.Call Project,
            Expr.Match Check,
            Atom Expected,
            EntryCall[] Convert,
            Atom Result
        );

        private PairProjection? ReadPairProjection(
            Expr expression,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            HashSet<string> names
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable keep, Erlang.Pattern.Variable use]
                        },
                        Value: Expr.Call project
                    } match,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable kept, var conversion] }]
                }
                || !BindOnce(names, keep, use) || keep.Name != kept.Name || !MatchesVariables(
                    project.Arguments,
                    input,
                    left,
                    right
                )
                || !TryResolveOrdinaryCallTarget(project, out var module)
                || ReadProjectionChain(conversion, use.Name) is not { } convert)
            {
                return null;
            }

            return new(
                project with { Module = module },
                match,
                expected,
                convert,
                result
            );
        }

        private sealed record CapturedProjection(
            EntryCall[] Normalize,
            Expr.Fun Callback,
            string Original,
            string Normalized,
            Expr.Call Query,
            Term? Mode,
            Atom Accepted,
            PairProjection Projection,
            Term Fallback
        );

        private CapturedProjection? ReadCapturedProjection(
            Expr expression,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable? data,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            HashSet<string> names
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: var conversion },
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } callback },
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, var second, Expr.Variable last] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input]
                            }], Body: var matched
                        },
                        { Guard: null, Patterns: [var failed], Body: var alternate }]
                    }]
                }
                || !BindOnce(names, key) || first.Name != binding.Name
                || ReadProjectionChain(conversion, source.Name) is not { } normalize
                || ReadClosedTuplePatternLiteral(failed) is not TupleTerm { Items: [Atom other, _] } error
                || other.Name == tag.Name || !TryFoldSourceConstant(alternate, out var fallback)
                || !ProvesProtectedChoiceResult(query, tag, error))
            {
                return null;
            }

            var captures = ClosureCaptures.Capture(callback, names.ToDictionary(n => n, _ => (Term)Nil.Value, StringComparer.Ordinal));
            if (captures.Count != 2 || !captures.ContainsKey(source.Name) || !captures.ContainsKey(key.Name)
                || callback.Clauses.Count == 0 || callback.Clauses[0].Patterns.Count > BeamWire.MaximumArity - 2
                || !BindOnce(names, binding, input)
                || ReadPairProjection(
                    matched,
                    input,
                    left,
                    right,
                    names
                ) is not { } projection)
            {
                return null;
            }

            Term? mode = null;
            if (data is null)
            {
                if (second is not Expr.Variable field || field.Name != left.Name || last.Name != right.Name)
                {
                    return null;
                }
            }
            else if (last.Name != data.Name || !TryFoldSourceConstant(second, out mode))
            {
                return null;
            }

            return new(
                normalize,
                callback,
                source.Name,
                key.Name,
                query,
                mode,
                tag,
                projection,
                fallback
            );
        }

        private CapturedProjection? ReadCapturedProjectionEntry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Variable data, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: var body
                }] || !DistinctBindings(
                    original,
                    data,
                    left,
                    right
                ))
            {
                return null;
            }

            return ReadCapturedProjection(
                body,
                original,
                data,
                left,
                right,
                new(StringComparer.Ordinal) { original.Name, data.Name, left.Name, right.Name }
            );
        }

        private void EmitPairProjection(
            PairProjection plan,
            BeamSourceLocation at,
            int frame,
            int bad,
            bool clear
        )
        {
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            if (clear)
            {
                EmitFrameInitialization(frame - 1, frame);
            }

            EmitRangeTrim(frame - 1, 1);
            at = EmitBranchCall(plan.Project, at);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                plan.Expected,
                3
            );
            EmitRangeProjection(0, 1, 0);
            owner.EmitTuplePart(0, 2, 0);
            EmitProjectionChain(plan.Convert, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Result);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private void EmitPairProjectionFailure(PairProjection plan, int bad)
        {
            Mark(bad);
            if (plan.Check.SourceLine != 0)
            {
                owner.EmitLine(new(plan.Check.PreprocessorFile ?? location.File, plan.Check.SourceLine));
            }

            owner.Op(BadMatch, XRegisterTag, 0);
        }

        private void EmitCapturedProjection(
            CapturedProjection plan,
            BeamSourceLocation at,
            int frame,
            int rejected,
            int bad
        )
        {
            at = EmitProjectionChain(plan.Normalize, at);
            var priorOrder = entryCaptureOrder;
            var prior = variables;
            variables = new(StringComparer.Ordinal) { [plan.Original] = frame - 1 };
            entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [plan.Original] = 0,
                [plan.Normalized] = 1
            };
            try
            {
                owner.EmitClosureAllocation(2, 1, 1);
                EmitGeneralClosure(plan.Callback, heapChecked: true, x0Capture: plan.Normalized);
            }
            finally
            {
                variables = prior;
                entryCaptureOrder = priorOrder;
            }

            if (plan.Mode is { } mode)
            {
                ReloadOutgoingY(2, 2);
                owner.EmitConstant(mode, 1);
            }
            else
            {
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
            }

            EmitFrameInitialization(2, frame);
            at = EmitBranchCall(plan.Query, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Accepted.Name, rejected);
            owner.EmitTuplePart(0, 1, 0);
            EmitPairProjection(
                plan.Projection,
                at,
                frame,
                bad,
                false
            );
            Mark(rejected);
            owner.EmitConstant(plan.Fallback, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitCapturedProjectionEntry(FunctionDefinition function)
        {
            if (parentFunction is null || ReadCapturedProjectionEntry(function) is not { } plan)
            {
                return false;
            }

            int rejected = Label();
            int bad = Label();
            EmitBranchFrame(4, 0);
            EmitCapturedProjection(
                plan,
                location,
                4,
                rejected,
                bad
            );
            EmitPairProjectionFailure(plan.Projection, bad);

            return true;
        }

        private bool TryEmitRetryingProjectionEntry(FunctionDefinition function)
        {
            if (parentFunction is null || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        Erlang.Pattern.Variable next, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Call direct },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Tuple row]
                            }], Body: var project
                        }]
                    } choice
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable original, Erlang.Pattern.Literal { Value: Atom mode }, Erlang.Pattern.Variable data,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        { Guard: null, Patterns: [var expected], Body: var retry },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Variable same }]
                    }
                }]
                || !ReadOnlyField(row, out int field, out var tag) || row.Items[field] is not Erlang.Pattern.Variable item
                || !DistinctBindings(
                    first,
                    a,
                    b,
                    next,
                    left,
                    right,
                    item
                )
                || !DistinctBindings(
                    original,
                    data,
                    x,
                    y,
                    result
                ) || same.Name != result.Name
                || !MatchesVariables(
                    query.Arguments,
                    left,
                    right,
                    a,
                    b
                )
                || !TryResolveOrdinaryCallTarget(query, out var module)
                || !MatchesVariables(
                    direct.Arguments,
                    first,
                    next,
                    left,
                    right
                ) || !HasOrdinaryClosedTryTarget(direct)
                || !MatchesVariables(
                    lookup.Arguments,
                    original,
                    data,
                    x,
                    y
                ) || !HasOrdinaryClosedTryTarget(lookup)
                || ReadCapturedProjectionEntry(localFunctions[(lookup.Function, 4)]) is not { Fallback: TupleTerm }
                || ReadClosedTuplePatternLiteral(expected) is not TupleTerm compare
                || ReadPairProjection(
                    project,
                    item,
                    left,
                    right,
                    new(StringComparer.Ordinal) { first.Name, a.Name, b.Name, next.Name, left.Name, right.Name, item.Name }
                )
                    is not { } projection
                || ReadCapturedProjection(
                    retry,
                    original,
                    null,
                    x,
                    y,
                    new(StringComparer.Ordinal) { original.Name, data.Name, x.Name, y.Name }
                ) is not { } capture)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int fallback = Label();
            int alternate = Label();
            int rejected = Label();
            int done = Label();
            int bad = Label();
            int unknown = Label();
            int invalid = Label();
            owner.Op(IsTuple, LabelTag, alternate);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTupleCheck(3, 2, failure);
            Allocate(4);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 3);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(query with { Module = module }, location);
            EmitCheckedPairSelector(accepted, fallback, unknown);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                unknown,
                XRegisterTag,
                1,
                tag,
                row.Items.Count
            );
            owner.EmitTuplePart(1, field, 0);
            EmitPairProjection(
                projection,
                at,
                4,
                bad,
                true
            );

            Mark(fallback);
            owner.EmitAtomTest(0, absent.Name, unknown);
            for (int i = 0; i < 4; i++)
            {
                ReloadOutgoingY(i, 3 - i);
            }

            EmitPreparedFrameTail(new EntryCall(
                direct,
                null,
                [],
                []
            ), at, 4);
            Mark(alternate);
            owner.EmitAtomTest(1, mode.Name, failure);
            owner.EmitTupleCheck(3, 2, failure);
            Allocate(3);
            ReloadOutgoingY(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            at = EmitBranchCall(lookup, location);
            owner.Op(ExactEqualTest, LabelTag, done);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.LiteralOperand(compare);
            ReloadOutgoingY(2, 0);
            EmitCapturedProjection(
                capture,
                at,
                3,
                rejected,
                invalid
            );
            Mark(done);
            owner.EmitFrameReturn(3);

            EmitPairProjectionFailure(projection, bad);
            Mark(unknown);
            EmitCaseEnd(CaseSourceLocation(choice));
            EmitPairProjectionFailure(capture.Projection, invalid);

            return true;

            void Allocate(int frame)
            {
                EmitFrameAllocation(4, frame);
                if (frame == 4)
                {
                    SaveOutgoingX(2, 2);
                }

                SaveOutgoingX(0, frame - 1);
                EmitRangeProjection(3, 0, 1);
                EmitRangeProjection(3, 1, 0);
            }
        }
    }
}
