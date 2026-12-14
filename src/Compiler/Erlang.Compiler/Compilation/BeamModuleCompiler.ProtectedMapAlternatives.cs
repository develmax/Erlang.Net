using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Dictionary<string, Atom>? ReadProjectedMapColumns(MapPattern pattern, int width)
        {
            if (pattern.Fields.Count != width)
            {
                return null;
            }

            var keys = new HashSet<Atom>();
            var columns = new Dictionary<string, Atom>(StringComparer.Ordinal);
            foreach (var field in pattern.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom name } || !keys.Add(name)
                    || field.Value is not Erlang.Pattern.Variable binding || !columns.TryAdd(binding.Name, name))
                {
                    return null;
                }
            }

            return columns;
        }

        // A nested literal tag is a common discriminator. Do not read
        // branch-only keys before the failure edge for the preceding row.
        private static (Atom Key, Atom Tag, Dictionary<string, Atom> Fields)? ReadDiscriminatedMap(MapPattern input, int count)
        {
            var other = new Dictionary<string, Atom>(StringComparer.Ordinal);
            Atom? key = null;
            Atom? tag = null;
            var keys = new HashSet<Atom>();
            foreach (var field in input.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom address } || !keys.Add(address))
                {
                    return null;
                }

                if (key is null && field.Value is Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom test }, var ignored]
                    } && IsEffectWildcard(ignored))
                {
                    key = address;
                    tag = test;
                }
                else if (field.Value is not Erlang.Pattern.Variable binding || IsWildcard(binding)
                    || !other.TryAdd(binding.Name, address))
                {
                    return null;
                }
            }

            return key is not null && tag is not null && other.Count == count ? (key, tag, other) : null;
        }

        // Build a literal paired with a dynamic list. Source operands are
        // already evaluated. X0, when present, must be the last operand.
        private void EmitLiteralListProduct(Term literal, int live, params (int Tag, int Register)[] values)
        {
            EmitOwnedRecordHeap(3 + values.Length * ConsHeapWords, live);
            for (int i = values.Length - 1; i >= 0; i--)
            {
                var item = values[i];
                EmitFormatCons(
                    item.Tag,
                    item.Register,
                    i == values.Length - 1 ? null : XRegisterTag,
                    0,
                    0
                );
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(literal);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitProtectedMapAlternatives(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [MapPattern first],
                    Body: Expr.Tuple { Items: [var prefix, Expr.List { Tail: null, Items: [Expr.Variable field] }] }
                },
                {
                    Guard: null, Patterns: [MapPattern second],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call validate,
                        Clauses: [
                            {
                                Guard: null, Patterns: [var ignored],
                                Body: Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                            }
                        ],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var error, var stack] }],
                                Body: Expr.Tuple
                                {
                                    Items: [var reason, Expr.List
                                    {
                                        Tail: null, Items: [
                                    Expr.Variable a, Expr.Variable b
                                ]
                                    }]
                                }
                            }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original],
                    Body: Expr.Call { Arguments: [Expr.Variable used] } tail
                }
            ]
                || ReadDiscriminatedMap(first, 1) is not { } primary
                || ReadDiscriminatedMap(second, 2) is not { } secondary
                || !primary.Key.Equals(secondary.Key) || !primary.Tag.Equals(secondary.Tag)
                || !primary.Fields.TryGetValue(field.Name, out var payload)
                || !IsDirectStateBif(guard, AutoImportNames.IsMap, field.Name)
                || !secondary.Fields.TryGetValue(left.Name, out var firstKey)
                || !secondary.Fields.TryGetValue(right.Name, out var secondKey) || left.Name == right.Name
                || a.Name != left.Name || b.Name != right.Name || !IsEffectWildcard(ignored)
                || !IsEffectWildcard(kind) || !IsEffectWildcard(error) || !IsEffectWildcard(stack)
                || validate.Arguments is not [Expr.Variable arg0, Expr.Variable arg1]
                || arg0.Name != left.Name || arg1.Name != right.Name || !BindActionCall(ref validate)
                || IsWildcard(original) || used.Name != original.Name || !BindActionCall(ref tail)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term success)
                || !AttributeLiteral.TryNormalizeConstant(reason, out Term failure))
            {
                return false;
            }

            int alternate = Label();
            int handler = Label();
            int fallback = Label();
            EmitMapTypeTest(0, fallback);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                fallback,
                (primary.Key, XRegisterTag, 1)
            );
            EmitDetailRecordTest(
                1,
                2,
                primary.Tag,
                fallback
            );
            EmitKnownMapFields(
                XRegisterTag,
                0,
                alternate,
                (payload, XRegisterTag, 1)
            );
            EmitMapTypeTest(1, alternate);
            EmitLiteralListProduct(success, 2, (XRegisterTag, 1));
            owner.instructions.WriteByte(Return);
            Mark(alternate);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                fallback,
                (firstKey, XRegisterTag, 2),
                (secondKey, XRegisterTag, 1)
            );
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(validate, location);
            owner.Op(TryEnd, YRegisterTag, 2);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (YRegisterTag, 0));
            owner.EmitFrameReturn(3);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            EmitLiteralListProduct(
                failure,
                0,
                (YRegisterTag, 1),
                (YRegisterTag, 0)
            );
            owner.EmitFrameReturn(3);
            Mark(fallback);
            EmitRegisterTailTarget(tail, 1);

            return true;
        }
    }
}
