using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ComparisonSpine(
            Expr.Call Left,
            Expr.Call MapLeft,
            Expr.Call Right,
            Expr.Call MapRight,
            Term LeftParameter,
            Term RightParameter,
            Term LeftFailure,
            (Atom Outer, Atom Inner) RightFailure,
            (Atom Outer, Atom Inner) TypeFailure,
            Term Unequal,
            Atom Equal,
            Expr.Match FirstHead
        );

        private static bool ReadComparisonFailure(
            Expr body, out (Atom Outer, Atom Inner) result, params Erlang.Pattern.Variable[] inputs
        )
        {
            result = default;
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom outer }, Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, ..] } detail]
                } || !MatchesVariables(detail.Items.Skip(1).ToArray(), inputs))
                return false;

            result = (outer, inner);

            return true;
        }

        // A direct application with no environment. The equal pair wins
        // before either list test. Keep the two catches independent, including
        // failure of the match after the first catch.
        private ComparisonSpine? ReadComparisonSpine(Expr.Fun closure, Term constant)
        {
            if (closure.SelfName is not null || closure.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable v1, Erlang.Pattern.Variable v2],
                    Body: Expr.Literal { Value: Atom equal }
                },
                {
                    Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var testA, Right: var testB },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable a,
                            Value: Expr.Call { Arguments: [Expr.Variable sourceA, var argA] } tokensA
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable t1 },
                            Value: Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call runA },
                                Clauses: [
                                { Guard: var test, Patterns: [Erlang.Pattern.Variable nums], Body: Expr.Variable passed },
                                { Guard: null, Patterns: [var anyA], Body: var failureA }]
                            }
                        } first,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable b,
                            Value: Expr.Call { Arguments: [Expr.Variable sourceB, var argB] } tokensB
                        },
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call runB },
                            Clauses: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable seen], Tail: Erlang.Pattern.Variable t2 }],
                                Body: Expr.Literal { Value: Atom success }
                            },
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable t3 }],
                                Body: var mismatch
                            },
                            { Guard: null, Patterns: [var anyB], Body: var failureB }]
                        }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Body: var bad }]
                || IsWildcard(v1) || v1.Name != v2.Name || !equal.Equals(success) || !DistinctBindings(x, y)
                || !DistinctBindings(
                    left,
                    right,
                    a,
                    head,
                    b,
                    nums
                ) || !IsWildcard(anyA) || !IsWildcard(anyB)
                || !IsWildcard(t1) || !IsWildcard(t2) || !IsWildcard(t3)
                || !IndependentVariables(
                    [ignored],
                    left,
                    right,
                    a,
                    head,
                    b,
                    nums
                )
                || !IsUnaryEntryTest(testA, AutoImportNames.IsList, left) || !IsUnaryEntryTest(testB, AutoImportNames.IsList, right)
                || sourceA.Name != left.Name || sourceB.Name != right.Name || head.Name != seen.Name
                || !TryFoldSourceConstant(argA, out var paramA) || !TryFoldSourceConstant(argB, out var paramB)
                || !TryResolveOrdinaryCallTarget(tokensA, out _) || !TryResolveOrdinaryCallTarget(tokensB, out _)
                || !MatchesVariables(runA.Arguments, a) || !MatchesVariables(runB.Arguments, b)
                || !TryResolveOrdinaryCallTarget(runA, out var moduleA) || moduleA is not null
                || !TryResolveOrdinaryCallTarget(runB, out var moduleB) || moduleB is not null
                || !IsUnaryEntryTest(test, AutoImportNames.IsList, nums) || passed.Name != nums.Name
                || !ReadComparisonFailure(failureA, out var invalidA, left)
                || !ReadComparisonFailure(failureB, out var invalidB, right)
                || !ReadComparisonFailure(
                    bad,
                    out var invalidType,
                    x,
                    y
                )
                || !TryFoldSourceConstant(mismatch, out var unequal))
                return null;

            return new(
                tokensA,
                runA,
                tokensB,
                runB,
                paramA,
                paramB,
                Term.Tuple(invalidA.Outer, Term.Tuple(invalidA.Inner, constant)),
                invalidB,
                invalidType,
                unequal,
                equal,
                first
            );
        }

        private sealed record CheckedComparisonArm(
            ComparisonSpine Flow,
            Atom Expected,
            Atom Result,
            int Index,
            Term Replacement,
            Expr.Call Rejection,
            (Atom Outer, Atom Inner) Failure
        );

        private CheckedComparisonArm? ReadCheckedComparisonArm(
            Clause row,
            Erlang.Pattern.Variable reference,
            Term constant,
            Erlang.Pattern.Variable record,
            EventRecord shape,
            int index,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (row.Body is not Expr.Case
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Apply { Function: Expr.Fun callback, Arguments: [Expr.Variable a, Expr.Variable b] }
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom expected }],
                        Body: Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom result }, Expr.RecordUpdate
                            {
                                Value: Expr.Variable input, Fields: [{ Index: var changed, Value: var replacement }]
                            } update]
                        }
                    },
                    { Guard: null, Patterns: [var fallback], Body: Expr.Call { Arguments: [var reason] } fail }]
                }
                || !IsWildcard(fallback) || a.Name != reference.Name || !shape.Fields.TryGetValue(b.Name, out int selected)
                || selected != index || input.Name != record.Name || shape.Tag.Name != update.Name || shape.Count != update.Arity
                || !TryFoldSourceConstant(replacement, out var value) || !HasClosureInputs(callback, scope)
                || !ReadComparisonFailure(reason, out var bad, new Erlang.Pattern.Variable(b.Name))
                || ReadStackFreeThrow(fail) is not { } rejection || ReadComparisonSpine(callback, constant) is not { } flow)
                return null;

            return new(
                flow,
                expected,
                result,
                changed,
                value,
                rejection,
                bad
            );
        }

        private bool TryEmitCheckedComparisonRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable file,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call open,
                                    Clauses: [
                                    { Guard: null, Patterns: [var pair], Body: Expr.Variable data },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call rejected }]
                                }
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable record,
                                Value: Expr.Case
                                {
                                    Value: Expr.Catch { Operand: Expr.Call decode },
                                    Clauses: [
                                    { Guard: { } test, Patterns: [Erlang.Pattern.Variable checkedValue], Body: Expr.Variable valid },
                                    { Guard: null, Patterns: [var any], Body: Expr.Call { Arguments: [var reason] } invalid }]
                                }
                            },
                            Expr.Match { Pattern: var template, Value: var defaults },
                            Expr.Case
                            {
                                Value: Expr.Variable selector,
                                Clauses: [
                                { Guard: var guard, Patterns: [var checkedRow] } guarded,
                                { Guard: null, Patterns: [var plainRow] } other]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    file,
                    record,
                    error,
                    checkedValue,
                    new Erlang.Pattern.Variable(data.Name)
                )
                || !MatchesVariables(open.Arguments, input) || !TryResolveOrdinaryCallTarget(open, out _)
                || ReadEventRecord(pair) is not { Count: 2, Alias: null, Fields.Count: 1 } ok || !ok.Fields.ContainsKey(data.Name)
                || !MatchesVariables(rejected.Arguments, error) || ReadStackFreeThrow(rejected) is not { } reject
                || !MatchesVariables(decode.Arguments, file) || (!TryResolveOrdinaryCallTarget(decode, out _) && !IsUnaryEntryTest(decode, AutoImportNames.BinaryToTerm, file))
                || owner.ReadRecordTest(test) is not { Value: Expr.Variable check, Name: var tag, Arity: var width }
                || check.Name != checkedValue.Name || valid.Name != checkedValue.Name || !IsWildcard(any)
                || !TryFoldSourceConstant(reason, out var badValue) || ReadStackFreeThrow(invalid) is not { } bad
                || ReadEventRecord(template) is not { Alias: null, Fields.Count: 1 } prototype
                || !prototype.Tag.Equals(tag) || prototype.Count != width || ReadFoldTuple(defaults) is not { } tuple
                || tuple.Items.Count != width || tuple.Items[0] is not Expr.Literal { Value: Atom title } || !tag.Equals(title)
                || !TryFoldSourceConstant(tuple, out _) || selector.Name != record.Name
                || ReadEventRecord(checkedRow) is not { Alias: null, Fields.Count: 2 } tested
                || ReadEventRecord(plainRow) is not { Alias: null, Fields.Count: 1 } simple
                || !tested.Tag.Equals(tag) || !simple.Tag.Equals(tag) || tested.Count != width || simple.Count != width)
                return false;

            var (name, index) = prototype.Fields.Single();
            var reference = new Erlang.Pattern.Variable(name);
            var parameters = new[] { input, file, record, reference };
            if (!TryFoldSourceConstant(tuple.Items[index], out var constant) || constant is not Cons
                || !tested.Fields.Values.Contains(index) || !simple.Fields.Values.Contains(index))
                return false;

            var (flag, flagIndex) = tested.Fields.Single(pair => pair.Value != index);
            if (flagIndex >= index || !IsUnaryEntryTest(guard, AutoImportNames.IsInteger, new Erlang.Pattern.Variable(flag)))
                return false;

            Erlang.Pattern.Variable[] scopeA = [.. parameters, .. tested.Fields.Keys.Select(field => new Erlang.Pattern.Variable(field))];
            Erlang.Pattern.Variable[] scopeB = [.. parameters, .. simple.Fields.Keys.Select(field => new Erlang.Pattern.Variable(field))];
            if (!DistinctBindings(scopeA) || !DistinctBindings(scopeB)
                || ReadCheckedComparisonArm(
                    guarded,
                    reference,
                    constant,
                    record,
                    tested,
                    index,
                    scopeA
                ) is not { } first
                || ReadCheckedComparisonArm(
                    other,
                    reference,
                    constant,
                    record,
                    simple,
                    index,
                    scopeB
                ) is not { } second
                || first.Index != second.Index || !first.Result.Equals(second.Result) || !first.Replacement.Equals(second.Replacement))
                return false;

            const int slots = 5;
            int decoded = Label();
            var startA = ReserveComparisonLabels();
            int startB = Label();
            var blockB = ReserveComparisonLabels();
            int success = Label();
            int failed = Label();
            int badRecord = Label();
            int badInput = Label();
            int badFirst = Label();
            int badSecond = Label();
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots);
            var at = EmitBranchCall(open, location);
            EmitDetailRecordTest(
                0,
                2,
                ok.Tag,
                badInput
            );
            owner.EmitTuplePart(0, 1, 0);
            BeginProtected(4, decoded);
            EmitBranchCall(decode, at);
            EndProtected(4, decoded);
            SaveOutgoingX(0, 4);
            owner.EmitRecordTest(
                badRecord,
                YRegisterTag,
                4,
                tag,
                width
            );
            owner.EmitTuplePart(
                4,
                flagIndex,
                0,
                YRegisterTag
            );
            SaveEventField(4, index, 0);
            EmitProjectionTest(IsInteger, 0, startB);
            EmitComparison(first.Flow, startA, badFirst);
            owner.Op(ExactNotEqualTest, LabelTag, success);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(first.Expected);
            EmitRejection(first);
            Mark(startB);
            EmitComparison(second.Flow, blockB, badSecond);
            owner.EmitAtomTest(0, second.Expected.Name, failed);
            Mark(success);
            EmitOwnedRecordHeap(width + 1 + 3, 0);
            EmitOwnedRecordUpdate(
                width,
                YRegisterTag,
                4,
                0,
                [(first.Index, 0, 0, first.Replacement)]
            );
            EmitWrappingPair(first.Result, 0);
            owner.EmitFrameReturn(slots);
            Mark(failed);
            EmitRejection(second);
            Mark(badRecord);
            owner.EmitConstant(badValue, 1);
            Raise(bad);
            Mark(badInput);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Raise(reject);
            BadHead(badFirst, first.Flow);
            BadHead(badSecond, second.Flow);

            return true;

            void BadHead(int label, ComparisonSpine flow)
            {
                Mark(label);
                owner.EmitLine(flow.FirstHead.SourceLine == 0 ? CallLocation(flow.Left, location)
                    : new BeamSourceLocation(flow.FirstHead.PreprocessorFile ?? location.File, flow.FirstHead.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            void Raise(Expr.Call call)
            {
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(call, slots, location);
            }

            void EmitRejection(CheckedComparisonArm arm)
            {
                EmitNestedReason(arm.Failure, false, 1);
                Raise(arm.Rejection);
            }

            void EmitNestedReason((Atom Outer, Atom Inner) reasonTags, bool includeConstant, int destination)
            {
                EmitOwnedRecordHeap(includeConstant ? 7 : 6, 0);
                owner.EmitTupleHeader(XRegisterTag, includeConstant ? 3 : 2);
                owner.LiteralOperand(reasonTags.Inner);
                if (includeConstant)
                    owner.LiteralOperand(constant);

                owner.Operand(YRegisterTag, 0);
                owner.EmitTagMatchTuple(destination, (AtomTag, owner.Intern(reasonTags.Outer.Name)), (XRegisterTag, 0));
            }

            void BeginProtected(int token, int handler)
            {
                owner.Op(CatchEnter, YRegisterTag, token);
                owner.Operand(LabelTag, handler);
            }

            void EndProtected(int token, int handler)
            {
                Mark(handler);
                owner.Op(CatchEnd, YRegisterTag, token);
            }

            ComparisonLabels ReserveComparisonLabels() =>
                new(
                    Label(),
                    Label(),
                    Label(),
                    Label(),
                    Label(),
                    Label(),
                    Label(),
                    Label(),
                    Label()
                );

            void EmitComparison(ComparisonSpine flow, ComparisonLabels labels, int badHead)
            {
                BeginProtected(3, labels.Done);
                owner.Op(ExactNotEqualTest, LabelTag, labels.Equal);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(constant);
                owner.Op(IsList, LabelTag, labels.BadType);
                owner.Operand(YRegisterTag, 0);
                owner.EmitConstant(flow.LeftParameter, 1);
                owner.EmitConstant(constant, 0);
                EmitBranchCall(flow.Left, location);
                BeginProtected(2, labels.Left);
                Call(null, flow.MapLeft.Function, 1);
                EndProtected(2, labels.Left);
                EmitProjectionTest(IsList, 0, labels.BadLeft);
                JumpTo(labels.Head);
                Mark(labels.BadLeft);
                owner.EmitConstant(flow.LeftFailure, 0);
                Mark(labels.Head);
                owner.EmitNonemptyList(0, badHead);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 2);
                owner.EmitConstant(flow.RightParameter, 1);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(flow.Right, location);
                BeginProtected(1, labels.Right);
                Call(null, flow.MapRight.Function, 1);
                EndProtected(1, labels.Right);
                owner.EmitNonemptyList(0, labels.BadRight);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactEqualTest, LabelTag, labels.Unequal);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 2);
                Mark(labels.Equal);
                owner.EmitConstant(flow.Equal, 0);
                JumpTo(labels.Done);
                Mark(labels.Unequal);
                owner.EmitConstant(flow.Unequal, 0);
                JumpTo(labels.Done);
                Mark(labels.BadRight);
                EmitNestedReason(flow.RightFailure, false, 0);
                JumpTo(labels.Done);
                Mark(labels.BadType);
                EmitNestedReason(flow.TypeFailure, true, 0);
                EndProtected(3, labels.Done);
            }
        }

        private sealed record ComparisonLabels(
            int Left,
            int BadLeft,
            int Head,
            int Right,
            int Equal,
            int Unequal,
            int BadRight,
            int BadType,
            int Done
        );
    }
}
