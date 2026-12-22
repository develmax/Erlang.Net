using System.Security.Cryptography;
using System.Text;

internal sealed partial class OtpUpdate
{
    private static void ApplyReviewedChanges(string root, string engine, List<string> changes)
    {
        const string regex = "src/Runtime/Erlang.Runtime.Core/Native/Regex/";
        string protocol = File.ReadAllText(regex + "ReProtocolNames.cs");
        if (!protocol.Contains("\"" + engine + "\"", StringComparison.Ordinal))
        {
            // Reviewed against OTP-29.2.1 pcre2.h and the actual serialized 8-bit Windows code layout.
            Check(
                engine == "10.48 2026-08-31" && protocol.Contains("\"10.47 ", StringComparison.Ordinal),
                "Review PCRE2 serialization and continuation codes before binding " + engine
            );
            Replace(regex + "ReNames.cs", "LoopLimit = -76;", "LoopLimit = -101;");
            Replace(regex + "ReNames.cs", "Utf8Yield = -77;", "Utf8Yield = -102;");
            Replace(regex + "ReSerializedLayout.cs", "10 | (47 << 16)", "10 | (48 << 16)");
        }

        const string pass = "src/Compiler/Erlang.Compiler/Compilation/Passes/Generated/stdlib/Pass_string.cs";
        string current = TrimStep(File.ReadAllText(Path.Combine(root, pass)));
        string retained = TrimStep(File.ReadAllText(pass));
        if (current != retained && retained.Contains("TransferAfter(", StringComparison.Ordinal))
        {
            // The generator emits six recursive suffix calls. Only this reviewed body can reuse
            // the existing stack-safe implementation. Recheck when OTP changes string:trim_t/3.
            Check(
                Digest(current) == "F74A188189FA06BA1AC719A05D70C4C5CB2750F599972D1BF53C855B9B635491"
                && Digest(retained) == "8089D9F60B9A9DE8E91DBBA6CACD82EF30952282D49F79C2D3DD2C4D074F885D",
                "Review string:trim_t/3 continuations"
            );
            Replace(pass, current, retained);
        }

        void Replace(string relative, string prior, string next)
        {
            string path = Path.Combine(root, relative);
            string input = File.ReadAllText(path);
            if (input.Contains(next, StringComparison.Ordinal))
                return;
            int start = input.IndexOf(prior, StringComparison.Ordinal);
            Check(start >= 0 && input.LastIndexOf(prior, StringComparison.Ordinal) == start, relative);
            File.WriteAllText(path, input.Replace(prior, next, StringComparison.Ordinal));
            changes.Add(relative);
        }

        static string Digest(string value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Replace("\r\n", "\n", StringComparison.Ordinal))));

        static string TrimStep(string source)
        {
            int first = source.IndexOf("    internal static object Step_Run_trim_t_3(", StringComparison.Ordinal);
            Check(first >= 0, "string:trim_t/3");
            int last = source.IndexOf("    internal static object ", first + 1, StringComparison.Ordinal);
            Check(last > first, "string:trim_t/3 boundary");

            return source[first..last];
        }
    }
}
