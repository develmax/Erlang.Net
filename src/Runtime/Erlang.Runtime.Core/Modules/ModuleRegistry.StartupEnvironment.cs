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

    internal void InstallManagedInitArgument()
        => InstallPreloaded(registry =>
            registry.RegisterReviewedManagedLibrary789(
                InitializationNames.Module,
                InitializationNames.GetArgument,
                1,
                async (context, arguments) =>
                {
                    var request = Term.Tuple(Term.A(InitializationNames.GetArgument), arguments[0]);
                    context.Runtime.Send(context.Runtime.InitializationPid, Term.Tuple(context.Self, request));
                    var response = await context.ReceiveAsync(message =>
                        message is TupleTerm { Items: [Atom { Name: InitializationNames.Module }, _] } reply ? reply : null);

                    return response!.Items[1];
                }
            ));
}
