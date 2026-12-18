# Part 2597 focused compiler evidence

Source commit `d444da118a2e22022859650bbd7e912d650fc029` on parent `28926407a06ca6a9f2509a5a3637e763e1a9e098`. Debug binaries built before the local commit with SDK 10.0.400 and runtime 10.0.11. See [hashes, inputs, diagnostics and executable checks](comparison.json), [targeted regression](focused.json) and [source admission](admission.json).

## Method

For each isolated schema, run OTP 29.1.1 asn1ct:compile with [ber,noobj,{outdir,"."},{i,"inc"}], then compile:file with [binary,deterministic]. Run Erlang.BeamCorpus --generate-asn1 Schema.asn1 out ber -I inc, then Erlang.Tool compile-beam Schema.erl Schema.beam under out. The private tool copy uses the same compiler assembly as BeamCorpus. Two parallel workers compare complete files. No compilation-result cache. Use the source strings in the report and the Large fixture from [the regression](../../../tests/Erlang.Tests/Compiler/Beam/BeamReleaseInputChecks.cs).

Consumer receives only Large.asn1db in inc. OTP imports the managed database and the managed compiler imports the OTP database. Verify both databases with ets:file2tab/2 and compare sorted rows. Runtime-specific ETS owners, IDs and iteration order may differ. Run each generated BEAM in a separate pinned ERTS process and compare the external term encoding of the encoded bytes and decoded values. This does not measure managed runtime decoding or a separate instruction comparison.

## Results

Five equal whole BEAM files, zero different, unsupported or rejected. Nine equal Erlang source and header files, five equal sets of database rows, ten paired codec cases. The preceding integrated working build on the same parent completed four files. Consumer first [timed out](failures/timeout.txt) and then [overflowed the stack](failures/stack.log) in beam_z. The fix added one match and lost none. The earlier working build is not a standalone Git commit. Also preserved [missing lists:prefix/2](failures/prefix.log) and [failed database import](failures/import.log).

The seven database controls are separate. Unclosed files, older versions and truncated unrelated final records succeeded. A future version and two damaged size digests rejected the dependent imports. The two damaged files have different ETS row orders. Compare errors against OTP using identical bytes in each pair. The release corpus, full project gate and readiness refresh are pending for the connected package.
