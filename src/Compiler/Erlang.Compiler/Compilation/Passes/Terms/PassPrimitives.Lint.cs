using System.Diagnostics;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    // binary:match/2 selects the leftmost, longest match across the
    // patterns. The compiled value stays opaque to the source passes.
    private sealed class BinaryPatterns
    {
        private readonly byte[][] patterns;

        public BinaryPatterns(object input)
        {
            patterns = input is BitString ? [ReadPattern(input)] : Each(input).Select(ReadPattern).ToArray();
            if (patterns.Length == 0)
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }
        }

        private static byte[] ReadPattern(object value) =>
            value is BitString { IsBinary: true, BitLength: > 0 } binary
                ? binary.ToArray()
                : throw Failure(ErlangErrorReasons.BadArgument);

        public object Match(BitString subject)
        {
            if (!subject.IsBinary)
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            byte[] bytes = subject.ToArray();
            int first = -1;
            int size = 0;
            foreach (byte[] pattern in patterns)
            {
                int offset = bytes.AsSpan().IndexOf(pattern);
                if (offset >= 0 && (first < 0 || offset < first || offset == first && size < pattern.Length))
                {
                    first = offset;
                    size = pattern.Length;
                }
            }

            return first < 0 ? "nomatch" : new object[] { (long)first, (long)size };
        }
    }

    // erl_eval asks for this trace on the failing path. Only translated Erlang
    // frames belong to it. Do not expose CLR frames or local source paths.
    private static object CurrentStackTrace()
    {
        const string classPrefix = "Pass_";
        const string methodPrefix = "Run_";
        var entries = new List<object>();
        foreach (var frame in new StackTrace(false).GetFrames())
        {
            var method = frame.GetMethod();
            if (method?.DeclaringType is not { } type || !type.Name.StartsWith(classPrefix, StringComparison.Ordinal)
                || !method.Name.StartsWith(methodPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            int split = method.Name.LastIndexOf('_');
            entries.Add(new object[]
            {
                type.Name[classPrefix.Length..],
                method.Name[methodPrefix.Length..split],
                (long)method.GetParameters().Length,
                Empty
            });
        }

        return From(entries);
    }
}
