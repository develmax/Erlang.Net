using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;

namespace Erlang.Tests;

internal static class NifAdmissionAccess
{
    private static readonly Assembly Runtime = typeof(ProcessRuntime).Assembly;
    private static readonly Type Gate = Runtime.GetType(NifAdmissionNames.GateType, true)!;
    private static readonly Type Permit = Runtime.GetType(NifAdmissionNames.PermitType, true)!;
    private static readonly object Sync = Gate.GetField(NifAdmissionNames.Gate, NifAdmissionNames.Statics)!.GetValue(null)!;
    private static readonly FieldInfo Active = Gate.GetFields(NifAdmissionNames.Statics).Single(field => field.FieldType == Permit);

    internal static ProcessContext? Actor => (ProcessContext?)Runtime.GetType(NifAdmissionNames.TurnType, true)!
        .GetProperty(NifAdmissionNames.CurrentActor, NifAdmissionNames.Statics)!.GetValue(null);

    internal static object? Owner()
    {
        lock (Sync) return Active.GetValue(null);
    }

    internal static string State(object permit)
    {
        lock (Sync) return permit.GetType().GetField(NifAdmissionNames.State, NifAdmissionNames.Members)!.GetValue(permit)!.ToString()!;
    }

    internal static int Waiting => (int)Gate.GetProperty(NifAdmissionNames.Waiting, NifAdmissionNames.Statics)!.GetValue(null)!;

    internal static NifAdmissionAwaiter Acquire(CancellationToken cancellation, Action result)
    {
        MethodInfo method = Gate.GetMethod(NifAdmissionNames.Acquire, NifAdmissionNames.Statics)!;
        var adapter = new NifAdmissionAwaiter(method.ReturnType, result);
        object?[] arguments = [cancellation];
        adapter.Bind(Invoke(method, null, arguments)!);

        return adapter;
    }

    internal static NifAdmissionAwaiter Barrier(
        ProcessContext context,
        Action result,
        Action? registered = null
    )
    {
        MethodInfo method = typeof(ProcessRuntime).GetMethod(NifAdmissionNames.AcquireBarrier, NifAdmissionNames.Members)!;
        var adapter = new NifAdmissionAwaiter(method.ReturnType, result, registered);
        object?[] arguments = [context];
        adapter.Bind(Invoke(method, context.Runtime, arguments)!);

        return adapter;
    }

    internal static Task Ready(NifAdmissionAwaiter admission)
        => (Task)admission.Raw.GetType().GetField(NifAdmissionNames.Ready, NifAdmissionNames.Members)!.GetValue(admission.Raw)!;

    // Preallocate the scope box and compiled store BEFORE acquiring any permit.
    // The box receives only the genuine returned Scope, never invented fields.
    internal static (object Box, Action<object, object> Enter) PrepareScope()
    {
        MethodInfo enter = Permit.GetMethod(NifAdmissionNames.EnterScope, NifAdmissionNames.Members)!;
        Type scope = enter.ReturnType;
        object box = Activator.CreateInstance(scope)!;
        var method = new DynamicMethod(
            NifAdmissionNames.ScopeWriter,
            typeof(void),
            [typeof(object), typeof(object)],
            typeof(ProcessRuntime).Module,
            true
        );
        ILGenerator code = method.GetILGenerator();
        code.Emit(OpCodes.Ldarg_1);
        code.Emit(OpCodes.Unbox, scope);
        code.Emit(OpCodes.Ldarg_0);
        code.Emit(OpCodes.Castclass, Permit);
        code.Emit(OpCodes.Call, enter);
        code.Emit(OpCodes.Stobj, scope);
        code.Emit(OpCodes.Ret);

        return (box, method.CreateDelegate<Action<object, object>>());
    }

    private static object? Invoke(MethodInfo method, object? target, object?[] arguments)
    {
        try
        {
            return method.Invoke(target, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } failure)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
            throw;
        }
    }
}
