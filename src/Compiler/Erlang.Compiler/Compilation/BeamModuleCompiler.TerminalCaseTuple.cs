using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTerminalCaseTuple(FunctionDefinition function, int functionInfo, Atom? omitted = null)
        {
            if (function.Clauses is [{ Body: Expr.Case { Value: Expr.Variable discriminant } choice } row])
            {
                // Branch-local {Key,Call} products and a shared {Selector,Phi}
                // have the same placement when every arm proves its own key.
                var normalized = new List<Clause>();
                foreach (var arm in choice.Clauses)
                {
                    if (arm is not
                        {
                            Patterns: [Pattern.Literal { Value: Atom testedKey }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom emittedKey }, Expr.Call operation] }
                        } || !testedKey.Equals(emittedKey))
                    {
                        return false;
                    }

                    normalized.Add(arm with { Body = operation });
                }

                // An empty name cannot come from a source variable. The usual
                // distinct-binding check below also rejects any generated clash.
                var assignment = new Expr.Match(new Pattern.Variable(string.Empty), choice with { Clauses = normalized });
                var product = new Expr.Tuple([discriminant, new Expr.Variable(string.Empty)]);
                function = function with { Clauses = [row with { Body = new Expr.Sequence([assignment, product]) }] };
            }

            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: var patterns,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable result,
                            Value: Expr.Case { Value: Expr.Variable selector } decision
                        }, Expr.Tuple tuple]
                    }
                }]
                || decision.Clauses.Count < 2
                || result.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            // beam_ssa_opt:tail_phi_cost permits up to three operations per
            // predecessor plus two. A dynamic put_tuple costs its arity plus one.
            int branchCount = decision.Clauses.Count;
            if ((tuple.Items.Count + 1L) * branchCount > 3L * branchCount + 2)
            {
                return false;
            }

            if (ReadTerminalCaseParameters(patterns, out int tupleInput) is not { } parameters
                || Array.IndexOf(parameters, selector.Name) is not (>= 0 and var selectorRegister)
                || Array.IndexOf(parameters, result.Name) >= 0)
            {
                return false;
            }

            var operands = new List<(int? Register, Term? Constant)>();
            int resultUses = 0;
            foreach (var item in tuple.Items)
            {
                switch (item)
                {
                    case Expr.Variable variable when variable.Name == result.Name:
                        resultUses++;
                        operands.Add((null, null));
                        break;
                    case Expr.Variable variable when Array.IndexOf(parameters, variable.Name) is >= 0 and var register:
                        operands.Add((register, null));
                        break;
                    default:
                        if (!AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                        {
                            return false;
                        }

                        operands.Add((null, constant));
                        break;
                }
            }

            if (resultUses != 1)
            {
                return false;
            }

            var branches = new List<(Atom Key, EntryCall Call, bool DoesNotReturn, int Tested, bool Nonempty)>();
            var keys = new HashSet<Atom>();
            foreach (var clause in decision.Clauses)
            {
                if (clause is not { Patterns: [Pattern.Literal { Value: Atom key }], Body: Expr.Call call }
                    || !keys.Add(key)
                    || ReadEntryCall(call, parameters) is not { } entry)
                {
                    return false;
                }

                int tested = -1;
                bool nonempty = false;
                if (clause.Guard is { } guard)
                {
                    // Keys are disjoint. A failed guard goes to case_end and
                    // cannot fall through to another arm having the same key.
                    string? narrowed = null;
                    if (guard is Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: var check,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable checkedList, Right: var empty
                            }
                        } && AttributeLiteral.TryNormalizeConstant(empty, out var nil) && nil is Nil)
                    {
                        guard = check;
                        narrowed = checkedList.Name;
                        nonempty = true;
                    }

                    if (guard is not Expr.Call { Function: "is_list", Arguments: [Expr.Variable list] } predicate
                        || !owner.ResolvesErlangBif(predicate) || narrowed is not null && narrowed != list.Name
                        || (tested = Array.IndexOf(parameters, list.Name)) < 0 || tested == selectorRegister)
                    {
                        return false;
                    }
                }

                branches.Add((key, entry, IsTerminalCaseNonreturningLocalCall(entry), tested, nonempty));
            }

            branches.Sort((left, right) => TermOrder.Compare(right.Key, left.Key, exact: true));
            if (omitted is not null && tupleInput != 0)
            {
                return false;
            }

            var targets = branches.Select(branch =>
                (branch.Key, branch.Call, branch.DoesNotReturn, branch.Tested, branch.Nonempty, Label: Label())).ToArray();
            int nonTuple = omitted is null ? functionInfo : Label();
            int failure = Label();
            if (tupleInput >= 0)
            {
                EmitProjectionTest(IsTuple, tupleInput, nonTuple);
                owner.Op(TestArity, LabelTag, functionInfo);
                owner.Operand(XRegisterTag, tupleInput);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(tupleInput, 0, function.Arity);
                owner.EmitTuplePart(tupleInput, 1, tupleInput);
            }

            owner.EmitMembershipSelect(
                selectorRegister,
                failure,
                targets.Reverse().Select(target => ((Term)target.Key, target.Label))
            );
            int[] saved = operands.Select(operand => operand.Register)
                .OfType<int>().Where(register => register != selectorRegister).Distinct().Order().ToArray();
            int savedLive = saved.Length == 0 ? 0 : saved[^1] + 1;
            foreach (var (key, call, doesNotReturn, tested, nonempty, target) in targets)
            {
                Mark(target);
                if (tested >= 0)
                {
                    EmitProjectionTest(IsList, tested, failure);
                    if (nonempty)
                    {
                        owner.Op(ExactNotEqualTest, LabelTag, failure);
                        owner.EmitTypedRegister(tested, ProperListTypeBits);
                        owner.Operand(AtomTag, NilAtomIndex);
                    }
                }

                if (doesNotReturn)
                {
                    EmitEntryCallArguments(call);
                    EmitRegisterTailTarget(call.Call, call.Call.Arguments.Count);
                    continue;
                }

                EmitFrameAllocation(Math.Max(savedLive, EntryCallLiveCount(call, parameters)), saved.Length);
                for (int index = 0; index < saved.Length; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        saved[index],
                        YRegisterTag,
                        index
                    );
                }

                EmitEntryCall(call);
                if (saved.Length == 0 && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && owner.OnLoadFunction is null && call.Module is null && HasOrdinaryClosedTryTarget(call.Call)
                    && localFunctions[(call.Call.Function, call.Call.Arguments.Count)].Clauses is
                        [{ Guard: null, Body: Expr.Literal literal } callee]
                    && HasUnconditionalParameters(callee))
                {
                    // Preserve the call and its line even for a singleton
                    // return type. Only the final product becomes a literal.
                    Term[] values = operands.Select(item =>
                        item.Register == selectorRegister ? key : item.Constant ?? literal.Value).ToArray();
                    owner.EmitConstant(Term.Tuple(values), 0);
                    owner.EmitFrameReturn(0);
                    continue;
                }

                owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 0);
                foreach (var (register, constant) in operands)
                {
                    if (register == selectorRegister)
                    {
                        owner.LiteralOperand(key);
                    }
                    else if (register is int existing)
                    {
                        owner.Operand(YRegisterTag, Array.IndexOf(saved, existing));
                    }
                    else if (constant is not null)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                }

                owner.EmitFrameReturn(saved.Length);
            }

            if (omitted is not null)
            {
                Mark(nonTuple);
                owner.EmitAtomTest(0, omitted.Name, functionInfo);
                owner.instructions.WriteByte(Return);
            }

            Mark(failure);
            owner.EmitLine(new(location.File, decision.SourceLine == 0 ? location.Line : decision.SourceLine));
            owner.Op(CaseEnd, XRegisterTag, selectorRegister);

            return true;
        }

        private static string[]? ReadTerminalCaseParameters(IReadOnlyList<Pattern> patterns, out int tupleInput)
        {
            tupleInput = -1;
            var names = new List<string>();
            string? firstField = null;
            foreach (var pattern in patterns)
            {
                switch (pattern)
                {
                    case Pattern.Variable variable:
                        names.Add(variable.Name);
                        break;
                    case Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] } when tupleInput < 0:
                        tupleInput = names.Count;
                        firstField = first.Name;
                        names.Add(second.Name);
                        break;
                    default:
                        return null;
                }
            }

            if (firstField is not null)
            {
                names.Add(firstField);
            }

            return names.Count <= FirstReservedXRegister && !names.Contains(VariableScopeNames.Wildcard)
                && names.Distinct(StringComparer.Ordinal).Count() == names.Count ? names.ToArray() : null;
        }

        // Match a statically resolved, unconditional raising body. The caller
        // has no reachable constructor on that edge, so it needs no frame.
        private bool IsTerminalCaseNonreturningLocalCall(EntryCall entry) =>
            entry.Module is null
            && localFunctions.TryGetValue((entry.Call.Function, entry.Call.Arguments.Count), out var target)
            && !owner.IsDeclaredNative((entry.Call.Function, entry.Call.Arguments.Count))
            && target.Clauses is [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, DynamicRemote: false, Arguments.Count: 1,
                        Function: AutoImportNames.Error
                    } transfer
                }]
            && owner.ResolvesErlangBif(transfer);
    }
}
