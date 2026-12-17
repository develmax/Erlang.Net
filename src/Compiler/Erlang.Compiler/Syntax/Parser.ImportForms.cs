namespace Erlang.Compiler;

public sealed partial class Parser
{
    private (string Module, Term Signatures) ReadImportArguments()
    {
        int offset = Current.Start;
        string module = Name();
        Expect(ErlangSyntaxTokens.Comma);
        Term signatures = AttributeLiteral.Normalize(Expression(), offset);
        Expect(ErlangSyntaxTokens.CloseParenthesis);
        ExpectFormTerminator();

        return (module, signatures);
    }
}
