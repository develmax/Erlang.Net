using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MembershipDefault(
            SortedDictionary<Atom, Integer> Atoms,
            Integer Empty,
            Expr.Call Test,
            Term Needle,
            Integer Present,
            Integer Absent
        );

        // All successful paths return integers, but the final identity
        // clause makes the result range unbounded.
        private MembershipDefault? ReadMembershipDefault(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [_, _, ..,
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Nil } or Erlang.Pattern.List { Items: [], Tail: null }],
                    Guard: null, Body: var empty
                },
                {
                    Patterns: [Erlang.Pattern.Variable list], Guard: { } listGuard,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Member,
                            Arguments: [var key, Expr.Variable source]
                        } test
                    } choice
                },
                {
                    Patterns: [Erlang.Pattern.Variable value], Guard: { } integerGuard,
                    Body: Expr.Variable result
                }
                ]
                || IsWildcard(list) || IsWildcard(value) || result.Name != value.Name || source.Name != list.Name
                || !IsDirectStateBif(listGuard, AutoImportNames.IsList, list.Name)
                || !IsDirectStateBif(integerGuard, AutoImportNames.IsInteger, value.Name)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || !TryFoldSourceConstant(key, out var needle)
                || !TryFoldSourceConstant(yes, out var present) || present is not Integer onMatch
                || !TryFoldSourceConstant(no, out var absent) || absent is not Integer onMiss
                || !TryFoldSourceConstant(empty, out var initial) || initial is not Integer onEmpty)
            {
                return null;
            }

            var atoms = new SortedDictionary<Atom, Integer>(MapKeyOrder);
            foreach (var row in function.Clauses.SkipLast(3))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }] }
                    || !TryFoldSourceConstant(row.Body, out var literal) || literal is not Integer number
                    || !atoms.TryAdd(tag, number))
                {
                    return null;
                }
            }

            return new(
                atoms,
                onEmpty,
                test,
                needle,
                onMatch,
                onMiss
            );
        }

        private bool TryEmitMembershipDefault(FunctionDefinition function, int failure)
        {
            if (ReadMembershipDefault(function) is not { } plan)
            {
                return false;
            }

            int notAtom = Label();
            int list = Label();
            int integer = Label();
            int absent = Label();
            int empty = Label();
            var targets = new Dictionary<Integer, int> { [plan.Empty] = empty };
            foreach (var value in plan.Atoms.Values.Reverse())
            {
                if (!targets.ContainsKey(value))
                {
                    targets.Add(value, Label());
                }
            }

            EmitProjectionTest(IsAtom, 0, notAtom);
            EmitAtomMatrixSelection(
                0,
                list,
                plan.Atoms.Select(item => (item.Key, targets[item.Value])),
                AtomTypeBits
            );
            foreach (var (literal, label) in targets)
            {
                if (label != empty)
                {
                    Mark(label);
                    owner.EmitLiteralReturn(literal);
                }
            }

            Mark(notAtom);
            EmitProjectionTest(IsNil, 0, list);
            Mark(empty);
            owner.EmitLiteralReturn(plan.Empty);
            Mark(list);
            EmitProjectionTest(IsNonemptyList, 0, integer);
            EmitFrameAllocation(1, 0);
            owner.EmitOrderedTailMoves([(1, 0)], [(0, plan.Needle)]);
            EmitBranchCall(plan.Test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
            owner.EmitConstant(plan.Present, 0);
            owner.EmitFrameReturn();
            Mark(absent);
            owner.EmitConstant(plan.Absent, 0);
            owner.EmitFrameReturn();

            // The nil arm and the non-empty list arm already consumed
            // both list constructors, including improper cons cells.
            Mark(integer);
            owner.Op(IsInteger, LabelTag, failure);
            owner.EmitTypedRegister(0, AnyTypeBits & ~ProperListTypeBits);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record CheckedDictionaryResult(
            Expr.Case Decision,
            Term Key,
            Atom Missing,
            Expr.Call Raise,
            Term Reason,
            EventRecord Record
        );

        private CheckedDictionaryResult? ReadCheckedDictionaryResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Error or AutoImportNames.Throw or AutoImportNames.Exit,
                                Arguments: [var failure]
                            } raise
                        },
                        { Guard: null, Patterns: [var pattern], Body: Expr.Variable returned }
                        ]
                    } decision
                }]
                || !owner.ResolvesErlangBif(lookup) || !owner.ResolvesErlangBif(raise)
                || !TryFoldSourceConstant(failure, out var reason)
                || ReadEventRecord(pattern) is not { Alias: { } alias } record || alias.Name != returned.Name)
            {
                return null;
            }

            return new(
                decision,
                key.Value,
                missing,
                raise with
                {
                    Module = ErlangModuleNames.Module
                },
                reason,
                record
            );
        }

        private bool TryEmitCheckedDictionaryResult(FunctionDefinition function)
        {
            if (ReadCheckedDictionaryResult(function) is not { } plan)
            {
                return false;
            }

            int scalar = Label();
            int invalid = Label();
            owner.EmitDictionaryLookup(0, plan.Key);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                plan.Record.Count,
                plan.Record.Tag,
                invalid,
                TupleTypeBits
            );
            owner.instructions.WriteByte(Return);
            Mark(scalar);
            owner.EmitAtomTest(0, plan.Missing.Name, invalid);
            owner.EmitConstant(plan.Reason, 0);
            EmitPreparedTail(plan.Raise, location);
            EmitBinaryCaseFailure(plan.Decision, invalid, 0);

            return true;
        }
    }
}
