// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 os.erl native exports and init.erl get_argument/1, request/1.
namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallManagedOsPrimitives()
        => InstallPreloaded(registry =>
        {
            Bind(OsNativeNames.Env, 0);
            Bind(OsNativeNames.GetPid, 0);
            Bind(OsNativeNames.PerfCounter, 0);
            Bind(OsNativeNames.SystemTime, 0);
            Bind(OsNativeNames.SystemTime, 1);
            Bind(OsNativeNames.Timestamp, 0);
            Bind(OsNativeNames.SetSignal, 2);
            Bind(OsNativeNames.GetEnv, 1);
            Bind(OsNativeNames.PutEnv, 2);
            Bind(OsNativeNames.UnsetEnv, 1);

            void Bind(string name, int arity)
            {
                if (!OsNative.TryCapture(
                    owningRuntime,
                    OsNativeNames.Module,
                    name,
                    arity,
                    out var body
                ))
                    throw new InvalidOperationException(LibrarySelectionNames.Primitive);

                registry.RegisterReviewedManagedLibrary789(
                    OsNativeNames.Module,
                    name,
                    arity,
                    body
                );
            }
        });

    internal void InstallManagedInitArgument(bool exposeArguments, bool exposeExtensions, bool exposeBootFiles)
        => InstallPreloaded(registry =>
        {
            registry.RegisterReviewedManagedLibrary789(
                InitializationNames.Module,
                InitializationNames.GetArgument,
                1,
                (context, arguments) => Ask(
                    context,
                    Term.Tuple(Term.A(InitializationNames.GetArgument), arguments[0])
                )
            );
            if (exposeArguments)
                registry.RegisterReviewedManagedLibrary789(
                    InitializationNames.Module,
                    InitializationNames.GetArguments,
                    0,
                    (context, _) => Ask(context, Term.A(InitializationNames.GetArguments))
                );

            if (exposeBootFiles)
            {
                registry.RegisterReviewedManagedLibrary789(
                    InitializationNames.Module,
                    InitializationNames.CodePathChoice,
                    0,
                    async (context, _) =>
                    {
                        Term option = await Ask(context, Term.Tuple(
                            Term.A(InitializationNames.GetArgument),
                            Term.A(InitializationNames.CodePathChoice)
                        ));
                        var relaxed = Term.Tuple(
                            Term.A(InitializationNames.Success),
                            Term.List(Term.List(Term.String(InitializationNames.Relaxed)))
                        );

                        return Term.A(option.Equals(relaxed) ? InitializationNames.Relaxed : InitializationNames.Strict);
                    }
                );
                registry.RegisterReviewedManagedLibrary789(
                    InitializationNames.Module,
                    InitializationNames.FetchLoaded,
                    0,
                    (context, _) => Ask(context, Term.A(InitializationNames.FetchLoaded))
                );
            }

            if (exposeExtensions)
            {
                // Both public init functions return literal extensions in OTP 29.2.1.
                registry.RegisterReviewedManagedLibrary789(
                    InitializationNames.Module,
                    LocalLoaderNames.ArchiveExtension,
                    0,
                    (_, _) => ValueTask.FromResult(Term.String(LocalLoaderNames.Ez))
                );
                registry.RegisterReviewedManagedLibrary789(
                    InitializationNames.Module,
                    LocalLoaderNames.BinaryExtension,
                    0,
                    (_, _) => ValueTask.FromResult(Term.String(LocalLoaderNames.Beam))
                );
            }

            static async ValueTask<Term> Ask(ProcessContext context, Term request)
            {
                context.Runtime.Send(context.Runtime.InitializationPid, Term.Tuple(context.Self, request));
                var response = await context.ReceiveAsync(message =>
                    message is TupleTerm { Items: [Atom { Name: InitializationNames.Module }, _] } reply ? reply : null);

                return response!.Items[1];
            }
        });
}
