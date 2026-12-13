using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SuffixListQuery(
            Erlang.Pattern.Variable Binding,
            Expr.Call Convert,
            Expr.Binary Append,
            Term? Suffix,
            int Width,
            Expr.Call Join,
            Expr.Call Query,
            Term? Options,
            Expr.Case Decision
        );

        private SuffixListQuery? ReadSuffixListQuery(FunctionDefinition function, Erlang.Pattern.Variable[] args)
        {
            if (function.Clauses[0].Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.List
                            {
                                Tail: null, Items: [_, .., Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Call convert, Right: var suffix
                                } append] fields
                            }]
                        } join
                    },
                    Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable source, ..] } query } decision]
                }
                || !DistinctBindings([.. args, binding]) || binding.Name != source.Name
                || new[] { join, convert, query }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            int width = fields.Count - 1;
            if (width >= args.Length || !MatchesVariables(fields.Take(width).ToArray(), args[..width])
                || !MatchesVariables(convert.Arguments, args[width]))
            {
                return null;
            }

            Term? tail = null;
            Term? options = null;
            if (!(suffix is Expr.Variable variable && width + 1 < args.Length && variable.Name == args[width + 1].Name)
                && !AttributeLiteral.TryNormalizeConstant(suffix, out tail))
            {
                return null;
            }
            if (query.Arguments.Count != 1
                && (query.Arguments.Count != 2 || !AttributeLiteral.TryNormalizeConstant(query.Arguments[1], out options)))
            {
                return null;
            }

            return new(
                binding,
                convert,
                append,
                tail,
                width,
                join,
                query,
                options,
                decision
            );
        }

        private BeamSourceLocation EmitSuffixListQuery(SuffixListQuery plan, int frame, int[] slots)
        {
            owner.MoveToX0(XRegisterTag, plan.Width);
            var at = EmitBranchCall(plan.Convert, location);
            if (plan.Suffix is { } constant)
            {
                owner.EmitConstant(constant, 1);
            }
            else
            {
                int suffix = slots[plan.Width + 1];
                ReloadOutgoingY(suffix, 1);
                owner.EmitSlotKills([suffix]);
            }
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap((plan.Width + 1) * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = plan.Width - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slots[i]), 0, 0);
            }
            owner.EmitSlotKills([slots[0]]);
            at = EmitBranchCall(plan.Join, at);
            if (plan.Options is { } options)
            {
                SaveOutgoingX(0, frame - 1);
                owner.EmitConstant(options, 1);
            }

            return EmitBranchCall(plan.Query, at);
        }

        private bool TryEmitSuffixListQuery(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Guard: null, Patterns: var parameters }]
                || function.Arity is not (2 or 5) || !IndependentVariables(parameters))
            {
                return false;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (ReadSuffixListQuery(function, args) is not { } plan)
            {
                return false;
            }
            if (args.Length == 5)
            {
                return TryEmitSuffixListUpdate(plan, args);
            }

            if (plan is not { Options: null, Width: 1, Suffix: not null }
                || plan.Decision.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.List
                        {
                            Tail: null, Items: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable key, Erlang.Pattern.Variable items]
                            }]
                        }]
                    }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var isAtom, Right: var isList },
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Member,
                            DynamicRemote: false, Arguments: [Expr.Variable selected, var set]
                        } member, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call use
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: var unknown
                        }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal b, Erlang.Pattern.List
                        {
                            Tail: null,
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable bad, Erlang.Pattern.Variable values] }]
                        }]
                    }],
                    Guard: var listGuard, Body: var denied
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal c, Erlang.Pattern.List
                        {
                            Tail: null,
                            Items: [Erlang.Pattern.Variable single]
                        }]
                    }], Guard: var singleGuard,
                    Body: Expr.Call { Arguments: [Expr.Literal defaultKey, Expr.Variable others] } fallback
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal d, Erlang.Pattern.Variable raw] }],
                    Body: var invalid
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Variable original }]
                || !tag.Equals(b.Value) || !tag.Equals(c.Value) || !tag.Equals(d.Value)
                || !Fresh(key, items) || !Fresh(bad, values) || !Fresh(single) || !Fresh(raw) || !Fresh(input)
                || !IsUnaryBif(isAtom, AutoImportNames.IsAtom, key) || !IsUnaryBif(isList, AutoImportNames.IsList, items)
                || !IsUnaryBif(listGuard, AutoImportNames.IsList, values) || !IsUnaryBif(singleGuard, AutoImportNames.IsList, single)
                || selected.Name != key.Name || !AttributeLiteral.TryNormalizeConstant(set, out var choices)
                || !MatchesVariables(use.Arguments, key, items) || others.Name != single.Name || input.Name != original.Name
                || !TryResolveOrdinaryCallTarget(use, out _) || !TryResolveOrdinaryCallTarget(fallback, out _)
                || ReadNestedTagResult(unknown, key) is not { } missing || ReadNestedTagResult(denied, bad) is not { } wrong
                || ReadNestedTagResult(invalid, raw) is not { } malformed)
            {
                return false;
            }

            int absent = Label();
            int wrongType = Label();
            int plain = Label();
            int reject = Label();
            int other = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var at = EmitSuffixListQuery(plan, 2, [1]);
            owner.EmitCatchTagTest(0, tag.Name, other);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitTupleCheck(1, 2, plain);
            owner.EmitNilTest(XRegisterTag, 2, reject);
            SaveRequestField(1, 0, 1);
            SaveRequestField(1, 1, 0);
            owner.Op(IsAtom, LabelTag, wrongType);
            owner.Operand(YRegisterTag, 1);
            owner.Op(IsList, LabelTag, plain);
            owner.Operand(YRegisterTag, 0);
            owner.EmitConstant(choices, 1);
            ReloadOutgoingY(1, 0);
            var next = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(use, 2, next);
            Mark(absent);
            EmitSaved(missing);
            Mark(wrongType);
            owner.Op(IsList, LabelTag, plain);
            owner.Operand(YRegisterTag, 0);
            EmitSaved(wrong);
            Mark(plain);
            owner.EmitNilTest(XRegisterTag, 2, reject);
            owner.Op(IsList, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(defaultKey.Value, 0);
            EmitBranchTail(fallback, 2, at);
            Mark(reject);
            EmitNestedTagResult(malformed, 0, 2);
            Mark(other);
            owner.EmitFrameReturn(2);

            return true;

            bool Fresh(params Erlang.Pattern.Variable[] added) => DistinctBindings([.. args, plan.Binding, .. added]);

            void EmitSaved((Atom Outer, Atom Inner) tags)
            {
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tags.Inner);
                owner.Operand(YRegisterTag, 1);
                EmitLookupTag(tags.Outer, 0);
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitSuffixListUpdate(SuffixListQuery plan, Erlang.Pattern.Variable[] args)
        {
            if (plan is not { Width: 2, Options: not null, Suffix: null }
                || plan.Decision.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom pass },
                        Erlang.Pattern.Variable resource]
                    }], Body: Expr.Case
                    {
                        Value: Expr.Call update, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }],
                            Body: Expr.Sequence { Items: [Expr.Call release, Expr.Literal done] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom denied },
                                Erlang.Pattern.Variable detail]
                            }], Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable cause, Value: Expr.Call
                                    {
                                        Arguments: [
                                        Expr.Literal text, Expr.List
                                        {
                                            Tail: null, Items: [Expr.Variable a, Expr.Variable b,
                                            Expr.Call { Function: AutoImportNames.ByteSize } size, Expr.Variable reason]
                                        }]
                                    } explain
                                },
                                    Expr.Call cleanup, Expr.Call
                                {
                                    Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                                    {
                                        Items: [
                                        Expr.Literal { Value: Atom error }, Expr.Variable output]
                                    }]
                                } fail]
                            }
                        }]
                    } inner
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom rejected },
                        Erlang.Pattern.Variable payload]
                    }], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable message, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal header,
                                Expr.List { Tail: null, Items: var fields }]
                            } format
                        },
                            Expr.Call
                        {
                            Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom tag }, Expr.Variable result]
                            }]
                        } raise]
                    }
                }]
                || !DistinctBindings([.. args, plan.Binding, resource, detail, cause])
                || !DistinctBindings([.. args, plan.Binding, payload, message]) || CompareAtoms(pass, rejected) <= 0
                || !MatchesVariables(update.Arguments, resource, args[4]) || !MatchesVariables(release.Arguments, resource)
                || !MatchesVariables(cleanup.Arguments, resource) || reason.Name != detail.Name || cause.Name != output.Name
                || !MatchesVariables(fields, plan.Binding, payload) || message.Name != result.Name
                || a.Name != args[1].Name || b.Name != args[2].Name || !MatchesVariables(size.Arguments, args[4])
                || !owner.ResolvesErlangBif(size) || !owner.ResolvesErlangBif(fail) || !owner.ResolvesErlangBif(raise)
                || ReadStackFreeThrow(fail) is not null || ReadStackFreeThrow(raise) is not null
                || new[] { update, release, explain, cleanup, format }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int success = Label();
            int simple = Label();
            int fallback = Label();
            int unknown = Label();
            int invalid = Label();
            EmitBranchFrame(args.Length, 0);
            var at = EmitSuffixListQuery(plan, args.Length, [4, 3, 2, 1, 0]);
            EmitTupleArityGuard(0, 2, invalid);
            EmitRegisterCaseTagSelection([(rejected, fallback), (pass, success)], invalid, savedPayload: 1);
            Mark(success);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([4]);
            ReloadOutgoingY(1, 0);
            var written = EmitBranchCall(update, at);
            EmitCheckedPairSelector(denied, simple, unknown);
            owner.EmitCallLine(size, written);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.ByteSize, 1));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(4 * ConsHeapWords, 2);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 1);
            owner.EmitSlotKills([2, 3]);
            EmitRangeTrim(1, 4);
            owner.EmitConstant(text.Value, 0);
            var description = EmitBranchCall(explain, CallLocation(size, written));
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 1);
            var closed = EmitBranchCall(cleanup, description);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(error);
            owner.Operand(YRegisterTag, 0);
            EmitBranchTail(fail, 1, closed);
            Mark(simple);
            owner.EmitAtomTest(0, ok.Name, unknown);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(5, 0);
            EmitBranchCall(release, written);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn();
            Mark(fallback);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 4), 0, 1);
            EmitRangeTrim(5, 0);
            owner.EmitConstant(header.Value, 0);
            var formatted = EmitBranchCall(format, at);
            EmitOwnedRecordHeap(3, 1);
            EmitLookupTag(tag, 0);
            EmitBranchTail(raise, 0, formatted);
            Mark(unknown);
            EmitCaseEnd(CaseSourceLocation(inner));
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Decision));

            return true;
        }
    }
}
