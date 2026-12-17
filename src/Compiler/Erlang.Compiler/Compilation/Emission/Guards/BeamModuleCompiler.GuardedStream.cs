using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record AnnotatedVector(
            Expr.Call Call,
            Term[] Arguments,
            Term[] Prefix,
            (Term Key, string Variable)[] Fields
        )
        {
            internal int Words => Prefix.Length * ConsHeapWords + Fields.Length * (3 + ConsHeapWords);
        }

        private AnnotatedVector? ReadAnnotatedVector(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [var a, var b, var c, Expr.List
                    {
                        Items.Count: > 0, Tail: Expr.List { Items.Count: > 0, Tail: null } pairs
                    } list]
                } call
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryFoldSourceConstant(a, out var first)
                || !TryFoldSourceConstant(b, out var second) || !TryFoldSourceConstant(c, out var third))
            {
                return null;
            }
            var prefix = new List<Term>();
            foreach (var element in list.Items)
            {
                if (!TryFoldSourceConstant(element, out var value))
                {
                    return null;
                }
                prefix.Add(value);
            }
            var fields = new List<(Term, string)>();
            foreach (var pair in pairs.Items)
            {
                if (pair is not Expr.Tuple { Items: [Expr.Literal key, Expr.Variable variable] })
                {
                    return null;
                }
                fields.Add((key.Value, variable.Name));
            }

            return new(
                call,
                [first, second, third],
                prefix.ToArray(),
                fields.ToArray()
            );
        }

        private BeamSourceLocation EmitAnnotatedVector(
            AnnotatedVector vector,
            Func<string, (int Tag, int Register)> read,
            BeamSourceLocation previous,
            int trim = 0
        )
        {
            int? tail = null;
            for (int i = vector.Fields.Length - 1; i >= 0; --i)
            {
                int temp = tail.HasValue ? 1 : 0;
                var (key, name) = vector.Fields[i];
                var (tag, slot) = read(name);
                owner.EmitTupleHeader(XRegisterTag, 2, temp);
                owner.LiteralOperand(key);
                owner.Operand(tag, slot);
                EmitBranchCons(() => owner.Operand(XRegisterTag, temp), tail, 0);
                tail = 0;
            }
            for (int i = vector.Prefix.Length - 1; i >= 0; --i)
            {
                EmitBranchCons(() => owner.LiteralOperand(vector.Prefix[i]), 0, i == 0 ? 3 : 0);
            }
            owner.EmitConstant(vector.Arguments[1], 1);
            owner.EmitConstant(vector.Arguments[2], 2);
            if (trim > 0)
            {
                EmitRangeTrim(trim, 3);
            }
            owner.EmitConstant(vector.Arguments[0], 0);

            return EmitBranchCall(vector.Call, previous);
        }

        private sealed record GuardedStreamPlan(
            int Width,
            AnnotatedVector Begin,
            Expr.Call Start,
            Term Seed,
            Atom Success,
            Expr.Call Continue,
            AnnotatedVector Direct,
            Expr.Call Transform,
            Action[] Fields,
            AnnotatedVector Finish,
            Expr.Call Consume
        );

        private GuardedStreamPlan? ReadGuardedStream(FunctionDefinition function)
        {
            int width = function.Arity;
            if (width < 4 || width + 1 >= FirstReservedXRegister || owner.IsDeclaredNative((function.Name, width))
                || function.Clauses is not [
                {
                    Patterns: [.., Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable state] }],
                    Guard: Expr.Call
                    {
                        Function: AutoImportNames.IsFunction,
                        Arguments: [Expr.Variable subject, Expr.Literal { Value: Integer arity }]
                    } guard,
                    Body: Expr.Sequence
                    {
                        Items: [var first, Expr.Case
                        {
                            Value: Expr.Call start, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }], Body: Expr.Call next },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable failed], Body: Expr.Variable rejected }]
                        }]
                    }
                } guarded,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [var second, Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable packet, Value: Expr.List { Items: [Expr.Call convert, ..], Tail: null } payload
                        },
                        var final, Expr.Call consume]
                    }
                } fallback]
                || !arity.Value.IsOne || subject.Name != callback.Name || !owner.ResolvesErlangBif(guard)
                || guarded.Patterns.SkipLast(1).Any(p => p is not Erlang.Pattern.Variable)
                || fallback.Patterns.Any(p => p is not Erlang.Pattern.Variable) || start.Arguments.Count != width
                || failed.Name != rejected.Name || !TryFoldSourceConstant(start.Arguments[^1], out var seed)
                || new[] { start, next, convert, consume }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadAnnotatedVector(first) is not { Fields.Length: 1 } begin
                || ReadAnnotatedVector(second) is not { Fields.Length: 1 } direct
                || ReadAnnotatedVector(final) is not { Fields.Length: 1 } finish)
            {
                return null;
            }
            var inputs = guarded.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var args = fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, callback, state, failed]) || !DistinctBindings([.. args, packet])
                || !MatchesVariables(start.Arguments.Take(width - 1).ToArray(), inputs)
                || !MatchesVariables(
                    next.Arguments,
                    inputs[0],
                    inputs[1],
                    callback,
                    state
                )
                || !MatchesVariables(convert.Arguments, args[2]) || !MatchesVariables(
                    consume.Arguments,
                    args[0],
                    args[1],
                    packet
                )
                || begin.Fields[0].Variable != state.Name || direct.Fields[0].Variable != args[^1].Name
                || finish.Fields[0].Variable != packet.Name)
            {
                return null;
            }

            var fields = new List<Action>();
            foreach (var item in payload.Items.Skip(1))
            {
                int index = item is Expr.Variable variable ? Array.FindIndex(args, arg => arg.Name == variable.Name) : -1;
                if (index >= 3)
                {
                    fields.Add(() => owner.Operand(YRegisterTag, width - 1 - index));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    fields.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return null;
                }
            }

            return fields.Count == 0 ? null : new(
                width,
                begin,
                start,
                seed,
                success,
                next,
                direct,
                convert,
                fields.ToArray(),
                finish,
                consume
            );
        }

        private bool TryEmitGuardedStream(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadGuardedStream(function) is not { } plan)
            {
                return false;
            }
            int n = plan.Width;
            int stop = Label();
            int direct = Label();
            owner.EmitTupleCheck(n - 1, 2, direct);
            owner.EmitTuplePart(n - 1, 0, n);
            owner.Op(IsFunctionWithArity, LabelTag, direct);
            owner.Operand(XRegisterTag, n);
            owner.LiteralOperand(Term.I(1));
            EmitFrameAllocation(n + 1, n + 1, plan.Begin.Words);
            SaveOutgoingX(n, 1);
            for (int i = n - 2; i >= 0; --i)
            {
                SaveOutgoingX(i, n - i);
            }
            EmitSavedTupleField(
                XRegisterTag,
                n - 1,
                1,
                0
            );
            var at = EmitAnnotatedVector(plan.Begin, _ => (YRegisterTag, 0), location);
            for (int i = n - 2; i >= 1; --i)
            {
                ReloadOutgoingY(n - i, i);
            }
            owner.EmitConstant(plan.Seed, n - 1);
            owner.EmitSlotKills(Enumerable.Range(2, n - 3).ToArray());
            ReloadOutgoingY(n, 0);
            at = EmitBranchCall(plan.Start, at);
            owner.EmitAtomTest(0, plan.Success.Name, stop);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(n - 1, 1);
            ReloadOutgoingY(n, 0);
            EmitRetiredBranch(plan.Continue, n + 1, at);
            Mark(stop);
            owner.EmitFrameReturn(n + 1);

            Mark(direct);
            EmitFrameAllocation(n, n, plan.Direct.Words);
            for (int i = n - 1; i >= 0; --i)
            {
                SaveOutgoingX(i, n - i - 1);
            }
            at = EmitAnnotatedVector(plan.Direct, _ => (XRegisterTag, n - 1), location);
            int saved = n - 3;
            ReloadOutgoingY(saved, 0);
            owner.EmitSlotKills([saved]);
            at = EmitBranchCall(plan.Transform, at);
            EmitOwnedRecordHeap(plan.Finish.Words + (plan.Fields.Length + 1) * ConsHeapWords, 1);
            int? tail = null;
            for (int i = plan.Fields.Length - 1; i >= 0; --i)
            {
                EmitBranchCons(plan.Fields[i], tail, 1);
                tail = 1;
            }
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, saved);
            at = EmitAnnotatedVector(
                plan.Finish,
                _ => (YRegisterTag, saved),
                at,
                saved
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitRetiredBranch(plan.Consume, 3, at);

            return true;
        }

        private bool TryEmitGuardedStreamLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.IsDeclaredNative((function.Name, 4))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable callback,
                        Erlang.Pattern.Variable state], Body: Expr.Case
                        {
                            Value: Expr.Apply
                            {
                                Function: Expr.Variable target, Arguments: [Expr.Variable input]
                            } apply,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: Expr.Literal result },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom item }, Erlang.Pattern.Variable data, Erlang.Pattern.Variable update]
                                }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call consume, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Call next },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable failed], Body: Expr.Variable returned }]
                                }
                            }]
                        } choice
                }]
                || !DistinctBindings(
                    a,
                    b,
                    callback,
                    state,
                    data,
                    update,
                    failed
                ) || target.Name != callback.Name || input.Name != state.Name
                || !MatchesVariables(
                    consume.Arguments,
                    a,
                    b,
                    data
                ) || !MatchesVariables(
                    next.Arguments,
                    a,
                    b,
                    callback,
                    update
                )
                || failed.Name != returned.Name || !TryResolveOrdinaryCallTarget(consume, out _) || !TryResolveOrdinaryCallTarget(next, out _))
            {
                return false;
            }
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                4,
                (caller, site) =>
            {
                if (caller.Name == function.Name && caller.Arity == 4)
                {
                    return ReferenceEquals(next, site);
                }
                if (ReadGuardedStream(caller) is not { } plan || !ReferenceEquals(site, plan.Continue))
                {
                    return false;
                }
                seeded = true;

                return true;
            }
            ) || !seeded)
            {
                return false;
            }
            int exit = Label();
            int scalar = Label();
            int bad = Label();
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, bad);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.LiteralOperand(item);
            owner.EmitTuplePart(0, 1, 2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                0
            );
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(consume, at);
            owner.EmitAtomTest(0, ok.Name, exit);
            for (int i = 0; i < 4; ++i)
            {
                ReloadOutgoingY(i, 3 - i);
            }
            EmitRetiredBranch(next, 4, at);
            Mark(exit);
            owner.EmitFrameReturn(4);
            Mark(scalar);
            owner.EmitAtomTest(0, stop.Name, bad);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(4);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }
    }
}
