namespace Erlang.Compiler.Passes;

internal static partial class Pass_erl_pp
{
    // Synchronous pretty printing runs on the compiler worker. The BEAM
    // pipeline and direct OTP calls keep the ordinary erl_pp behavior.
    [ThreadStatic]
    private static bool preserveQualification;

    internal static object ManagedForm(object form, object options)
    {
        bool previous = preserveQualification;
        try
        {
            preserveQualification = true;

            return Run_form_2(form, options);
        }
        finally
        {
            preserveQualification = previous;
        }
    }

    private static object AbbreviateBif(object module, object function, object arity) =>
        preserveQualification ? "false" : Pass_erl_internal.Run_bif_3(module, function, arity);
}
