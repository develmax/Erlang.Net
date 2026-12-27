namespace Erlang;

// Managed libraries that expose local funs through their public terms must
// publish their factories before the first binary_to_term/1 in a new VM.
internal interface IRuntimeManagedLocalFunctions
{
    void RegisterLocalFunctions(ProcessRuntime runtime, RuntimeManagedLibraryStage456 stage);
}
