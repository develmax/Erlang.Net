using Erlang.Compiler;
using Erlang.Compiler.Passes;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Tests;

internal static class BeamEppLintChecks
{
    internal const string TestName = "compiler/beam/otp-epp-lint-errors-and-valid-joins";
    private const string Invalid = "Expected the pinned erl_lint reason and source position for ";
    private const string Ordering = "Selective receive consumed or reordered a pending compiler reply.";

    internal static Task Run()
    {
        CheckMailbox();
        Reject(
            "missing_export",
            "-export([missing/1]).\n",
            "{{2,2},erl_lint,{undefined_function,{missing,1}}}"
        );
        Reject(
            "no_variable",
            "-export([bad/0]).\nbad() -> Unknown.\n",
            "{{3,10},erl_lint,{unbound_var,Unknown}}"
        );
        Reject(
            "unsafe_branch",
            "-export([read/1]).\nread(X) -> case X of left -> Y = 1; right -> ok end, Y.\n",
            "{{3,54},erl_lint,{unsafe_var,Y,{case,{3,12}}}}"
        );
        Reject(
            "redefined_generated",
            "-export([module_info/0]).\nmodule_info() -> invalid.\n",
            "{{3,1},erl_lint,{redefine_function,{module_info,0}}}"
        );
        Reject(
            "missing_local",
            "-export([f/1]).\nf(X) -> nowhere(X).\n",
            "{{3,9},erl_lint,{undefined_function,{nowhere,1}}}"
        );
        Reject(
            "not_a_guard",
            "-export([f/1]).\nf(X) when lists:member(X,[a,b]) -> ok.\n",
            "{{3,11},erl_lint,illegal_guard_expr}"
        );
        Reject(
            "bad_import",
            "-import(lists,[reverse/1]).\n-export([reverse/1]).\nreverse(X) -> [X].\n",
            "{{4,1},erl_lint,{define_import,{reverse,1}}}"
        );
        Reject(
            "no_lint_option",
            "-compile(no_lint).\n-export([read/1]).\nread(X) -> case X of left -> Y = 1; right -> ok end, Y.\n",
            "{{4,54},erl_lint,{unsafe_var,Y,{case,{4,12}}}}"
        );
        Accept(
            "module_info_two",
            "-export([module_info/2]).\nmodule_info(X,Y) -> {Y,X}.\n",
            "57488f30360725a8de50dfc6a9919d229f50d0c441c8dfc737372530c11b92ab"
        );
        Accept(
            "fresh_binding",
            "-export([read/1]).\nread(X) -> case X of left -> Y = 1; right -> Y = 2 end, Y.\n",
            "a2aa7f815047cde262cde90208d44749e3bb07fac8b0cdda83ec7aeb4ffb38cb"
        );
        Accept(
            "shadow_name",
            "-export([read/1]).\nread(X) -> lists:map(fun(X) -> X + 1 end, X).\n",
            "32db885d388d9edc79f340bfae14124908ba4f00d2ea83c952fb8853d1e0fbab"
        );

        CheckLongContinuations();

        return Task.CompletedTask;
    }

    // A long token stream drives mutually tail-recursive scanner states.
    // Repeated directives then drive epp's request loop through receive.
    private static void CheckLongContinuations()
    {
        const int variableCount = 16_384;
        const int definitionCount = 2_200;
        var body = new System.Text.StringBuilder("-define(UNUSED, [");
        body.AppendJoin(',', Enumerable.Repeat("Field", variableCount));
        body.Append("]).\n");
        for (int index = 0; index < definitionCount; index++)
        {
            body.Append(System.Globalization.CultureInfo.InvariantCulture, $"-define(N{index}, {index}).\n");
        }

        body.Append("-export([pick/1]).\npick(Input) -> try erlang:element(2, Input) of Result -> {Result, ?N2199} catch error:badarg -> ?N0 end.\n");
        Accept(
            "long_continuation",
            body.ToString(),
            "1646e91fa918d0576fd49862a6c7ee259d0f9637ae2ef56ec68250e0228e26a4"
        );
    }

    private static byte[] Compile(string name, string body) =>
        CodeGeneration.CompileBeamModule($"-module({name}).\n{body}", name + ".erl");

    private static void Accept(string name, string body, string digest) =>
        BeamOtpImageChecks.Require(Compile(name, body), digest);

    private static void Reject(string name, string body, string reason)
    {
        try
        {
            _ = Compile(name, body);
        }
        catch (CompileException error) when (error.Code == CompilerDiagnosticCodes.Syntax
            && error.Message.Contains(reason, StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(Invalid + name);
    }

    private static void CheckMailbox()
    {
        Session? previous = Current;
        Current = new Session();
        try
        {
            Current.Inbox.Post("first");
            Current.Inbox.Post("second");
            Current.Inbox.Post("third");
            if (Receive(item => item is "second" ? () => item : null, 0L, () => "timeout") is not "second"
                || Receive(_ => null, 0L, () => "timeout") is not "timeout"
                || Receive(item => () => item, 0L, () => "timeout") is not "first"
                || Receive(item => () => item, 0L, () => "timeout") is not "third")
            {
                throw new InvalidOperationException(Ordering);
            }
        }
        finally
        {
            Current = previous;
        }
    }
}
