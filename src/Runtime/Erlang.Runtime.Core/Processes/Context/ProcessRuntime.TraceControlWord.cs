namespace Erlang;

public sealed partial class ProcessRuntime
{
    private uint traceControlWord;

    internal Term ReadTraceControlWord() => Term.I(Volatile.Read(ref traceControlWord));

    internal Term ExchangeTraceControlWord(Term value, bool testOnly = false)
    {
        if (value is not Integer integer || integer.Value.Sign < 0 || integer.Value > uint.MaxValue)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        // Like OTP's fake_set_tcw, match_spec_test validates its argument but never writes the VM word.
        return testOnly ? ReadTraceControlWord() : Term.I(Interlocked.Exchange(ref traceControlWord, (uint)integer.Value));
    }
}
