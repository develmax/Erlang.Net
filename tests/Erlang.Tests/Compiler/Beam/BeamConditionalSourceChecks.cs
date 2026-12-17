using Erlang.Compiler;
using Erlang.Compiler.Passes;

namespace Erlang.Tests;

internal static class BeamConditionalSourceChecks
{
    internal const string TestName = "compiler/source/otp-preprocessor-conditional-errors";
    private const string UnexpectedDiagnostic = "Expected the pinned epp error and source position for ";

    internal static Task Run()
    {
        Reject("-else.", 30, "{illegal,[117,110,98,97,108,97,110,99,101,100],else}");
        Reject("-ifdef(X).", 39, "{illegal,[117,110,116,101,114,109,105,110,97,116,101,100],ifdef}");
        Reject("-ifdef(X). -else. -else. -endif.", 48, "{illegal,[114,101,112,101,97,116,101,100],else}");
        Reject("-endif.", 30, "{illegal,[117,110,98,97,108,97,110,99,101,100],endif}");
        Reject("-if(unsupported()). -endif.", 30, "{bad,if}");
        Reject("-define(M(A,A), A).", 41, "{duplicated_argument,A}");
        Reject("-define(M, 0). -define(M(A), A). f() -> ?M().", 70, "{mismatch,M}");
        Reject("-define(M(A), A). f() -> ?M(1,).", 55, "{arg_error,M}");

        // In scan_endif/4 the active branch requires exactly the closing dot.
        Reject("-ifndef(X). -endif(extra).", 47, "{bad,endif}");
        Reject("-define(X,true). -ifdef(X). -endif(extra).", 63, "{bad,endif}");

        // skip_toks/3 only matches the directive prefix while the branch is skipped.
        Accept("-ifdef(X). -endif(extra).", "60a517b0db0fcbcbf7594c51e9b5562b6ac910955e4fbb4b74de9ba83a5643d1");
        Accept(
            "-ifdef(X). -endif(extra). -export([f/0]). f() -> included.",
            "701933ef8cc3acef7a34f10f1b76f90e15d54ba66ff53bd5b5a9d677efa72335"
        );

        Accept("-define(M(A), A). f() -> ?M(1).", "60a517b0db0fcbcbf7594c51e9b5562b6ac910955e4fbb4b74de9ba83a5643d1");
        Accept(
            "-if(true). f() -> ok. -else. -error(unreachable). -endif.",
            "60a517b0db0fcbcbf7594c51e9b5562b6ac910955e4fbb4b74de9ba83a5643d1"
        );
        Accept("-ifdef(NONE). -if(unsupported()). -endif. -endif.", "60a517b0db0fcbcbf7594c51e9b5562b6ac910955e4fbb4b74de9ba83a5643d1");
        Accept("-define(M(A), A). -export([f/0]). f() -> ?M(1).", "41f2f61c4e3605cce436b73520b975f0324b40828433f403319a54f27f1958e4");
        Accept(
            "-if(true). -export([f/0]). f() -> ok. -else. -error(unreachable). -endif.",
            "0530ad351a859c4d2a529125982ae8e3b0a9a274d99cc823a7f0e4bccd01b4c2"
        );

        return Task.CompletedTask;
    }

    private static byte[] Compile(string forms) =>
        CodeGeneration.CompileBeamModule("-module(conditional_error). " + forms, "conditional_error.erl");

    private static void Accept(string forms, string digest) => BeamOtpImageChecks.Require(Compile(forms), digest);

    private static void Reject(string forms, int column, string reason)
    {
        var diagnostic = $"{{error,{{{{1,{column}}},epp,{reason}}}}}";
        var expected = PassDiagnostics.ParseFailed(diagnostic, column - 1);
        try
        {
            _ = Compile(forms);
        }
        catch (CompileException error) when (error.Code == expected.Code
            && error.Offset == expected.Offset && error.Message == expected.Message)
        {
            return;
        }

        throw new InvalidOperationException(UnexpectedDiagnostic + forms);
    }
}
