using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SwitchedRecordField(
            int Register,
            Atom Sentinel,
            Expr.RecordAccess Access,
            string Comparison
        );

        private sealed record SwitchedRecordRows(
            Atom Inner,
            Atom Kind,
            int Width,
            SwitchedRecordField[] Fields,
            Expr.Call Invalid
        );

        private SwitchedRecordRows? ReadSwitchedRecordRows(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Arity + 3 >= FirstReservedXRegister || function.IsStrictRecursiveListMapper
                || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable row] },
                            Erlang.Pattern.Variable retained, Erlang.Pattern.Literal { Value: Atom kind }, ..] fields
                        }], Tail: Erlang.Pattern.Variable tail
                    }, ..] arguments,
                    Body: Expr.List { Items: [Expr.Tuple result], Tail: Expr.Call recur }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable rest }, ..] others,
                    Body: Expr.Call skip
                },
                { Guard: null, Patterns: [var nil, ..] end, Body: var exhausted },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable invalid, ..] bad,
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: ErlangModuleNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } }, Expr.Variable cause]
                        }]
                    } error
                }]
                || !fields.Skip(3).All(IsWildcard) || !IsWildcard(ignored) || !IsEmptyListPattern(nil)
                || !IsNilExpression(exhausted) || !end.Skip(1).All(IsWildcard) || !bad.Skip(1).All(IsWildcard)
                || IsWildcard(invalid) || invalid.Name != cause.Name
                || !IndependentVariables(arguments.Skip(1)) || !IndependentVariables(others.Skip(1))
                || !MatchesVariables(result.Items, retained, row)
                || !IsThreadEdge(recur, function) || !IsThreadEdge(skip, function))
            {
                return null;
            }

            var parameters = arguments.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var forwarded = others.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([row, retained, tail, .. parameters]) || !DistinctBindings([rest, .. forwarded])
                || !MatchesVariables(recur.Arguments, [tail, .. parameters])
                || !MatchesVariables(skip.Arguments, [rest, .. forwarded]))
            {
                return null;
            }

            var tests = new List<SwitchedRecordField>();
            foreach (var test in ReadConjuncts(guard))
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable key,
                            Right: Expr.Literal { Value: Atom sentinel }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.RecordAccess { Value: Expr.Variable source } access, Right: Expr.Variable expected
                        } comparison
                    }
                    || key.Name != expected.Name || source.Name != row.Name || access.Index <= 0 || access.Index >= access.Arity)
                {
                    return null;
                }

                int index = Array.FindIndex(parameters, parameter => parameter.Name == key.Name);
                if (index < 0)
                {
                    return null;
                }
                tests.Add(new(
                    index + 1,
                    sentinel,
                    access,
                    comparison.Operator
                ));
            }

            return tests.Count > 0 ? new(
                tag,
                kind,
                fields.Count,
                tests.ToArray(),
                error
            ) : null;
        }

        private bool TryEmitSwitchedRecordRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }],
                    Body: Expr.Call { Arguments: [Expr.Call source, ..] } invoke
                }] && HasOrdinaryClosedTryTarget(invoke) && fields.Count == invoke.Arguments.Count
                && ReadSwitchedRecordRows(localFunctions[(invoke.Function, invoke.Arguments.Count)]) is not null
                && IndependentVariables(fields.Skip(1)) && !fields.Skip(1).Any(IsWildcard)
                && TryResolveOrdinaryCallTarget(source, out _))
            {
                var columns = fields.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                var targets = columns.Select(field => Array.FindIndex(invoke.Arguments.ToArray(),
                    value => value is Expr.Variable variable && variable.Name == field.Name)).ToArray();
                var constants = new List<(int Destination, Term Value)>();
                foreach (var arg in source.Arguments)
                {
                    if (!TryFoldSourceConstant(arg, out var constant))
                    {
                        return false;
                    }
                    constants.Add((constants.Count, constant));
                }
                if (!targets.All(index => index > 0))
                {
                    return false;
                }

                EmitDetailRecordTest(
                    0,
                    fields.Count,
                    tag,
                    failure
                );
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitOrderedTailMoves([], constants);
                var at = EmitBranchCall(source, location);
                for (int i = 0; i < targets.Length; i++)
                {
                    EmitSavedRecordField(0, i + 1, targets[i]);
                }
                EmitRetiredBranch(invoke, 1, at);

                return true;
            }

            if (ReadSwitchedRecordRows(function) is not { } plan || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int item = function.Arity;
            int checkedValue = item + 1;
            int retained = item + 2;
            int scratch = item + 3;
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                item,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(item, plan.Width, skip);
            owner.EmitTuplePart(item, 0, checkedValue);
            // This sibling remains a live argument of the frame on every successful guard path.
            owner.frameEntryTupleReads.Add((entry, item, 1, retained));
            owner.EmitTuplePart(item, 1, retained);
            owner.EmitCatchTagTest(checkedValue, plan.Inner.Name, skip);
            owner.EmitTuplePart(item, 2, item);
            owner.EmitAtomTest(item, plan.Kind.Name, skip);
            owner.EmitTuplePart(checkedValue, 1, item);
            foreach (var check in plan.Fields)
            {
                EmitSwitchedRecordField(
                    check,
                    item,
                    checkedValue,
                    scratch,
                    skip
                );
            }

            EmitFrameAllocation(retained + 1, 2);
            SaveOutgoingX(item, 0);
            SaveOutgoingX(retained, 1);
            owner.EmitFieldCall(function.Arity, entry);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (YRegisterTag, 0));
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, item);
            owner.EmitMappingEnd(empty, Label(), plan.Invalid.SourceLine == 0 ? null : CallLocation(plan.Invalid, location));

            return true;
        }

        // erl_expand_records substitutes a non-boolean on a failed record
        // check. The strict conjunction below routes it to the guard's
        // rejection edge, including a correct-width tuple with a wrong tag.
        private const string RecordGuardFailureAtom = "fail";

        private void EmitSwitchedRecordField(
            SwitchedRecordField check,
            int record,
            int valid,
            int value,
            int failure
        )
        {
            int failedRecord = Label();
            int projected = Label();
            int accepted = Label();
            EmitColumnComparison(
                check.Register,
                check.Sentinel,
                accepted,
                ExactNotEqualTest
            );
            owner.EmitRecordTest(
                failedRecord,
                XRegisterTag,
                record,
                Term.A(check.Access.Name),
                check.Access.Arity
            );
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), valid);
            owner.Op(Jump, LabelTag, projected);
            Mark(failedRecord);
            owner.EmitConstant(Term.A(RecordGuardFailureAtom), valid);
            Mark(projected);
            owner.Op(BifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
            owner.Operand(BeamWire.IntegerTag, check.Access.Index + 1);
            owner.Operand(XRegisterTag, record);
            owner.Operand(XRegisterTag, value);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, check.Comparison, 2));
            owner.Operand(XRegisterTag, value);
            owner.Operand(XRegisterTag, check.Register);
            owner.Operand(XRegisterTag, value);
            owner.Op(BifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.And, 2));
            owner.EmitTypedRegister(valid, AtomTypeBits);
            owner.EmitTypedRegister(value, AtomTypeBits);
            owner.Operand(XRegisterTag, valid);
            owner.EmitAtomTest(valid, ErlangBooleanAtoms.True, failure);
            Mark(accepted);
        }
    }
}
