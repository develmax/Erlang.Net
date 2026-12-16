using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A finite private selector can omit one table entry exactly
        // when its inferred alternatives equal all guarded keys. The
        // result of an unsuccessful outer match is the untouched X0.
        private bool TryEmitFiniteResultRewrite(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context,
                        Erlang.Pattern.Variable mode],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.List
                            {
                                Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Variable position] }], Tail: Expr.Variable tail
                            }]
                        } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal code, Erlang.Pattern.Literal extra, var skip] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable local,
                                    Value: Expr.Case { Value: Expr.Variable selector, Clauses: var choices }
                                },
                            Expr.Tuple result]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable original }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    context,
                    mode,
                    other
                ) || !DistinctBindings(
                    input,
                    context,
                    mode,
                    local
                )
                || !HasOrdinaryClosedTryTarget(read) || key.Name != mode.Name || position.Name != context.Name
                || tail.Name != input.Name || selector.Name != mode.Name || !IsWildcard(skip) || other.Name != original.Name
                || choices.Count < 3 || ReadFiniteAtomArguments(function, 2, requireInferredAtomType: false) is not { } finite
                || finite.Count != choices.Count)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            foreach (var arm in choices)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom name }] }
                    || !finite.Contains(name) || !TryFoldSourceConstant(arm.Body, out var value) || !arms.TryAdd(name, value))
                {
                    return false;
                }
            }

            var parameters = new Dictionary<string, int> { [input.Name] = 0, [context.Name] = 1, [mode.Name] = 2 };
            var prepare = ReadCallArgumentConstructions(
                read.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: parameters
            );
            var build = ReadCallArgumentConstructions(
                [result],
                -1,
                new Dictionary<string, int> { [context.Name] = 1, [mode.Name] = 0 },
                inputs: new Dictionary<string, int> { [local.Name] = 0 }
            );
            if (prepare is null || build is null)
            {
                return false;
            }

            var order = arms.Keys.Reverse().ToArray();
            var targets = order.ToDictionary(name => name, _ => Label());
            int join = Label();
            int exit = Label();
            EmitFrameAllocation(function.Arity, 2, prepare.Constructions.Sum(item => item.HeapWords));
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            EmitCallArgumentConstructions(prepare, -1, heapChecked: true);
            EmitBranchCall(read, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                exit
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, 3, exit);
            owner.EmitTuplePart(1, 0, 2);
            Check(2, code.Value);
            owner.EmitTuplePart(1, 1, 1);
            Check(1, extra.Value);
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(0, AtomTypeBits, registerTag: YRegisterTag);
            owner.EmitMembershipSelectTable(targets[order[^1]], arms.Keys.Skip(1)
                .Select(name => ((Term)name, targets[name])).ToArray());
            foreach (var name in order)
            {
                Mark(targets[name]);
                owner.EmitConstant(arms[name], 0);
                if (!name.Equals(order[^1]))
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            EmitCallArgumentConstructions(build, -1);
            owner.EmitFrameReturn(2);
            Mark(exit);
            owner.EmitFrameReturn(2);

            return true;

            void Check(int source, Term value)
            {
                owner.Op(ExactEqualTest, LabelTag, exit);
                owner.Operand(XRegisterTag, source);
                owner.LiteralOperand(value);
            }
        }

        // The call-site proof includes recursive edges. Only a closed
        // union of a singleton atom and tagged pairs permits omission of
        // the tuple arity check and the final list guard.
        private bool TryEmitClosedPairReports(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses.Count < 4
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom single }, Erlang.Pattern.Variable context],
                    Body: Expr.Call { Function: AutoImportNames.Throw, Arguments: [Expr.Tuple] } absent
                }
                || function.Clauses[^1] is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] },
                        Erlang.Pattern.Variable position],
                    Guard: Expr.Call guard,
                    Body: Expr.Call { Function: AutoImportNames.Throw, Arguments: [Expr.Tuple] } report
                }
                || !owner.ResolvesErlangBif(absent) || !owner.ResolvesErlangBif(report)
                || IsWildcard(context) || !DistinctBindings(key, value, position)
                || !IsUnaryBif(guard, AutoImportNames.IsList, key))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, (Term Replacement, Expr.Call Tail)>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable detail] },
                            Erlang.Pattern.Variable extra],
                        Body: Expr.Call
                        {
                            Arguments: [
                            Expr.Tuple { Items: [var prefix, Expr.Variable field] }, Expr.Variable carrier]
                        } tail
                    }
                    || !DistinctBindings(detail, extra) || detail.Name != field.Name || carrier.Name != extra.Name
                    || tail.Function != function.Name || !HasOrdinaryClosedTryTarget(tail)
                    || !TryFoldSourceConstant(prefix, out var replacement) || replacement is not Cons
                    || !rows.TryAdd(tag, (replacement, tail)))
                {
                    return false;
                }
            }

            bool atomSeen = false;
            bool pairSeen = false;
            bool listSeen = false;
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var callers))
            {
                return false;
            }

            foreach (var caller in callers)
            {
                if (caller.Call.Arguments[0] is Expr.Literal { Value: Atom item } && item.Equals(single))
                {
                    atomSeen = true;
                }
                else if (caller.Call.Arguments[0] is Expr.Tuple { Items: [var tag, _] }
                    && TryFoldSourceConstant(tag, out var constant))
                {
                    if (constant is Atom label && rows.ContainsKey(label))
                    {
                        pairSeen = true;
                    }
                    else if (constant is Cons)
                    {
                        listSeen = true;
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (!atomSeen || !pairSeen || !listSeen)
            {
                return false;
            }

            var pair = ReadCallArgumentConstructions(
                report.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [key.Name] = 2, [value.Name] = 0, [position.Name] = 1 }
            );
            var atom = ReadCallArgumentConstructions(
                absent.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [context.Name] = 1 }
            );
            if (pair is null || atom is null)
            {
                return false;
            }

            var labels = rows.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            int other = Label();
            int missing = Label();
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, TupleTypeBits | AtomTypeBits);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitMembershipSelect(
                2,
                other,
                rows.Keys.Select(tag => ((Term)tag, labels[tag])),
                AtomTypeBits | ConsTypeBits
            );
            foreach (var (tag, row) in rows.Reverse())
            {
                Mark(labels[tag]);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(row.Replacement);
                owner.Operand(XRegisterTag, 0);
                EmitPreparedTail(row.Tail, location);
            }

            Mark(other);
            EmitCallArgumentConstructions(pair, -1);
            EmitPreparedTail(report with
            {
                Module = ErlangModuleNames.Module
            }, location);
            Mark(missing);
            EmitCallArgumentConstructions(atom, -1);
            EmitPreparedTail(absent with
            {
                Module = ErlangModuleNames.Module
            }, location);

            return true;
        }
    }
}
