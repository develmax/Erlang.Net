using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using S = DirectOtpServiceNames;
using K = DirectOtpCompilerNames;
using A = DirectOtpAssemblerNames;
using B = DirectOtpSegmentNames;
using C = DirectOtpControlNames;
using R = DirectOtpServerNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Record expansion hoists the record check into the function head.
    // The remaining generated guard compares a one-based tuple field
    // with a variable. Failed guard lookup must skip the clause.
    private string AssemblerRecordGuard(object[] row)
    {
        if (row is not [T.Operator, P.Link position, A.GeneratedAnd, object[] check, object[] test]
            || P.Each(position).ToArray() is not [object[] marker, _] || marker is not [C.Generated, C.True]
            || check is not [T.Operator, _, R.OrElse, object[] first, object[] last]
            || first is not [N.Literal, _, C.True] || last is not [N.Literal, _, A.GeneratedFail]
            || test is not [T.Operator, _, C.AtLeast, object[] read, object[] right]
            || right is not [N.Variable, _, _] || read is not [N.Call, _, object[] remote, var args]
            || remote is not [N.Remote, _, object[] module, object[] function]
            || module is not [N.Literal, _, N.Erlang] || function is not [N.Literal, _, A.Element]
            || P.Each(args).ToArray() is not [object[] number, object[] record]
            || number is not [N.Integer, _, long index] || index < 1 || index > int.MaxValue
            || record is not [N.Variable, _, _])
            throw Unsupported(row);
        calls.Add(A.AndCall);
        calls.Add(R.OrElseCall);
        calls.Add(A.ElementCall);
        calls.Add(C.AtLeastCall);
        string tuple = Fresh();

        return "(" + Operand(record) + " is TupleTerm { Items.Count: >= " + Number(index) + " } " + tuple
            + " && " + tuple + ".Items[" + Number(index - 1) + "].CompareTo(" + Operand(right) + ") >= 0)";
    }

    private DirectOtpValue? AssemblerAtomPair(object[] statements)
    {
        static bool Bif(object[] remote, string operation)
            => remote is [N.Remote, _, object[] module, object[] name]
                && module is [N.Literal, _, N.Erlang] && name is [N.Literal, _, string function] && function == operation;

        if (!graph.Compiler || graph.Data || iteration is null || statements is not [object[] match, object[] pair]
            || match is not [N.Match, var line, object[] lhs, object[] rhs]
            || lhs is not [N.Variable, _, string local] || local == N.Ignored || variables.ContainsKey(local)
            || rhs is not [N.Call, _, object[] convert, var args] || !Bif(convert, A.AtomToBinary)
            || P.Each(args).ToArray() is not [object[] atom, object[] encoding]
            || atom is not [N.Variable, _, _] || encoding is not [N.Literal, _, A.Utf8]
            || pair is not [N.List, _, object[] length, object[] tail]
            || length is not [N.Call, _, object[] size, var items] || !Bif(size, A.ByteSize)
            || P.Each(items).ToArray() is not [object[] value] || value is not [N.Variable, _, string first] || first != local
            || tail is not [N.List, _, object[] bytes, object[] end] || bytes is not [N.Variable, _, string second]
            || second != local || end is not [N.EmptyList, _])
            return null;
        Bind(lhs, rhs, SourceLine(line));
        var result = Value(pair);
        variables.Remove(local);

        return result;
    }

    private bool RewriteMapSize(ref string owner, ref string function, int arity)
    {
        if (!graph.Compiler || graph.Data || owner != S.Maps || function != A.Size || arity != 1)
            return false;
        owner = N.Erlang;
        function = K.MapSize;

        return true;
    }

    // Lambda records consist of six 32-bit words. Each literal has one
    // 32-bit length prefix derived from the actual serialized byte string.
    private static bool AssemblerWords(object[] fields)
    {
        if (fields.Length is not (1 or A.LambdaWords))
            return false;
        foreach (object field in fields)
        {
            if (field is not object[] row || row is not [B.Element, _, object[] input, object[] width, B.Default]
                || width is not [N.Integer, _, long count] || count != B.DoubleWord)
                return false;
            if (fields.Length == A.LambdaWords)
            {
                if (input is not [N.Variable, _, _])
                    return false;
            }
            else if (input is not [N.Call, _, object[] target, var items]
                || target is not [N.Remote, _, object[] module, object[] operation]
                || module is not [N.Literal, _, N.Erlang] || operation is not [N.Literal, _, A.ByteSize]
                || P.Each(items).ToArray() is not [object[] bytes] || bytes is not [N.Variable, _, _])
                return false;
        }

        return true;
    }

    // Match the two projection layouts whose release frames differ from
    // a syntactic free-variable count and a list-only ordinal. The last
    // word of the lambda record is a closed zero, folded by the compiler.
    // The literal list follows the anonymous maps:fold callback, which
    // consumes the first generated function number in the same clause.
    private void AssemblerProjection(
        object[] body,
        object[] generator,
        ref int free,
        ref int callerLine
    )
    {
        if (clauses is not [object[] clause])
            return;
        object[] expressions = P.Each(clause[4]).ToArray();
        if (free == 1 && body is [B.Binary, _, var words])
        {
            var fields = P.Each(words).ToArray();
            if (fields.Length == A.LambdaWords && AssemblerWords(fields)
                && fields[^1] is object[] last && last[2] is object[] word
                && word is [N.Variable, _, string key] && variables.ContainsKey(key)
                && expressions.Any(node => node is object[] row
                    && row is [N.Match, _, object[] lhs, object[] rhs]
                    && lhs is [N.Variable, _, string variable] && variable == key
                    && rhs is [N.Integer, _, 0L]))
            {
                free--;
                callerLine = SourceLine(generator[1]);
            }

            return;
        }
        if (free == 0 && sequence == 0 && body is [N.List, _, object[] prefix, object[] tail]
            && prefix is [B.Binary, _, var parts] && P.Each(parts).ToArray() is [object field]
            && AssemblerWords([field]) && tail is [N.List, _, object[] bytes, object[] end]
            && bytes is [N.Variable, _, _] && end is [N.EmptyList, _]
            && calls.Contains(K.MapFold)
            && expressions is [object[] first, _, _, _]
            && first is [N.Match, _, _, object[] fold]
            && fold is [N.Call, _, _, var args]
            && P.Each(args).ToArray() is [object[] callback, _, _]
            && callback is [T.Lambda, _, _])
            sequence++;
    }

    private static bool AssemblerZero(object[] operand)
        => operand is [DirectOtpLibraryNames.Fraction, _, double value] && BitConverter.DoubleToInt64Bits(value) == 0;
}
