# Part 2600 - Rebar3 builds on Windows

Validation adapter 587c024a9519b66a91887ffded3c82482ce31e34 on 230f3f47f37e3d1881a267a8880f6205d732ece6. Windows OTP 29.1.1, ad05823719d77c8faee87348ea39513d4e2f99c5, ERTS 17.1, compiler 10.0.6. SDK 10.0.400. The C# compiler DLL SHA-256 was 197D5C3AF0F696B7DF5947098C4E39B8FACE8D81518DBD8EE859EF9E8B163A05. The validation driver hash was 13D2D35BBDC6D83F1745CE9E8489A123F7C852AD4E8B457873EC468558DC9962.

## Inputs and execution

Use trusted sources in a fresh workspace. Install [Rebar3](https://github.com/erlang/rebar3/tree/3.28.1) 3.28.1 escript SHA-256 E4946E0906C5116DC2FABF80EA4831ADAB69137B43C8AA1AED719D2E91093122. Unpack contents.tar.gz from [Cowboy 2.13.0](https://repo.hex.pm/tarballs/cowboy-2.13.0.tar) archive SHA-256 E724D3A70995025D654C1992C7B11DBFEA95205C047D86FF9BF1CDA92DDC5614 into cowboy. Use [JSX 3.1.0](https://github.com/talentdeficit/jsx/tree/bb9b3e570a7efe331eed0900c3a5188043a850d7) in jsx. The [lock](rebar.lock) records the Git dependencies resolved by Cowboy. Use independent Rebar cache and global config directories. Set ERL_FLAGS to +S 2:2 +A 2.

1. In each project run escript REBAR3 compile under the pinned installation. Save every ebin as ORACLE/PROJECT/default/APP. Run escript REBAR3 clean --all. Verify that the default trees contain zero BEAM files. Keep source paths unchanged because OTP records the paths.
2. Build [the adapter](../../../tools/Validation/Erlang.RebarComparison/) with dotnet build -m:1 and compile erlang_net_compiler.erl using erlc -o HOOK. Set ERLANG_NET_DOTNET to the absolute dotnet executable, ERLANG_NET_DRIVER to the adapter DLL and ERLANG_NET_TRACE to a fresh directory outside the project. Append the following arguments to ERL_FLAGS for candidate runs only.

       -pa HOOK -rebar compilers [rebar_compiler_xrl,rebar_compiler_yrl,rebar_compiler_mib,erlang_net_compiler]

3. Run escript REBAR3 compile again. Rebar3 supplies real graph ordering, dependency retrieval, EPP dependency discovery, code paths, compiler settings and app packaging. The callback delegates each Erlang source to CodeGeneration.CompileBeamFile. The oracle directory is never passed to the adapter. Confirm one callback per target. The [initial driver failure](jsx1.txt) preceded a successful driver build after correcting the C# tuple type and member names.
4. In jsx run escript REBAR3 eunit without the hook, retain the test ebin as ORACLE/jsx/test/jsx and run escript REBAR3 as test clean. Verify zero remaining test beams before running eunit with the hook. The profile adds EUNIT and TEST, OTP eunit.hrl and eunit_autoexport.
5. Run Compare.ps1 -Requests TRACE -Oracle ORACLE -Output FRESH_JSON. Compare app files separately. Use erl -noshell -eval with [check.eval](check.eval) and -extra ROOT for each staged PROJECT/PROFILE/APP tree. Run [smoke.eval](smoke.eval) from a writable scratch directory with the four default application directories on -pa in fresh ERTS instances.

## Results

[Whole files](files.json) matched for Cowboy 28/28, Cowlib 2.14.0 25/25, Ranch 1.8.1 14/14, JSX default 9/9 and JSX test 9/9. Equal 85, Different 0, Unsupported 0, SourceRejected 0. The 85 builds represent 76 distinct modules. All four default app files matched. This is the first paired measurement of this graph. No prior comparable gain or loss count. The candidate callbacks ran between 05:35 and 05:39 Moscow time on 2026-12-18.

Both [disassemblies](instructions.txt) yielded identical function digests across 2,593 functions and 156,577 instructions. All 85 images loaded and returned their module identity. Both [OTP](otp-http.log) and [candidate](candidate-http.log) served JSX JSON over Cowboy on loopback using Ranch, Cowlib, OTP crypto and the inets HTTP client. The negative route returned 404.

[OTP EUnit](jsx-test.txt) and [candidate EUnit](jsx-candidate-test.txt) both exited 1 with the same 2 failures in 8,326 cases. Standalone EUnit on the OTP images confirmed 8,324 passed, zero skipped. JSX expects positive zero for negative zero in two decoder assertions. OTP returned {false,true,-0.0} for {0.0 =:= -0.0, 0.0 == -0.0, list_to_float("-0.0")}. No compiler divergence or test change.

The adapter exercises trusted debug_info profiles and the observed options. It does not implement every Rebar option or diagnostic, incremental build behavior, arbitrary plugins or general project support. Execution used native ERTS. This is separate from the full project gate and the uncached Windows release corpus.
