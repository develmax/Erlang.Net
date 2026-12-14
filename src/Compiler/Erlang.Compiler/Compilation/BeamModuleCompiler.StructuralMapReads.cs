using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasStructuralMapArgument(FunctionDefinition function, int argument) =>
            owner.HasMapEntryFact((function.Name, function.Arity), argument)
            || ProvesStructuralValue(function, argument, new MapShape());

        private void EmitStructuralMapRead(int key, int map, int destination)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            owner.Operand(XRegisterTag, key);
            owner.EmitTypedRegister(map, MapTypeBits);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitRecordConsMapUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, var alias],
                        Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                                    Arguments: [Expr.Variable index, Expr.List
                                    {
                                        Items: [Expr.Variable item], Tail: Expr.Call
                                        {
                                            DynamicRemote: false, IsCoreMapDefault: true,
                                            Arguments: [Expr.Variable lookup, Expr.Variable input, var fallback]
                                        }
                                    }, Expr.Variable table]
                                }
                            } changed]
                        } update
                    }]
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    key,
                    head,
                    record.State,
                    field
                ) || record.Field != changed.Index
                || original.Name != record.State.Name || index.Name != key.Name || item.Name != head.Name
                || table.Name != field.Name || input.Name != field.Name || lookup.Name != key.Name
                || !TryFoldSourceConstant(fallback, out var missing))
            {
                return false;
            }

            // A checked record does not establish the type of its field.
            // A missing key selects the default, a non-map raises badmap.
            if (!HasProvenRecordInput(
                function,
                2,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    Term.A(update.Name),
                    update.Arity
                );
            }

            int invalid = Label();
            owner.EmitTuplePart(2, record.Field, 3);
            EmitProjectionTest(IsMap, 3, invalid);
            EmitKnownMapDefault(
                XRegisterTag,
                3,
                4,
                () => owner.Operand(XRegisterTag, 0),
                missing
            );
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 4, 1);
            EmitMapInstruction(
                false,
                0,
                3,
                4,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            // The exact key is either new or holds a cons with its former
            // value as tail. The map has changed even for improper tails.
            EmitOwnedRecordHeap(update.Arity + 1, 3);
            EmitSingleRecordWrite(
                update.Arity,
                record.Field,
                XRegisterTag,
                2,
                XRegisterTag,
                0,
                RecordCopyHint,
                () => owner.EmitTypedRegister(0, MapTypeBits)
            );
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitDefaultMapError(XRegisterTag, 3, null);

            return true;
        }

        private bool TryEmitMappedConsUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, Erlang.Pattern.Variable table],
                        Body: Expr.Map
                        {
                            Base: Expr.Variable basis, Fields: [
                                {
                                    Exact: var exact, Key: Expr.Variable field,
                                    Value: Expr.List { Items: [Expr.Variable item], Tail: Expr.Call { DynamicRemote: false } lookup }
                                }]
                        }
                    }]
                || !DistinctBindings(key, head, table) || basis.Name != table.Name || field.Name != key.Name
                || item.Name != head.Name || !ReadsMapGet(lookup) || !MatchesVariables(lookup.Arguments, key, table)
                || !HasStructuralMapArgument(function, 2))
            {
                return false;
            }

            // A successful lookup proves the exact key is present, even
            // when the value is not a list. Build an ordinary cons cell.
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(0, 2, 3);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitMapInstruction(
                exact,
                0,
                2,
                3,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCapturedKeyMapper(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable table],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { Arguments: [Expr.Call { DynamicRemote: false } lookup] } invoke],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } loop
                    }
                }, ..]
                || !DistinctBindings(key, tail, table) || loop.Function != function.Name
                || !MatchesVariables(loop.Arguments, tail, table) || !ReadsMapGet(lookup)
                || !MatchesVariables(lookup.Arguments, key, table) || !BindActionCall(ref invoke)
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || !HasStructuralMapArgument(function, 1))
            {
                return false;
            }

            // Keep the projection before the first frame. Neither the
            // lookup nor list destructuring needs a saved register.
            int empty = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(2, 1, 2);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(invoke, CallLocation(lookup, location));
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, 2);
            if (function.Clauses[^1].Body is Expr.Call failure && CallLocation(failure, location) == location)
            {
                owner.EmitMappingEnd(empty, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }
    }
}
