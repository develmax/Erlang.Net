using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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
