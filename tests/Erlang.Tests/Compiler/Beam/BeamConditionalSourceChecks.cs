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
        Accept("-ifdef(X). -endif(extra).", "2ce962341a0ab003585745810c191e73f5ada51e829da7556154662b2f10b252");
        Accept(
            "-ifdef(X). -endif(extra). -export([f/0]). f() -> included.",
            "07a560d09e12c71969d1550aae7878d3d9141482e22befa57e73e6c3dc9d9533"
        );

        Accept("-define(M(A), A). f() -> ?M(1).", "2ce962341a0ab003585745810c191e73f5ada51e829da7556154662b2f10b252");
        Accept(
            "-if(true). f() -> ok. -else. -error(unreachable). -endif.",
            "2ce962341a0ab003585745810c191e73f5ada51e829da7556154662b2f10b252"
        );
        Accept("-ifdef(NONE). -if(unsupported()). -endif. -endif.", "2ce962341a0ab003585745810c191e73f5ada51e829da7556154662b2f10b252");
        Accept("-define(M(A), A). -export([f/0]). f() -> ?M(1).", "be27ba90f7155f35ecc1bac5f69f81d050ed1b9e7171a7b72354bc8560af78a4");
        Accept(
            "-if(true). -export([f/0]). f() -> ok. -else. -error(unreachable). -endif.",
            "6bc6df8984f4dca98630812595cd46b21c21c1ef3aebda64e334db8069a84b3d"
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
