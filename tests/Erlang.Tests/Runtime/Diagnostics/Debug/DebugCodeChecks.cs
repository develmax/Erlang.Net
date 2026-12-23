using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class DebugCodeChecks
{

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugCodeTestNames.Failure);
    }

    internal static Task Owner()
    {
        Type owner = Type.GetType(DebugCodeTestNames.ProfileOwner, true)!;
        Type dispatcher = typeof(ProcessRuntime).Assembly.GetType("Erlang.BeamRegisterInterpreter", true)!;
        PropertyInfo selected = dispatcher.GetProperty(DebugCodeTestNames.ProfileProperty, DebugCodeTestNames.Members)!;
        object profile = selected.GetValue(null) ?? throw new InvalidOperationException(DebugCodeTestNames.Failure);
        Require(ReferenceEquals(profile, selected.GetValue(null)));

        object Read(string name) => profile.GetType().GetProperty(name, DebugCodeTestNames.Members)!.GetValue(profile)!;
        var entry = (MethodInfo)Read(DebugCodeTestNames.EntryProperty);
        var machine = (MethodInfo)Read(DebugCodeTestNames.MachineBodyProperty);
        Require(Read(DebugCodeTestNames.OwnerProperty).Equals(owner) && entry.DeclaringType == owner && entry.Name == DebugCodeTestNames.EntryMethod
            && machine.DeclaringType == entry.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType);
        Require(Read(DebugCodeTestNames.ModuleIdentityProperty).Equals(entry.Module.ModuleVersionId) && entry.Module == machine.Module
            && entry.Module.Assembly == owner.Assembly && owner.Assembly != typeof(ProcessRuntime).Assembly);
        Require(Read(DebugCodeTestNames.EntryHashProperty).Equals(Convert.ToHexString(SHA256.HashData(entry.GetMethodBody()!.GetILAsByteArray()!)))
            && Read(DebugCodeTestNames.MachineHashProperty).Equals(Convert.ToHexString(SHA256.HashData(machine.GetMethodBody()!.GetILAsByteArray()!))));
        Require(machine.DeclaringType!.GetFields(DebugCodeTestNames.Members).Any(field => field.FieldType.FullName == DebugCodeTestNames.RegisterState));

        return Task.CompletedTask;
    }

    internal static async Task Values()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeBootstrapDebugCode427.Register(runtime, registry);
            RuntimeBootstrapDebugCode427.Register(runtime, registry);
        });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var function = runtime.Functions.External(runtime, new(Term.A(DebugCodeTestNames.RuntimeModule), Term.A(DebugCodeTestNames.RuntimeSelf), 0));
            Term[] values = [Term.A(DebugCodeTestNames.InvalidValue), Nil.Value, Term.I(0), Term.I(-1), new Integer(System.Numerics.BigInteger.One << 130),
                new FloatTerm(1.25), new BitString(new byte[] { 1 }), Term.Tuple(), new MapTerm([]), context.Self,
                runtime.MakeReference(), function, Term.Tuple(Term.A(DebugCodeTestNames.RuntimeModule), Term.A(DebugCodeTestNames.RuntimeSelf), Term.I(0)),
                Term.Tuple(Term.A(DebugCodeTestNames.RuntimeModule), Term.A(DebugCodeTestNames.RuntimeSelf), Term.I(-1)), new Cons(Term.A(DebugCodeTestNames.PairKey), Term.A(DebugCodeTestNames.PairValue))];
            foreach (Term value in values)
                Require((await runtime.Modules.Call(
                    context,
                    DebugCodeTestNames.Module,
                    DebugCodeTestNames.Disassemble,
                    value
                )).Equals(Term.A(DebugCodeTestNames.FalseAtom)));
            Require((await runtime.Modules.Call(context, DebugCodeTestNames.Module, DebugCodeTestNames.Size)).Equals(Term.I(0)));

            return true;
        });
        Type native = typeof(ProcessRuntime).Assembly.GetType(DebugCodeTestNames.CaptureOwner, true)!;
        object?[] arguments = [runtime, DebugCodeTestNames.Module, DebugCodeTestNames.Disassemble, 1, null];
        Require((bool)native.GetMethod(DebugCodeTestNames.Capture, DebugCodeTestNames.Members)!.Invoke(null, arguments)!);
        var body = (ErlangFunction)arguments[4]!;
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        bool refused = false;
        try
        {
            await other.InvokeAsync(async context => await body(context, [Term.I(0)]));
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
    }
}
