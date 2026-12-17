using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Optional pair projection: tuple dispatch precedes the atom arm.
        // An unrecognised tag still raises case_clause with the intact X0.
        private bool TryEmitOptionalPairOutput(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Patterns: [], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call source,
                        Clauses: [
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Guard: null, Body: var missing },
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom present }, Erlang.Pattern.Variable field]
                            }],
                            Guard: var guard, Body: var mapped
                        },
                        ..] rows
                    } decision
                }] || IsWildcard(field) || ReadEntryCall(source, []) is not { } read)
            {
                return false;
            }

            EntryCall? operation;
            Term? afterEffect = null;
            if (missing is Expr.Call tail)
            {
                operation = ReadEntryCall(tail, []);
            }
            else if (missing is Expr.Sequence { Items: [Expr.Call action, var output] }
                && TryFoldSourceConstant(output, out var result))
            {
                operation = ReadEntryCall(action, []);
                afterEffect = result;
            }
            else
            {
                return false;
            }

            if (operation is null)
            {
                return false;
            }

            Expr.Call? convert = null;
            Term? fallback = null;
            if (guard is Expr.Call { Function: AutoImportNames.IsList } test && owner.ResolvesErlangBif(test)
                && MatchesVariables(test.Arguments, field)
                && mapped is Expr.Call apply && HasOrdinaryClosedTryTarget(apply) && MatchesVariables(apply.Arguments, field)
                && rows is [_, _,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable]
                    }], Body: var substitute
                }] && other.Equals(present) && TryFoldSourceConstant(substitute, out var value))
            {
                convert = apply;
                fallback = value;
            }
            else if (guard is not null || rows.Count != 2 || mapped is not Expr.Variable returned || returned.Name != field.Name)
            {
                return false;
            }

            int scalar = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 0);
            EmitEntryCall(read);
            var at = CallLocation(source, location);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                present,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            if (convert is not null)
            {
                int reject = Label();
                EmitProjectionTest(IsList, 0, reject);
                EmitRetiredBranch(convert, 0, at);
                Mark(reject);
                owner.EmitConstant(fallback!, 0);
            }
            owner.EmitFrameReturn(0);
            Mark(scalar);
            owner.EmitAtomTest(0, absent.Name, invalid);
            if (afterEffect is null)
            {
                EmitEntryCallArguments(operation);
                EmitPreparedFrameTail(operation, at, 0);
            }
            else
            {
                EmitEntryCall(operation, at);
                owner.EmitConstant(afterEffect, 0);
                owner.EmitFrameReturn(0);
            }
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision));

            return true;
        }

        private sealed record MaskedAtomChoice(
            Expr.Call First,
            Expr.Call Second,
            EntryCall Read,
            Atom Tag,
            Atom Default
        );

        private MaskedAtomChoice? ReadMaskedAtomChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Call { Arguments: [] } first,
                                Right: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call { Arguments: [] } second }
                            }
                        },
                    Expr.Case
                        {
                            Value: Expr.Call source, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item]
                                }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable disabled },
                                    Right: Expr.Call { Function: AutoImportNames.IsAtom } check
                                },
                                Body: Expr.Variable returned
                            },
                        ..,
                            { Guard: null, Patterns: [var skip], Body: Expr.Literal { Value: Atom otherwise } }] rows
                        }]
                    }
                }] || !DistinctBindings(saved, item) || !IsWildcard(skip) || disabled.Name != saved.Name
                || !owner.ResolvesErlangBif(check) || !MatchesVariables(check.Arguments, item) || returned.Name != item.Name
                || ReadEntryCall(source, []) is not { } read)
            {
                return null;
            }

            // A fully constant fallback subsumes any earlier literal arm
            // returning exactly that value. Guards here cannot have effects.
            foreach (var row in rows.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom }],
                        Guard: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable bypass },
                        Body: Expr.Literal { Value: Atom defaultValue }
                    } || bypass.Name != saved.Name || !defaultValue.Equals(otherwise))
                {
                    return null;
                }
            }

            HashSet<Term> booleans = [Term.A(ErlangBooleanAtoms.True), Term.A(ErlangBooleanAtoms.False)];

            return HasLocalLiteralExits(first, booleans) && HasLocalLiteralExits(second, booleans)
                ? new(
                    first,
                    second,
                    read,
                    tag,
                    otherwise
                ) : null;
        }

        private bool TryEmitMaskedAtomChoice(FunctionDefinition function)
        {
            if (ReadMaskedAtomChoice(function) is not { } plan)
            {
                return false;
            }

            int evaluate = Label();
            int join = Label();
            int otherwise = Label();
            EmitGeneralFrame(0, 0, 1);
            var at = EmitBranchCall(plan.First, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, evaluate);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0, YRegisterTag);
            JumpTo(join);
            Mark(evaluate);
            at = EmitBranchCall(plan.Second, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            Mark(join);
            EmitEntryCall(plan.Read, at);
            EmitProjectionTest(IsTuple, 0, otherwise);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                otherwise,
                TupleTypeBits
            );
            owner.Op(ExactNotEqualTest, LabelTag, otherwise);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            owner.EmitTuplePart(0, 1, 0);
            EmitProjectionTest(IsAtom, 0, otherwise);
            owner.EmitFrameReturn(1);
            Mark(otherwise);
            owner.EmitConstant(plan.Default, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
