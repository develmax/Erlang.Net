# Integer conversion in BEAM fconv

The [original scheduler image](../scheduler/README.md) exposes an observable rounding error. With one normal row starting at zero, let its active increment be `2^120 + 19` and its elapsed increment `2^120 - 17`. The OTP reference yields exactly `1.0`. Before this correction the BEAM engine on .NET returned `1.0000000000000002`. The same difference affected the total and weighted entries. The original observation is retained in `artifacts/schedmodule/run2O.log`.

## Decision and source

[The instruction](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/emu/float_instrs.tab#L38-L54) accepts small integers, bignums and floats. The [x86 implementation](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/jit/x86/instr_float.cpp#L113-L207) and the interpreter use [big_to_double](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/big.c#L2412-L2534). Integer conversion rounds to the nearest representable value with ties to even. Values wider than 1024 bits and any carry into an infinite value raise `badarith`. Non-numbers also fail. The previous `BigInteger` cast lost low bits before the final rounding decision.

The existing `Erlang.Terms` method `Integer.TryToDouble` already handles these rules and reads either a portable or process-owned integer. `BeamCollectionExecution.ToFloat` now uses this implementation. The float and non-number branches retain their behavior. This change adds no library, toolchain or native dependency. It is isolated to the original BEAM execution path.

## Evidence

* The [Erlang input](float_conversion.erl) is compiled afresh. The [oracle](oracle.escript) disassembles both exported functions to require one `fconv` for `convert/1` and two for `ratio/2`. It executes 543 unary inputs and 22 pairs, including both signs, half-way neighbors, carry into the next binade, normal and subnormal inputs, signed zero, overflow on either side, invalid terms and the scheduler regression. Failures use the entire monitored guest stack.
* Before the correction, `artifacts/fconv/before.log` and `before.etf` record 259 mismatches. There were 251 unequal values and eight missed arithmetic errors. The old interpreter SHA-256 was `60820E3C31674E64FC4BF814B234E1ABF64081936C53342424EFF8AC8E9E5CC3`. The failing ETF SHA-256 was `A2799E32AF90AAFEBDD2AEEBA6AD4F363F87548101C9B03404A30D210780520C`.
* With the same compiled caller, the fixed interpreter `DB22F24E88EECB84ECA1D8267BF0BD1E98411271D86E6042AD12273B56573795` produced all 565 expected results, including 32 complete `badarith` stacks. Both OTP and .NET ETF SHA-256 values were `A9E72AD1049CEC013279015DFB775350EDFBECBB97738331896312C611C168F3`. These hashes identify the initial focused comparison. Compiling in a different directory changes the image and source paths in captured error frames.
* The separate Release replay in `artifacts/beam-fconv-46a1sbi5/matrix.json` passed both worker counts. Matrix SHA-256 is `9B1F05246123ADBDCB3F9C2ED1398E25B19B55CA0FEF0FA67A03408CE3406952`. The independent [OTP verifier](verify.escript) checks all decoded rows. The three new permanent tests use synthetic BEAM images, including the original paired conversions followed by `fdiv`. The focused Release dependency run passed 66 of 66 cases.

See [integration and replay](../INTEGRATION.md). The observed matches apply to these inputs and the pinned runtime. They do not establish full floating arithmetic, compiler output or register-liveness equivalence.

The Debug matrix in `artifacts/beam-fconv-rg4hprbn/matrix.json` passed the same 565 calls at each worker count, including all 32 guest errors. Matrix SHA-256 is `3E8615216595A942577F069BCF613E4B9E3F2009C52CF4AB9B259F4E6F1B0A3D`.
