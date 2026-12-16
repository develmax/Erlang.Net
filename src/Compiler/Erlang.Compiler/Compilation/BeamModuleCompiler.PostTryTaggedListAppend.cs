using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedListFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, var nil, Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable field] }], Tail: Expr.Variable tail }
                },
                { Guard: null, Patterns: [var skip, var empty, Pattern.Variable acc, Pattern.Variable unused], Body: Expr.Variable forwarded },
                var nested, var simple]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || !IsWildcard(skip)
                || !DistinctBindings(a, b) || a.Name != tail.Name || b.Name != field.Name || acc.Name != forwarded.Name
                || !DistinctBindings(acc) || unused.Name == acc.Name
                || ReadFoldArm(function, nested, true) is not { } first || ReadFoldArm(function, simple, false) is not { } second)
            {
                return false;
            }

            int nonempty = Label();
            int done = Label();
            int next = Label();
            owner.EmitAtomTest(0, key.Name, nonempty);
            owner.Op(IsNil, LabelTag, nonempty);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(5, 4);
            EmitResultWrapper(tag, XRegisterTag, 3);
            EmitRecordCons(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(nonempty);
            owner.EmitNonemptyList(1, done);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 5);
            EmitTupleShapeTest(
                XRegisterTag,
                4,
                2,
                failure
            );
            owner.EmitTuplePart(4, 0, 6);
            owner.EmitTuplePart(4, 1, 7);
            owner.EmitNonemptyList(7, next);
            owner.Op(GetHead, XRegisterTag, 7);
            owner.Operand(XRegisterTag, 8);
            owner.Op(IsList, LabelTag, next);
            owner.Operand(XRegisterTag, 8);
            first();
            Mark(next);
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 7);
            second();
            Mark(done);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action? ReadFoldArm(FunctionDefinition function, Clause clause, bool nested)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable selector, Pattern.List { Items: [var pair], Tail: Pattern.Variable rest },
                Pattern.Variable output, Pattern.Variable rejected], Guard: Expr.Call guard,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, var third] } convert,
                        Catches: [{ Guard: null, Patterns: [Pattern.Tuple exception], Body: Expr.Call recovery }]
                    } attempt
                }
                || MessageShape(pair) is not (Pattern.Tuple { Items: [Pattern.Variable key, var payload] }, var carrier)
                || exception.Items.Count != 3 || exception.Items.Any(p => !IsWildcard(p))
                || first.Name != selector.Name || second.Name != key.Name || !TryResolveOrdinaryCallTarget(convert, out var module)
                || attempt.Clauses is not [.., { Guard: null, Patterns: [Pattern.Variable value], Body: Expr.Call accepted }]
                || attempt.Clauses.Count != (nested ? 1 : 2))
            {
                return null;
            }

            Expr.Call? prepare = null;
            Pattern.Variable source;
            Pattern.Variable[] names = [selector, rest, output, rejected, key, value];
            if (nested && payload is AliasPattern alias && TryReadPatternAlias(alias, out var values, out var list)
                && list is Pattern.List { Items: [Pattern.Variable head], Tail: var ignored } && ignored is not null && IsWildcard(ignored)
                && IsListGuard(guard, head.Name) && third is Expr.Call { Arguments: [Expr.Variable input] } call
                && input.Name == values.Name && TryResolveOrdinaryCallTarget(call, out _))
            {
                source = values;
                names = [.. names, head];
                prepare = call;
            }
            else if (!nested && payload is Pattern.Variable direct && IsListGuard(guard, direct.Name)
                && third is Expr.Variable argument && argument.Name == direct.Name)
            {
                source = direct;
            }
            else
            {
                return null;
            }

            if (!DistinctBindings([.. names, source, .. carrier is null ? Array.Empty<Pattern.Variable>() : new[] { carrier }])
                || !IsFoldCall(accepted) || !IsFoldCall(recovery)
                || accepted.Arguments[2] is not Expr.List { Items: [Expr.Variable inserted], Tail: Expr.Variable acc }
                || inserted.Name != value.Name || acc.Name != output.Name || !IsName(accepted.Arguments[3], rejected)
                || !IsName(recovery.Arguments[2], output)
                || recovery.Arguments[3] is not Expr.List { Items: [var bad], Tail: Expr.Variable errors } || errors.Name != rejected.Name
                || !(bad is Expr.Tuple { Items: [var k, var v] } && IsName(k, key) && IsName(v, source)
                    || carrier is not null && IsName(bad, carrier)))
            {
                return null;
            }

            Atom? sentinel = null;
            if (!nested)
            {
                if (attempt.Clauses[0] is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }], Body: Expr.Call skip }
                    || !IsFoldCall(skip) || !IsName(skip.Arguments[2], output) || !IsName(skip.Arguments[3], rejected))
                {
                    return null;
                }

                sentinel = atom;
            }

            return () =>
            {
                int handler = Label();
                int extra = prepare is null ? 0 : 1;
                int token = 5 + extra;
                EmitFrameAllocation(8, token + 1);
                if (prepare is not null)
                {
                    SaveOutgoingX(6, 0);
                }

                SaveOutgoingX(4, extra);
                SaveOutgoingX(5, extra + 1);
                SaveOutgoingX(3, extra + 2);
                SaveOutgoingX(2, extra + 3);
                SaveOutgoingX(0, extra + 4);
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, handler);
                var at = location;
                if (prepare is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        7,
                        XRegisterTag,
                        0
                    );
                    at = EmitBranchCall(prepare, at);
                    ReloadOutgoingY(0, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    EmitFrameInitialization(0, 1);
                    ReloadOutgoingY(token - 1, 0);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        7,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        6,
                        XRegisterTag,
                        1
                    );
                }

                EmitBranchCall(convert, at);
                owner.Op(TryEnd, YRegisterTag, token);
                if (sentinel is not null)
                {
                    int insert = Label();
                    int type = module is null ? ReadLocalAtomComparisonResultType((convert.Function, 3)) : 0;
                    owner.EmitAtomTest(
                        0,
                        sentinel.Name,
                        insert,
                        type
                    );
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 3);
                    ReloadOutgoingY(3, 2);
                    Continue();
                    Mark(insert);
                }

                EmitOwnedRecordHeap(2, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, extra + 3);
                owner.Operand(XRegisterTag, 2);
                ReloadOutgoingY(extra + 1, 1);
                ReloadOutgoingY(extra + 2, 3);
                Continue();
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, token);
                EmitOwnedRecordHeap(2, 0);
                owner.Op(PutList, YRegisterTag, extra);
                owner.Operand(YRegisterTag, extra + 2);
                owner.Operand(XRegisterTag, 3);
                ReloadOutgoingY(extra + 1, 1);
                ReloadOutgoingY(extra + 3, 2);
                Continue();

                void Continue()
                {
                    ReloadOutgoingY(token - 1, 0);
                    EmitTailLocal(owner.LocalCallTarget(function.Name, 4, entries[(function.Name, 4)]), 4, token + 1);
                }
            };

            bool IsFoldCall(Expr.Call candidate) =>
                candidate is { DynamicRemote: false, Module: null, Arguments.Count: 4 } && candidate.Function == function.Name
                && IsName(candidate.Arguments[0], selector) && IsName(candidate.Arguments[1], rest);

            static bool IsName(Expr expression, Pattern.Variable variable) =>
                expression is Expr.Variable input && variable.Name == input.Name;
        }

        private bool TryEmitPostTryTaggedListAppend(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable retained], Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [var initial] } producer,
                        Clauses:
                            [
                            { Guard: null, Patterns: [Pattern.Literal rejected], Body: Expr.Variable fallback },
                            {
                                Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match
                                    {
                                        Pattern: Pattern.Tuple scannerResult,
                                        Value: Expr.Call { Arguments: [Expr.Variable scanned] } scanner
                                    } scan,
                                            Expr.Match
                                    {
                                        Pattern: Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom parserTag }, Pattern.Variable parsed]
                                        },
                                        Value: Expr.Call
                                        {
                                            Arguments: [Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append, Left: Expr.Variable tokens,
                                                Right: Expr.List
                                                {
                                                    Items: [Expr.Tuple
                                                    {
                                                        Items: [Expr.Literal { Value: Atom annotationTag },
                                                                        Expr.Call { Arguments: [var seed] } annotation]
                                                    }],
                                                    Tail: null
                                                }
                                            } attach]
                                        } parser
                                    } parse,
                                            Expr.If
                                    {
                                        Clauses:
                                                [
                                                {
                                                    Guard: Expr.Call listGuard, Body: Expr.Binary
                                                    {
                                                        Operator: ErlangOperators.Append, Left: Expr.Variable listPrefix,
                                                        Right: Expr.Variable listValue
                                                    } appendList
                                                },
                                                {
                                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                                    Body: Expr.Binary
                                                    {
                                                        Operator: ErlangOperators.Append, Left: Expr.Variable singletonPrefix,
                                                        Right: Expr.List { Items: [Expr.Variable singletonValue], Tail: null }
                                                    } appendSingleton
                                                }
                                                ]
                                    }
                                        ]
                                }
                            }
                            ],
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [var errorClass, var reason, var stack]
                                }], Body: Expr.Variable recovered
                            }],
                        After: null
                    }
                }
                ]
                || scannerResult.Items is not [Pattern.Literal { Value: Atom scannerTag }, Pattern.Variable scannedTokens, ..]
                || !DistinctBindings(
                    retained,
                    input,
                    scannedTokens,
                    parsed
                )
                || !IsIgnored(errorClass) || !IsIgnored(reason) || !IsIgnored(stack)
                || fallback.Name != retained.Name || recovered.Name != retained.Name
                || scanned.Name != input.Name || tokens.Name != scannedTokens.Name
                || listValue.Name != parsed.Name || singletonValue.Name != parsed.Name
                || listPrefix.Name != retained.Name || singletonPrefix.Name != retained.Name
                || ReadForwardGuard(listGuard, [parsed.Name]) is not ForwardGuard.Test { Opcode: IsList } checkList
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term initialValue)
                || !AttributeLiteral.TryNormalizeConstant(seed, out Term seedValue)
                || !TryResolveOrdinaryCallTarget(producer, out string? producerModule)
                || !TryResolveOrdinaryCallTarget(scanner, out string? scannerModule)
                || !TryResolveOrdinaryCallTarget(annotation, out string? annotationModule)
                || !TryResolveOrdinaryCallTarget(parser, out string? parserModule))
            {
                return false;
            }

            var bindings = new HashSet<string>(StringComparer.Ordinal)
            {
                retained.Name, input.Name, scannedTokens.Name, parsed.Name
            };
            if (scannerResult.Items.Skip(2).Any(field => !IsIgnored(field)
                && (field is not Pattern.Variable unused || !bindings.Add(unused.Name))))
            {
                return false;
            }

            const int saved = 0;
            const int handler = 1;
            const int frame = 2;
            int process = Label();
            int singleton = Label();
            int caught = Label();
            int badParse = Label();
            int badScan = Label();
            int append = owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2);

            EmitFrameAllocation(1, frame);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                saved
            );
            owner.Op(TryEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, caught);
            owner.EmitConstant(initialValue, 0);
            var previous = location;
            EmitCall(producer, producerModule);
            owner.Op(TryEnd, YRegisterTag, handler);
            owner.Op(ExactEqualTest, LabelTag, process);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(rejected.Value);
            ReturnRetained();

            Mark(process);
            EmitCall(scanner, scannerModule);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                handler
            );
            EmitDetailRecordTest(
                0,
                scannerResult.Items.Count,
                scannerTag,
                badScan
            );
            owner.EmitConstant(seedValue, 0);
            EmitCall(annotation, annotationModule);
            EmitHeap(3 + ConsHeapWords);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(annotationTag);
            owner.Operand(XRegisterTag, 0);
            EmitSingleton(1);
            owner.EmitTuplePart(
                handler,
                1,
                0,
                YRegisterTag
            );
            owner.EmitSlotKills([handler]);
            owner.EmitArithmeticLine(attach.SourceLine, ref previous);
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, append);
            EmitCall(parser, parserModule);
            EmitDetailRecordTest(
                0,
                2,
                parserTag,
                badParse
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitForwardGuard(checkList, singleton);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            AppendTail(appendList, previous);

            Mark(singleton);
            EmitHeap(ConsHeapWords);
            EmitSingleton(1);
            AppendTail(appendSingleton, previous);

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, handler);
            ReturnRetained();
            EmitFailure(badParse, parse, parser);
            EmitFailure(badScan, scan, scanner);

            return true;

            static bool IsIgnored(Pattern pattern) => pattern is Erlang.Pattern.Any
                or Pattern.Variable { Name: VariableScopeNames.Wildcard };

            void EmitCall(Expr.Call call, string? module)
            {
                owner.EmitCallLine(call, previous);
                Call(module, call.Function, 1);
                previous = CallLocation(call, previous);
            }

            void EmitHeap(int words)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                owner.Operand(BeamWire.UnsignedTag, 1);
            }

            void EmitSingleton(int result)
            {
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, result);
            }

            void ReturnRetained()
            {
                owner.MoveToX0(YRegisterTag, saved);
                owner.EmitFrameReturn(frame);
            }

            void AppendTail(Expr.Binary expression, BeamSourceLocation before)
            {
                owner.MoveToX0(YRegisterTag, saved);
                owner.EmitArithmeticLine(expression.SourceLine, ref before);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, append);
                owner.Operand(BeamWire.UnsignedTag, frame);
            }

            void EmitFailure(int label, Expr.Match match, Expr.Call call)
            {
                Mark(label);
                var callSite = CallLocation(call, location);
                var at = match.SourceLine > 0
                    ? new BeamSourceLocation(match.PreprocessorFile ?? callSite.File, match.SourceLine)
                    : callSite;
                owner.EmitLine(at);
                owner.Op(BadMatch, XRegisterTag, 0);
            }
        }
    }
}
