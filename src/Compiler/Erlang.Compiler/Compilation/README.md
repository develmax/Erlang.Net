# Compiler source layout

Start with [CodeGeneration](CodeGeneration.cs). The direct BEAM path preprocesses and parses Erlang source, resolves its build options, rewrites the function bodies and calls [BeamModuleCompiler.Emit](BeamModuleCompiler.cs). The same public entry class also supports a separate generated C# path.

## Where to make a change

| Responsibility | Location |
| --- | --- |
| Source files, include resolution, build options and compiler passes supplied as source | [Source](Source/) |
| Name resolution, lexical scopes, valid calls and expression bindings | [Binding](Binding/) |
| Predefined functions, auto-imports and names for generated source | [Generated](Generated/) |
| Closed source constants and their storage | [Literals](Literals/) |
| Source transformations and generated abstract forms | [Transforms](Transforms/) |
| Reachability, control flow, frame placement, value liveness and type facts | [Analysis](Analysis/) |
| Selecting and emitting instructions from expressions, clauses and patterns | [Emission](Emission/) |
| Inlining, simplification and rewriting existing instructions | [Optimization](Optimization/) |
| Reading assembly terms, compact encodings, final tables and BEAM containers | [Assembly](Assembly/) |
| Release information, abstract code, debug data and documentation | [Metadata](Metadata/) |
| Compiler exceptions, messages and diagnostic identifiers | [Diagnostics](Diagnostics/) |
| Assembly-level attributes for the compiler test harness | [Properties](Properties/) |

## Following the direct emitter

1. [GeneralEmitter](Emission/BeamModuleCompiler.GeneralEmitter.cs) plans functions and chooses how to emit their bodies. [Lowering](Emission/BeamModuleCompiler.Lowering.cs) handles clause and expression lowering. Start with the Erlang operation, such as [calls](Emission/Calls/), [closures](Emission/Closures/), [guards](Emission/Guards/), [binary matching](Emission/Binary/Matching/), [receive](Emission/Receive/) or [list comprehensions](Emission/Lists/Comprehensions/).
2. A frame change can involve the [analysis](Analysis/Frames/), the [initial instructions](Emission/Frames/) and the later [frame](Optimization/Frames/) and [register](Optimization/Registers/) rewrites. Trace the first incorrect decision. A larger final frame alone does not identify the faulty pass.
3. [EmitCode](BeamModuleCompiler.cs) determines the actual pass order. [BeamContainerWriter](Assembly/BeamContainerWriter.cs) assembles the computed chunks. Directory order has no role in pass scheduling.

The files named `BeamModuleCompiler.*.cs` implement one partial C# class. Many also extend its nested emitters. Their directory describes the primary responsibility of the code. File names, namespaces and assembly identity remain independent of this navigation structure.

## Adding compiler logic

- Prefer an existing analysis or transformation that expresses the OTP rule. Establish its applicability, failure edges, evaluation order and type or lifetime evidence. Reuse a shared helper across patterns whenever the proof is the same.
- Keep source-specific build options in the build profile. Rules for generated constructs, such as [wx calls](Emission/Wx/), must verify the relevant structure and semantics. Do not dispatch on a corpus module's identity or the expected output.
- Keep reference images in the validation path. Include positive and negative fixtures, a renamed or varied input and previously matching controls. Measure behavior, instructions and complete files separately.
- Place a new partial file beside the operation it implements. The SDK includes subdirectories automatically. Keep source-plan paths and evidence bindings current when a file moves.
