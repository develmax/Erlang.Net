namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal bool ManagedErrorHandlerAccounting { get; set; }

    // Model the default OTP lookup when no executable error_handler is
    // installed. A registered handler performs its own work instead.
    private static async ValueTask<Term> FailManagedLookup(
        ProcessContext context,
        ErlangException failure,
        bool loaded
    )
    {
        const int resolveHandler = 3; // undefined_function, ensure_loaded, whereis
        // Isolated code:ensure_loaded/1 deltas on OTP 29.2.1, including
        // the monitored code_server request only for an unloaded module.
        const int ensureLoaded = 2;
        const int ensureMissing = 20;
        const int checkExports = 3; // two function_exported calls and the handler lookup
        const int crash = 4; // crash/3, crash/1, error and raise
        int lookup = loaded ? ensureLoaded + checkExports : ensureMissing;
        int skippedMessages = loaded ? 0 : context.Mailbox.Count;
        await context.ChargeAsync(resolveHandler + lookup + crash);
        if (skippedMessages > 0)
            await context.ChargeAsync(skippedMessages);
        throw failure;
    }

    private ModuleCodeImage? SelectErrorHandlerImage(string module, string function, ErlangFunction body)
    {
        var signature = (module, function, ProcessErrorHandlerNames.Arity);
        var currentImage = codeImages.GetValueOrDefault(module);

        return sourceOwners.ContainsKey(signature) || IsIntrinsic(signature, body, currentImage) ? null : currentImage;
    }

    private ValueTask<Term> InvokeErrorHandler(
        ProcessContext context,
        string module,
        string function,
        Term[] arguments,
        ErlangFunction body,
        ModuleCodeImage? image,
        IDisposable? code,
        bool hostErrorHandler
    )
    {
        ErlangFunction selected = body;
        body = (caller, values) => RuntimeExceptionCapture.InvokeHandler(
            caller,
            selected,
            module,
            function,
            values,
            hostErrorHandler
        );
        try
        {
            ValueTask<Term> pending = InvokeSelected(
                context,
                module,
                function,
                arguments,
                body,
                image,
                code
            );

            return pending.IsCompletedSuccessfully ? pending : AwaitErrorHandler(
                pending,
                module,
                function,
                arguments
            );
        }
        catch (ErlangException exception)
        {
            throw exception.WithSelectedHandlerFrame(module, function, arguments);
        }
    }

    private static async ValueTask<Term> AwaitErrorHandler(
        ValueTask<Term> pending,
        string module,
        string function,
        Term[] arguments
    )
    {
        try
        {
            return await pending;
        }
        catch (ErlangException exception)
        {
            throw exception.WithSelectedHandlerFrame(module, function, arguments);
        }
    }
}
