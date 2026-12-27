"""Verify all normal distribution and jump constants against the immutable OTP source."""
from pathlib import Path
import re
from sys import argv

source = Path("src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/rand.erl")
path = Path("src/Otp/Managed/Erlang.Otp.Stdlib/Random/RandTables.cs")
lines = source.read_text(encoding="utf-8").splitlines()
def block(first,last):
    return " ".join(lines[first-1:last])
def hexwords(first,last):
    return ["0x"+s.lower()+"UL" for s in re.findall(r"16#([0-9a-fA-F]+)",block(first,last))]
def group(words, width):
    return ",\n".join("        "+", ".join(words[i:i+width]) for i in range(0,len(words),width))
kiwi = [f"({k}L, {w})" for k,w in re.findall(r"\{(\d+),([0-9.e+-]+)\}",block(3506,3633))]
fi = re.findall(r"[0-9]\.[0-9]+e[+-]\d+",block(3637,3724))
columns = [("KiWi", "(long Limit, double Width)", kiwi, 2, 256),
           ("Fi", "double", fi, 3, 256),
           ("XorShift", "ulong", hexwords(2554,2572), 3, 18),
           ("Rotate512", "ulong", hexwords(2765,2772), 4, 16),
           ("Rotate20", "ulong", hexwords(2780,2787), 4, 16)]
output = """// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
// Generator constants from normal_kiwi/1, normal_fi/1, exs1024_jump/1 and the two exro928 polynomials.
namespace Erlang;

internal static class RandTables
{
"""
for name,kind,values,width,count in columns:
    if len(values)!=count: raise SystemExit(f"Wrong number of {name} entries: {len(values)}")
    output+=f"    internal static readonly {kind}[] {name} =\n    [\n{group(values,width)}\n    ];\n\n"
output=output.rstrip()+"\n}\n"
if argv[1:] == ["--write"]:
    path.write_text(output,encoding="utf-8",newline="\n")
elif re.sub(r"\s+", "",output) != re.sub(r"\s+","",path.read_text(encoding="utf-8")):
    raise SystemExit("The constants differ from the tagged OTP source")
print("Verified 256 pairs, 256 densities and 50 jump words.")
