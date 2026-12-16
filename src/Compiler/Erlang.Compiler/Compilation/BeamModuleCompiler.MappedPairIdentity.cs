using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedPairIdentity(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [_, _, ..,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable retained
                            }]
                        } decision
                    }]
                || !DistinctBindings(input, other) || selector.Name != input.Name
                || retained.Name != other.Name && retained.Name != input.Name)
            {
                return false;
            }

            var branches = new SortedDictionary<Atom, (Action<int> Emit, Expr.RecordAccess? Field)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in decision.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable bound,
                                Value: Expr.Call { Arguments: [var argument] } convert
                            },
                        Expr.Tuple { Items: [Expr.Literal tag, var result] }]
                        }
                    }
                    || !DistinctBindings(input, value, bound) || !BindActionCall(ref convert) || branches.ContainsKey(key))
                {
                    return false;
                }

                if (argument is Expr.Variable source && source.Name == value.Name
                    && result is Expr.Variable mapped && mapped.Name == bound.Name)
                {
                    branches.Add(
                        key,
                        (_ =>
                    {
                        EmitFrameAllocation(3, 0);
                        owner.MoveToX0(XRegisterTag, 2);
                        EmitBranchCall(convert, owner.lastEmittedLine);
                        EmitOwnedRecordHeap(3, 1);
                        EmitMatchedPair(tag.Value, 0);
                        owner.EmitFrameReturn(0);
                    }, null)
                    );
                }
                else if (argument is Expr.RecordAccess access && result is Expr.RecordUpdate
                {
                    Value: Expr.Variable record,
                    Fields: [{ Value: Expr.Variable item } changed]
                } update
                    && record.Name == value.Name && item.Name == bound.Name
                    && IsFoldField(
                        access,
                        value.Name,
                        update.Name,
                        update.Arity
                    )
                    && changed.Index > 0 && changed.Index < update.Arity && access.Index > 0 && access.Index < update.Arity)
                {
                    // A normal return from a generated mapper with no append tail always has a list spine.
                    bool list = HasFixedCallResult(
                        convert,
                        body =>
                        IsProperListValue(body, []) || body is Expr.Call mapper && HasOrdinaryClosedTryTarget(mapper)
                            && localFunctions[(mapper.Function, mapper.Arguments.Count)].HasNilTerminatedMapperResult
                    );
                    branches.Add(
                        key,
                        (reject =>
                    {
                        owner.EmitRecordTest(
                            reject,
                            XRegisterTag,
                            2,
                            Term.A(access.Name),
                            access.Arity
                        );
                        EmitFrameAllocation(3, 1);
                        SaveOutgoingX(2, 0);
                        owner.EmitTuplePart(2, access.Index, 0);
                        EmitBranchCall(convert, owner.lastEmittedLine);
                        EmitOwnedRecordHeap(update.Arity + 4, 1);
                        EmitOwnedRecordUpdate(
                            update.Arity,
                            YRegisterTag,
                            0,
                            0,
                            [(changed.Index, XRegisterTag, 0, null)],
                            operandType: list ? ProperListTypeBits : 0
                        );
                        EmitMatchedPair(tag.Value, 0);
                        owner.EmitFrameReturn(1);
                    }, access)
                    );
                }
                else
                {
                    return false;
                }
            }

            if (branches.Values.All(row => row.Field is null))
            {
                return false;
            }

            var labels = branches.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int fallback = Label();
            var failures = branches.Reverse().Where(pair => pair.Value.Field is not null)
                .ToDictionary(pair => pair.Key, _ => Label());
            owner.EmitTupleCheck(0, 2, fallback);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitMembershipSelect(1, fallback, branches.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, arm) in branches.Reverse())
            {
                Mark(labels[key]);
                arm.Emit(failures.GetValueOrDefault(key));
            }

            Mark(fallback);
            owner.instructions.WriteByte(Return);
            foreach (var (key, label) in failures)
            {
                EmitColumnRecordFailure(
                    label,
                    branches[key].Field!,
                    XRegisterTag,
                    2
                );
            }

            return true;
        }
    }
}
