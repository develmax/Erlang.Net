namespace Erlang.Otp;

internal static class ProcLibCrashReportDependencies
{
    public static void Register(ModuleRegistry registry)
    {
        if (!registry.HasExport(OtpLoggerNames.Logger, OtpLoggerNames.Log, 4))
        {
            OtpLoggerRegistrations.Register(registry);
        }
        if (!registry.HasExport(OtpLoggerNames.Application, OtpLoggerNames.GetEnv, 2))
        {
            registry.Register(
                OtpLoggerNames.Application,
                OtpLoggerNames.GetEnv,
                2,
                (context, args) => ValueTask.FromResult(OtpApplicationEnvironment.For(context.Runtime).Get(args[0], args[1]))
            );
        }
        if (!registry.HasExport(OtpLoggerNames.Application, OtpLoggerNames.GetEnv, 3))
        {
            registry.Register(
                OtpLoggerNames.Application,
                OtpLoggerNames.GetEnv,
                3,
                (context, args) => ValueTask.FromResult(OtpApplicationEnvironment.For(context.Runtime).Get(args[0], args[1], args[2]))
            );
        }
        if (!registry.HasExport(OtpLoggerNames.Application, OtpLoggerNames.SetEnv, 3))
        {
            registry.Register(
                OtpLoggerNames.Application,
                OtpLoggerNames.SetEnv,
                3,
                (context, args) => ValueTask.FromResult(OtpApplicationEnvironment.For(context.Runtime).Set(args[0], args[1], args[2]))
            );
        }
        if (!registry.HasExport(OtpLoggerNames.Application, OtpLoggerNames.UnsetEnv, 2))
        {
            registry.Register(
                OtpLoggerNames.Application,
                OtpLoggerNames.UnsetEnv,
                2,
                (context, args) => ValueTask.FromResult(OtpApplicationEnvironment.For(context.Runtime).Unset(args[0], args[1]))
            );
        }
        if (!registry.HasExport(ErrorLoggerModule.Name, ErrorLoggerFunctions.Start, 0))
        {
            registry.Register(
                OtpLoggerNames.ErrorLogger,
                OtpLoggerNames.GetFormatDepth,
                0,
                (context, _) =>
            {
                Term configured = OtpApplicationEnvironment.For(context.Runtime).Get(
                    Term.A(OtpLoggerNames.Kernel),
                    Term.A(OtpLoggerNames.ErrorLoggerFormatDepth),
                    Term.A(OtpLoggerNames.Unlimited)
                );

                return ValueTask.FromResult(ErrorLoggerTermLimiter.NormalizeDepth(configured));
            }
            );
            ErrorLoggerTermLimitRegistrations.Register(registry);
        }
    }
}
