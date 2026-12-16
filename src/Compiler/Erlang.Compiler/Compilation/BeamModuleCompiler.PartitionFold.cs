using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReadPartitionStep(
            FunctionDefinition function,
            out ActionShape? tag,
            out Expr.Call test,
            out Term keys,
            out Expr.Call finish,
            out int entry
        )
        {
            tag = null;
            test = finish = null!;
            keys = null!;
            entry = 0;
            if (function.Clauses.Count is not (2 or 3) || function.Arity != 3 || !owner.SsaTypeInferenceEnabled
                || function.Clauses[^2] is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head] }, _, _],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Member,
                            DynamicRemote: false, Arguments: [Expr.Variable current, var source]
                        } predicate,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var accept },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var reject }
                        ]
                    }
                } row
                || current.Name != head.Name || !TryFoldSourceConstant(source, out keys)
                || keys is not Cons || !IsPartitionStep(
                    accept,
                    function,
                    row,
                    true
                ) || !IsPartitionStep(
                    reject,
                    function,
                    row,
                    false
                )
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Tuple { Items: [Expr.Variable kept, Expr.Call { Arguments: [Expr.Variable input] } last] }
                }
                || !IsEmptyListPattern(nil) || !DistinctBindings(a, b) || kept.Name != a.Name || input.Name != b.Name
                || !BindActionCall(ref last) || !entries.TryGetValue((function.Name, 3), out entry))
            {
                return false;
            }


            if (function.Clauses.Count == 3)
            {
                var first = function.Clauses[0];
                if (first.Patterns is not [Erlang.Pattern.List { Items: [var item] }, _, _]
                    || ReadActionShape(item) is not { Alias: not null, Members: [] } shape
                    || !IsPartitionStep(
                        first.Body,
                        function,
                        first,
                        true
                    ))
                {
                    return false;
                }

                tag = shape;
            }

            test = predicate;
            finish = last;

            return true;
        }

        private static bool IsPartitionStep(
            Expr expression,
            FunctionDefinition function,
            Clause row,
            bool left
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [var first],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                }
                || expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable rest, var x, var y]
                } call
                || call.Function != function.Name || rest.Name != tail.Name
                || (left ? x : y) is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable prior }
                || (left ? y : x) is not Expr.Variable other
                || prior.Name != (left ? a : b).Name || other.Name != (left ? b : a).Name)
            {
                return false;
            }

            var item = first as Erlang.Pattern.Variable ?? ReadActionShape(first)?.Alias;

            return item is not null && head.Name == item.Name && DistinctBindings(
                item,
                tail,
                a,
                b
            );
        }

        private bool TryEmitPartitionFold(FunctionDefinition function, int failure)
        {
            if (!ReadPartitionStep(
                function,
                out var tag,
                out var test,
                out var keys,
                out var finish,
                out var entry
            ))
            {
                return false;
            }

            int select = tag is null ? 0 : Label();
            int negative = Label();
            int empty = Label();
            int target = owner.LocalCallTarget(function.Name, 3, entry);
            owner.EmitNonemptyList(0, empty);
            if (tag is not null)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                tag.Check(this, 3, select);
                EmitOwnedRecordHeap(ConsHeapWords, 4);
                EmitListCell(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                EmitTailLocal(target, 3, null);
                Mark(select);
                EmitFrameAllocation(4, 4);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(0, 1);
            }
            else
            {
                EmitFrameAllocation(3, 4);
            }

            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            if (tag is null)
            {
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
            }

            int element = tag is null ? 1 : 0;
            owner.EmitConstant(keys, 1);
            if (tag is null)
            {
                ReloadOutgoingY(element, 0);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
            }

            EmitBranchCall(test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
            EmitStep(1, 2);
            Mark(negative);
            EmitStep(2, 1);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCall(finish, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;

            void EmitStep(int changed, int keptIndex)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, element);
                owner.Operand(YRegisterTag, 4 - changed);
                owner.Operand(XRegisterTag, changed);
                ReloadOutgoingY(4 - keptIndex, keptIndex);
                ReloadOutgoingY(1 - element, 0);
                EmitTailLocal(target, 3, 4);
            }
        }

        private bool TryEmitRepeatedFieldValue(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var a], Body: Expr.Literal { Value: Atom x } },
                { Guard: null, Patterns: [var b], Body: Expr.Literal { Value: Atom y } },
                { Guard: null, Patterns: [var wildcard], Body: Expr.Literal { Value: Atom fallback } }]
                || !IsWildcard(wildcard) || !x.Equals(y)
                || ReadActionShape(a) is not { Members: [{ Shape: Erlang.Pattern.Literal { Value: Atom left } } l] } first
                || ReadActionShape(b) is not { Members: [{ Shape: Erlang.Pattern.Literal { Value: Atom right } } r] } second
                || !first.Tag.Equals(second.Tag) || first.Width != second.Width || l.Index != r.Index || left.Equals(right))
            {
                return false;
            }

            int hit = Label();
            int miss = Label();
            first.Check(this, 0, miss);
            owner.EmitTuplePart(0, l.Index, 0);
            if (TermOrder.Compare(left, right, exact: true) > 0)
            {
                (left, right) = (right, left);
            }

            owner.EmitAtomSelection(
                0,
                miss,
                left.Name,
                hit,
                right.Name,
                hit
            );
            Mark(hit);
            owner.EmitConstant(x, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitConstant(fallback, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
