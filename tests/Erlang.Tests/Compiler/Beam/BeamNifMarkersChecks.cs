using static Erlang.Tests.BeamNifMarkersAccess;

namespace Erlang.Tests;

internal static class BeamNifMarkersChecks
{
    internal static Task ActualPrimFile()
    {
        return Actual();

        static async Task Actual()
        {
            await using var runtime = new ProcessRuntime(1);
            string[] dependencies = System.Text.Json.JsonSerializer.Deserialize<string[]>(
                LibraryDependencyOriginalHostChecks.ReadRetainedResource(LibraryDependencyOriginalNames.Dependencies))!;
            PreparedBeamImage image = runtime.Modules.PrepareBeam(
                LibraryDependencyOriginalHostChecks.ReadRetainedResource(BeamNifMarkersNames.PrimImage),
                new BeamDependencySelection(dependencies.Append(BeamNifMarkersNames.Erlang).Append(BeamNifMarkersNames.PrimFile))
            );
            var descriptor = (ModuleCodeDescriptor)Property(image, BeamNifMarkersNames.Descriptor);
            Require(descriptor.DeclaredNifs is { Count: BeamNifMarkersNames.MarkerCount } declared
                && declared.ToHashSet().SetEquals(BeamNifMarkersSignatures.Expected));
            Require(image.Name == BeamNifMarkersNames.PrimFile && image.NativePrimitiveExports.Count == 4);
            // No publication/on_load/file operation is performed in this metadata control.
        }
    }

    internal static async Task Variants()
    {
        for (int variant = 0; variant < 6; variant++)
        {
            await using var runtime = new ProcessRuntime(1);
            PreparedBeamImage image = runtime.Modules.PrepareBeam(BeamNifMarkersBytes.Image(variant));
            var descriptor = (ModuleCodeDescriptor)Property(image, BeamNifMarkersNames.Descriptor);
            string target = variant == 5 ? BeamOpcodeEdgeNames.Middle : BeamOpcodeEdgeNames.Run;
            string forbidden = variant == 5 ? BeamOpcodeEdgeNames.Run : BeamOpcodeEdgeNames.Middle;
            if (variant == 0) Require(descriptor.DeclaredNifs is null);
            else Require(descriptor.DeclaredNifs is { Count: 1 } single && single[0] == (target, 0));
            Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
            ModuleCodeImage code = runtime.Modules.CurrentCodeImage(image.Name)!;
            object table = Property(code, BeamNifMarkersNames.Table);
            if (variant != 0)
            {
                var refusedOwner = new NifSourceEntryTestOwner();
                using var pending = (IDisposable)Call(table, BeamNifMarkersNames.Begin, descriptor)!;
                bool refused = false;
                try
                {
                    Call(
                        pending,
                        BeamNifMarkersNames.Publish,
                        new KeyValuePair<(string Name, int Arity), ErlangFunction>[]
                        { new((forbidden, 0), (_, _) => ValueTask.FromResult<Term>(Term.I(0))) },
                        refusedOwner
                    );
                }
                catch (ArgumentException)
                {
                    refused = true;
                }
                finally
                {
                    await refusedOwner.DisposeAsync();
                }
                Require(refused && refusedOwner.Calls == 1);
            }
            var nativeOwner = new NifSourceEntryTestOwner();
            int calls = 0;
            try
            {
                using (var pending = (IDisposable)Call(table, BeamNifMarkersNames.Begin, descriptor)!)
                    Call(
                        pending,
                        BeamNifMarkersNames.Publish,
                        new KeyValuePair<(string Name, int Arity), ErlangFunction>[]
                        {
                            new(
                                (target, 0),
                                (context, args) =>
                            {
                                Require(args.Count == 0 && ReferenceEquals(context.ExecutingSourceImage(image), code));
                                calls++;

                                return ValueTask.FromResult<Term>(Term.I(BeamNifMarkersNames.NativeValue));
                            }
                            )
                        },
                        nativeOwner
                    );
                await using var actor = new RuntimeNodeFoundationHostActor(runtime);
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
                    image.Name, BeamOpcodeEdgeNames.Run));
                Require(value.Equals(Term.I(BeamNifMarkersNames.NativeValue)) && calls == 1);
            }
            finally
            {
                await (Task)Call(table, BeamNifMarkersNames.Retire)!;
            }
            Require(nativeOwner.Calls == 1);
        }
    }
}
