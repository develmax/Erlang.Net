"""End-to-end LSP checks. Uses a disposable local workspace and the built server."""
import json
import subprocess
import tempfile
from pathlib import Path

server = Path(__file__).resolve().parents[1] / "src/Integration/Erlang.LanguageServer/bin/Release/net10.0/Erlang.LanguageServer.dll"


def call(method, **params):
    message = dict(jsonrpc="2.0", method=method, params=params)
    if "/did" not in method:
        message["id"] = 1
    raw = json.dumps(message, ensure_ascii=False).encode()
    proc.stdin.write(f"Content-Length: {len(raw)}\r\n\r\n".encode() + raw)
    proc.stdin.flush()
    if method == "exit":
        return
    size = int(proc.stdout.readline().split()[1])
    proc.stdout.readline()
    result = json.loads(proc.stdout.read(size))
    if "error" in result:
        raise ValueError(result["error"]["message"])
    return result.get("result", result.get("params"))


def position(text, marker, shift=0):
    before = text[:text.index(marker) + shift]
    return dict(line=before.count("\n"), character=len(before.split("\n")[-1].encode("utf-16-le")) // 2)


def run(root):
    header = root / "lib/defs/include/common.hrl"
    header.parent.mkdir(parents=True)
    header.write_text('-define(ACTIVE, true).\n-define(MOD, mathlib).\n-record(user,{name, score = 0}).\n')
    lib = root / "mathlib.erl"
    lib.write_text("-module(mathlib).\n-export([add/2]).\n-spec add(A,B) -> A.\nadd(A,B) -> A+B.\nadd(A) -> A.\n")
    main = root / "sample.erl"
    text = """-module(sample).
-include_lib("defs/include/common.hrl").
-include_lib("eunit/include/eunit.hrl").
-ifdef(ACTIVE).
run(X) -> ?MOD:add(X, #user{score=1}).
-else.
other(X) -> X.
-endif.
loop(0) -> 0;
loop(N) -> N + loop(N-1).
show(X) -> lists:map(fun(A) -> {A,A} end, X).
check(X) -> ?assertEqual(X,X).
"""
    main.write_text(text)
    call("initialize", rootUri=root.as_uri(), capabilities={})
    doc = dict(uri=main.as_uri())
    call("textDocument/didOpen", textDocument=dict(**doc, text=text))

    def query(method, marker, shift=0, **extra):
        return call("textDocument/" + method, textDocument=doc, position=position(text, marker, shift), **extra)

    def symbols():
        return [x["name"] for x in call("textDocument/documentSymbol", textDocument=doc)]

    assert "run/1" in symbols() and "other/1" not in symbols()
    assert query("definition", "MOD")[0]["uri"] == header.as_uri()
    assert query("definition", "add")[0]["uri"] == lib.as_uri()
    print("PASS include_lib, active forms and module macro navigation")
    assert {x["label"] for x in query("completion", "score")} == {"name", "score"}
    assert "user" in {x["label"] for x in query("completion", "user")}
    assert "assertEqual" in {x["label"] for x in query("completion", "assertEqual")}
    print("PASS record names, fields and bundled OTP header macros")
    assert "map(Fun, List1)" in query("hover", "map")["contents"]["value"]
    assert query("signatureHelp", "X).", 0)["activeParameter"] == 1
    assert any(x["label"] == "map/2" and "OTP-29.2.1" in x["documentation"] for x in query("completion", "map"))
    print("PASS OTP documentation, completion and nested signature")
    tokens = call("textDocument/semanticTokens/full", textDocument=doc)["data"]
    assert len(tokens) % 5 == 0 and {1, 2, 3, 4, 9} <= set(tokens[3::5])
    print("PASS semantic classification and inactive branch")
    changes = query("rename", "add", newName="plus")["changes"]
    assert len(changes[lib.as_uri()]) == 3 and len(changes[main.as_uri()]) == 1
    assert len(query("rename", "N)", newName="Count")["changes"][main.as_uri()]) == 3
    try:
        query("rename", "N)", newName="bad")
        raise AssertionError("invalid variable accepted")
    except ValueError:
        pass
    print("PASS scoped rename, export, spec, arity isolation and invalid identifier")
    before = call("erlang/indexStatus")["Parsed"]
    query("references", "add", context=dict(includeDeclaration=True))
    assert call("erlang/indexStatus")["Parsed"] == before
    call("textDocument/didOpen", textDocument=dict(uri=header.as_uri(), text="-record(user,{age})."))
    assert "other/1" in symbols() and "run/1" not in symbols()
    assert call("erlang/indexStatus")["Parsed"] == before + 2
    call("textDocument/didClose", textDocument=dict(uri=header.as_uri()))
    assert "run/1" in symbols()
    print("PASS cache reuse, unsaved header invalidation and close recovery")
    broken = '-module(sample).\r\n-export([start/1]).\r\n% 😀 UTF16\r\n'
    def change(*changes):
        return call("textDocument/didChange", textDocument=doc, contentChanges=list(changes))

    diag = change(dict(text=broken))
    assert any(x["code"] == "missing-export" for x in diag["diagnostics"])
    point = position(broken, "start")
    fixes = call("textDocument/codeAction", textDocument=doc, range=dict(start=point, end=point))
    edit = next(a for a in fixes if a["kind"] == "quickfix")["edit"]["changes"][main.as_uri()][0]
    assert "start(_Arg1)" in edit["newText"] and "erlang:error(not_implemented)" in edit["newText"]
    assert not change(dict(range=edit["range"], text=edit["newText"]))["diagnostics"]
    assert "start/1" in symbols()
    print("PASS exported function diagnostic, apply stub and revalidate")
    pos = position(broken, "UTF16")
    assert pos["character"] == 5
    change(dict(range=dict(start=pos, end=pos), text="\r\nmore() -> ok.\r\n% "))
    assert "more/0" in symbols() and "start/1" in symbols()
    print("PASS UTF-16 ranged update after astral character and CRLF")
    change(dict(text='-module(sample).\nrun(X) -> foo:call(X).\n'))
    import time
    new = root / "foo.erl"
    new.write_text("-module(foo).\n-export([call/1]).\ncall(X) -> X.\n")
    def locate():
        return call("textDocument/definition", textDocument=doc, position=dict(line=1, character=14))
    for _ in range(50):
        if locate():
            break
        time.sleep(.05)
    assert locate()[0]["uri"] == new.as_uri()
    new.unlink()
    for _ in range(50):
        if not locate():
            break
        time.sleep(.05)
    assert not locate()
    print("PASS external file creation and deletion")
    text = """-module(sample).
-if(?OTP_RELEASE >= 30).
future() -> false.
-elif(?OTP_RELEASE >= 29).
active(X,Y) -> F = fun(X) -> {X,Y} end, {F(X),Y}.
-else.
past() -> true.
-endif.
"""
    change(dict(text=text))
    assert symbols() == ["active/2"]
    def columns(marker, shift):
        edits = query("rename", marker, shift, newName="Fresh")["changes"][main.as_uri()]
        return sorted(e["range"]["start"]["character"] for e in edits)
    line = text.splitlines()[4]
    assert columns("active", 7) == [line.index("X"), line.rindex("X")]
    assert columns("fun(", 4) == [line.index("fun(") + 4, line.index("{X") + 1]
    assert len(columns("active", 9)) == 3
    print("PASS OTP_RELEASE elif, fun parameter shadowing and captured outer variables")
    text = '-module(sample).\nstart() -> gen_server:start_link(name, mod, [], []).\n'
    change(dict(text=text))
    help = query("signatureHelp", "mod,")
    assert any(s["label"] == "gen_server:start_link(ServerName, Module, Args, Options)" for s in help["signatures"])
    print("PASS typed multiline OTP spec with nested terms")
    symbols_found = call("workspace/symbol", query="mathlib:add/2")
    assert len(symbols_found) == 1 and symbols_found[0]["location"]["uri"] == lib.as_uri()
    print("PASS workspace symbol lookup with module and arity")
    text = """-module(sample).
-import(mathlib, [add/2]).
run(X, Y) -> {add(X,Y), fun mathlib:add/2}.
"""
    change(dict(text=text))
    changes = query("rename", "add", newName="plus")["changes"]
    assert len(changes[main.as_uri()]) == 3
    assert len(changes[lib.as_uri()]) == 3
    text = text.replace("add(X,Y)", "other(X,Y)")
    change(dict(text=text))
    changes = query("rename", "add", newName="plus")["changes"]
    assert len(changes[main.as_uri()]) == 2
    print("PASS import, implicit fun reference and removal of stale call from reverse index")
    try:
        query("rename", "X,", newName="Y")
        raise AssertionError("capture accepted")
    except ValueError:
        pass
    call("textDocument/didOpen", textDocument=dict(uri=lib.as_uri(), text=lib.read_text()+"plus(A,B) -> A+B.\n"))
    try:
        query("rename", "add", newName="plus")
        raise AssertionError("function name collision accepted")
    except ValueError:
        pass
    call("textDocument/didClose", textDocument=dict(uri=lib.as_uri()))
    print("PASS refusal of variable capture and unsaved function collision")
    text = """-module(sample).
-include("inner.hrl").
run(X) -> #local{value=X}.
"""
    inner = root / "inner.hrl"
    inner.write_text('-include("inner.hrl").\n-record(local,{value}).\n')
    change(dict(text=text))
    assert query("definition", "local")[0]["uri"] == inner.as_uri()
    assert any(x["label"] == "value" for x in query("completion", "value"))
    print("PASS bounded recursive include and local record navigation")
    text = '-module(sample).\nhello(A) -> A. % lists:map\n'
    change(dict(text=text))
    block = call("textDocument/semanticTokens/range", textDocument=doc,
                 range=dict(start=dict(line=1, character=0), end=dict(line=1, character=100)))
    assert block["data"][0] == 1 and block["data"][-2] == 9
    assert not query("definition", "map")
    print("PASS semantic range starts at document-relative line and skips calls in comments")
    # Index a separate root at startup in real clients. Here discovery is asynchronous
    # because files arrive after initialize. Wait for the sentinel via watched changes.
    group = root / "batch"
    group.mkdir()
    for index in range(250):
        (group / f"unit{index}.erl").write_text(f"-module(unit{index}).\nvalue() -> mathlib:add({index},1).\n")
    text = "-module(sample).\nstart() -> mathlib:add(0,1).\n"
    change(dict(text=text))
    for _ in range(100):
        refs = query("references", "add", context=dict(includeDeclaration=False))
        if len(refs) >= 253:
            break
        time.sleep(.05)
    assert len(refs) == 253, len(refs)  # 250 modules, current call, export and spec
    count = call("erlang/indexStatus")["Parsed"]
    assert len(query("references", "add", context=dict(includeDeclaration=False))) == len(refs)
    assert call("erlang/indexStatus")["Parsed"] == count
    unit = group / "unit123.erl"
    call("textDocument/didOpen", textDocument=dict(uri=unit.as_uri(), text="-module(unit123).\nvalue() -> ok.\n"))
    assert len(query("references", "add", context=dict(includeDeclaration=False))) == len(refs) - 1
    assert call("erlang/indexStatus")["Parsed"] == count + 1
    print("PASS 250-module reference lookup, zero repeat parses and one invalidated module")
    call("shutdown")
    call("exit")
    assert proc.wait(timeout=5) == 0


with tempfile.TemporaryDirectory(prefix="Erlang language ") as folder:
    with subprocess.Popen(["dotnet", str(server)], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as proc:
        try:
            run(Path(folder))
        finally:
            if proc.poll() is None:
                proc.kill()
