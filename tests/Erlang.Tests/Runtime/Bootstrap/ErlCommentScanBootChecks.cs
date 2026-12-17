using System.Text;

namespace Erlang.Tests;

internal static class ErlCommentScanBootChecks
{
    internal static async Task<int> Verify(ProcessRuntime owner, StandardBootOriginal412Actor actor, string output)
    {
        // The existing authentic boot creates its own registry; install this one
        // isolated candidate with the same registration used by library selection.
        var register = typeof(ProcessRuntime).Assembly.GetType("Erlang.ErlCommentScan", throwOnError: true)!
            .GetMethod("Register", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .CreateDelegate<Action<ModuleRegistry>>();
        await owner.InitializeModulesAsync(register);
        using Stream resource = typeof(ErlCommentScanBootChecks).Assembly.GetManifestResourceStream(
            "Erlang.Tests.CommentScanOtp2911.Expected") ?? throw new InvalidOperationException("Missing OTP scanner oracle.");
        using var copy = new MemoryStream();
        await resource.CopyToAsync(copy);
        string fixtureFolder = Path.Combine(output, "comment-scan-corpus");
        Directory.CreateDirectory(fixtureFolder);
        int matched = 0;
        foreach (Term row in Cons.Items(ExternalTermFormat.Decode(copy.ToArray())))
        {
            if (row is not TupleTerm { Items: [Atom name, Atom function, var input, var expected] }
                || function.Name is not ("file" or "file_binary_filename"))
                continue;

            string path = Path.Combine(fixtureFolder, name.Name + ".erl");
            if (input is BitString bytes)
            {
                await File.WriteAllBytesAsync(path, bytes.ToArray());
                input = function.Name == "file_binary_filename"
                    ? new BitString(Encoding.UTF8.GetBytes(path))
                    : Term.String(path);
            }
            else if (name.Name == "missing")
            {
                input = Term.String(Path.Combine(fixtureFolder, "absent-do-not-create.erl"));
            }
            else if (name.Name == "directory")
            {
                input = Term.String(fixtureFolder);
            }

            Term actual;
            try
            {
                Term result = await actor.InvokeAsync(async context => await owner.Modules.Call(
                    context,
                    "erl_comment_scan",
                    "file",
                    input
                ));
                actual = Term.Tuple(Term.A("ok"), result);
            }
            catch (ErlangException failure)
            {
                actual = Term.Tuple(Term.A(failure.ExceptionClass), failure.Reason);
            }

            if (!actual.Equals(expected))
                throw new InvalidOperationException($"Authentic OTP file case {name}/{function}: expected {expected}, got {actual}.");

            matched++;
        }

        if (matched != 32)
            throw new InvalidOperationException($"Expected 32 authentic OTP file cases, ran {matched}.");

        return matched;
    }
}
