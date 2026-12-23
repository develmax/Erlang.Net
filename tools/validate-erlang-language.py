"""End-to-end LSP checks. Uses a disposable local workspace and the built server."""
import argparse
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
    api = root / "api.erl"
    api.write_text("-module(api).\n-export([load/1]).\n-spec load(integer()) -> atom().\nload(_) -> ok.\n")
    schema = root / "schema.erl"
    schema.write_text("-module(schema).\n-export_type([value/0,secret/0]).\n-type value() :: integer().\n-opaque secret() :: atom().\n")
    contract = root / "contract.erl"
    contract.write_text("-module(contract).\n-callback get(integer()) -> atom().\n"
                        "-callback reset() -> ok.\n-optional_callbacks([reset/0]).\n")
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
    def codes(report):
        return [d["code"] for d in report["diagnostics"]]

    def actions(marker):
        point = position(text, marker)
        return call("textDocument/codeAction", textDocument=doc, range=dict(start=point, end=point))

    def apply_action(marker, title):
        action = next(a for a in actions(marker) if a["title"] == title)
        edits = action["edit"]["changes"][main.as_uri()]
        return change(*(dict(range=e["range"], text=e["newText"]) for e in reversed(edits)))

    text = """-module(sample).
-export([run/1]).
-define(PAIR(X), {ok,X}).
-define(A, 6).
-if((?A * 7) =:= 42).
-type result(T) :: {ok,T} | error.
-spec run(atom()) -> result(integer()).
run(Value) -> ?PAIR(no).
-else.
broken() -> does_not_exist().
-endif.
"""
    result = change(dict(text=text))
    assert set(codes(result)) == {"unused_var", "return-type"}, result
    assert "broken/0" not in symbols()
    assert "atom()" in query("hover", "Value")["contents"]["value"]
    assert "unused_var" not in codes(apply_action("Value", "Mark Value as unused"))
    print("PASS compiler EPP arithmetic condition, parameter macro, generic union, hover and unused variable edit")

    text = '-module(sample).\n-export([go/0]).\ngo() -> ?UNKNOWN.\n'
    result = change(dict(text=text))
    assert codes(result).count("undefined") == 1, result
    assert next(d for d in result["diagnostics"] if d["code"] == "undefined")["range"]["start"]["line"] == 2
    assert "include" in codes(change(dict(text='-module(sample).\n-include("missing.hrl").\n')))
    print("PASS EPP macro and include diagnostics with locations and no duplicate error")

    text = '-module(sample).\n-behaviour(gen_server).\n'
    diagnostics = change(dict(text=text))
    assert codes(diagnostics) == ["missing-callback"] * 3, diagnostics
    assert not codes(apply_action("behaviour", "Implement gen_server callbacks"))
    assert "handle_call/3" in symbols() and "terminate/2" not in symbols()
    print("PASS gen_server required and optional callbacks, create, export and relint")

    text = """-module(sample).
-behaviour(contract).
-spec get(integer()) -> integer().
get(X) -> X.
"""
    result = change(dict(text=text))
    assert "callback-type" in codes(result) and codes(result).count("missing-callback") == 1, result
    result = apply_action("behaviour", "Export contract callbacks")
    assert "missing-callback" not in codes(result) and "callback-type" in codes(result), result
    call("textDocument/didOpen", textDocument=dict(uri=contract.as_uri(), text="-module(contract).\n-callback get(integer()) -> integer().\n"))
    assert "callback-type" not in codes(change(dict(text=text)))
    call("textDocument/didClose", textDocument=dict(uri=contract.as_uri()))
    print("PASS user behaviour, contract mismatch, export-only action and unsaved contract")

    text = """-module(sample).
-export([run/0]).
-opaque id() :: integer().
-export_type([id/0]).
-spec accept(id()) -> ok.
accept(_) -> ok.
run() -> accept(bad).
"""
    assert "argument-type" in codes(change(dict(text=text)))
    assert "argument-type" not in codes(change(dict(text=text.replace("accept(bad)", "accept(42)"))))
    assert "undefined_type" in codes(change(dict(text=text.replace("accept(id())", "accept(absent())"))))
    print("PASS opaque type, bad argument, valid argument and undefined type")

    text = "-module(sample).\n-export([start/0]).\nstart() -> api:load(bad).\n"
    assert "argument-type" in codes(change(dict(text=text)))
    print("PASS remote spec analysis from another workspace module")

    for expression, marker, count in [
        ("case X of {ok,Y} -> Y; {error,Y} -> Y end", "Y}", 2),
        ("case X of a -> Y = 1; b -> Y = 2 end, Y", "Y =", 3),
        ("receive {msg,Y} -> Y after 100 -> X end", "Y}", 2),
        ("try X of {ok,Y} -> Y catch _:Y -> Y end", "Y}", 2),
        ("[X*2 || X <- X]", "X*", 2),
    ]:
        text = "-module(sample).\n-export([run/1]).\nrun(X) -> " + expression + ".\n"
        result = change(dict(text=text))
        assert not [d for d in result["diagnostics"] if d["severity"] == 1], result
        assert len(query("rename", marker, newName="Fresh")["changes"][main.as_uri()]) == count, expression
    print("PASS case branch isolation and joining, receive, try/catch and comprehension bindings")
    text = "-module(sample).\n-define(INVOKE, local()).\n-export([run/0]).\nrun() -> ?INVOKE.\nlocal() -> ok.\n"
    change(dict(text=text))
    try:
        query("rename", "local() ->", newName="modified")
        raise AssertionError("rename would leave a macro reference")
    except ValueError:
        pass
    print("PASS macro-generated reference prevents partial function rename")
    text = "-module(sample).\n-export([f/0]).\n-spec f() -> schema:value().\nf() -> bad.\n"
    assert "return-type" in codes(change(dict(text=text)))
    assert "return-type" not in codes(change(dict(text=text.replace("value()", "secret()").replace("bad.", "42."))))
    print("PASS exported remote alias resolution and opaque boundary")

    text = "-module(sample).\n-export([f/0]).\n-spec f() -> [integer()].\nf() -> [bad].\n"
    assert "return-type" in codes(change(dict(text=text)))
    assert "return-type" not in codes(change(dict(text=text.replace("[bad]", "[40+2]"))))
    print("PASS list element and arithmetic typing")

    text = '-module(sample).\n-export([run/0]).\n-include("body.hrl").\nrun() -> from_header().\n'
    body = root / "body.hrl"
    body.write_text("-define(VALUE,42).\nfrom_header() -> ?VALUE.\n")
    assert not codes(change(dict(text=text)))
    location = query("definition", "from_header")[0]
    assert location["uri"] == body.as_uri() and location["range"]["start"]["line"] == 1, location
    print("PASS expanded header function definition and line mapping")

    if options.erlc:
        import re
        catalog = json.loads((server.parent / "otp.behaviours.json").read_bytes())
        inventory = json.loads((Path(__file__).resolve().parents[1] / "docs/otp-inventory.json").read_bytes())
        expected = {mod["Name"] for mod in inventory["Modules"] if mod["Callbacks"]}
        assert set(catalog) == expected
        assert all(re.fullmatch("[a-z][A-Za-z0-9_]*", name) for name in expected)
        # Only the installed OTP modules are consulted. Never load any project code.
        with tempfile.TemporaryDirectory(prefix="OTP contracts ") as isolated:
            check = Path(isolated) / "contracts.erl"
            check.write_text("""-module(contracts).
-export([run/0]).
run() ->
  lists:foreach(fun(M) ->
    Required = M:behaviour_info(callbacks) -- M:behaviour_info(optional_callbacks),
    io:format("~s ~s~n", [M, lists:join(",", [io_lib:format("~s/~p", [N,A]) || {N,A} <- Required])])
  end, [""" + ",".join(sorted(expected)) + "]).\n")
            subprocess.run([options.erlc, check.name], cwd=isolated, check=True, timeout=30)
            erl = Path(options.erlc).resolve().with_name("erl" + Path(options.erlc).suffix)
            result = subprocess.run([str(erl), "-noshell", "-s", "contracts", "run", "-s", "init", "stop"],
                                    cwd=isolated, check=True, stdout=subprocess.PIPE, timeout=45, text=True)
            rows = result.stdout.splitlines()
            assert len(rows) == len(expected)
            for row in rows:
                module, _, required = row.partition(" ")
                names = {f"{fn['Name']}/{fn['Arity']}" for fn in catalog[module]}
                assert set(required.split(",")) - {""} == names, module
            print(f"PASS original OTP behaviour_info required callbacks: {len(rows)} modules, {sum(map(len, catalog.values()))} callbacks")

        def compile_with_otp(source, success):
            main.write_text(source)
            result = subprocess.run([options.erlc, "-Werror", "sample.erl"], cwd=root,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=30)
            assert (result.returncode == 0) == success, result.stdout

        compile_with_otp(text, True)
        text = "-module(sample).\n-behaviour(gen_server).\n"
        compile_with_otp(text, False)
        change(dict(text=text))
        edits = next(a for a in actions("behaviour") if a["title"] == "Implement gen_server callbacks")["edit"]["changes"][main.as_uri()]
        def absolute(source, point):
            return sum(len(x) for x in source.splitlines(keepends=True)[:point["line"]]) + point["character"]

        def edited(source, edits):
            for e in sorted(edits, key=lambda e: absolute(source, e["range"]["start"]), reverse=True):
                source = source[:absolute(source, e["range"]["start"])] + e["newText"] + source[absolute(source, e["range"]["end"]):]
            return source

        compile_with_otp(edited(text, edits), True)
        print("PASS OTP erlc -Werror accepts header module and repaired gen_server, rejects incomplete behaviour")
        text = "-module(sample).\n-export([run/1]).\nrun(X) -> case X of {ok,Y} -> Y; {error,Y} -> Y end.\n"
        change(dict(text=text))
        edits = query("rename", "Y}", newName="Value")["changes"][main.as_uri()]
        compile_with_otp(edited(text, edits), True)
        print("PASS OTP erlc -Werror accepts branch rename")

    base = "-module(sample).\n-export([run/0]).\n"
    leaf = root / "leaf.erl"
    mid = root / "middle.erl"
    original = "-module(leaf).\n-export([fetch/0, accept/1]).\nfetch() -> {ok,bad}.\naccept(X) when is_integer(X) -> X+1.\n"
    call("textDocument/didOpen", textDocument=dict(uri=leaf.as_uri(), text=original))
    call("textDocument/didOpen", textDocument=dict(uri=mid.as_uri(), text="-module(middle).\n-export([read/0]).\nread() -> {ok,X} = leaf:fetch(), X.\n"))
    text = base + "run() -> leaf:accept(middle:read()).\n"
    assert codes(change(dict(text=text))) == ["impossible-call"]
    text = base + "-spec run() -> integer().\nrun() -> middle:read().\n"
    assert codes(change(dict(text=text))) == ["return-type"]
    call("textDocument/didChange", textDocument=dict(uri=leaf.as_uri()), contentChanges=[dict(text=original.replace("bad", "1"))])
    assert codes(change(dict(text=text))) == []
    print("PASS transitive unsaved result and guard domain without specs, edit clears diagnostic")
    for body, expected in [
        ("run() -> {ok,X} = {error,1}, X.", ["impossible-match", "unreachable-expression"]),
        ("run() -> case middle:read() of X when is_atom(X) -> a; _ -> b end.", ["impossible-guard"]),
        ("run() -> case middle:read() of bad -> a; _ -> b end.", ["unreachable-clause"]),
        ("run() -> case external:get() of bad -> a; _ -> b end.", []),
        ("run() -> f(bad).\nf(X) when is_integer(X); is_atom(X) -> X.", []),
        ("run() -> f(1).\n-spec f(integer()) -> atom().\nf(X) when is_atom(X) -> X.", ["contract-domain"]),
        ("run() -> f(bad).\n-spec f(T) -> T when T :: integer().\nf(X) -> X.", ["argument-type"]),
        ("run() -> f(bad).\n-spec f(integer()) -> integer(); (atom()) -> atom().\nf(X) -> X.", []),
        ("run() -> X = external:get(), case X of {ok,V} -> V; _ -> 1 end.", []),
        ("run() -> hd([]).", ["impossible-call"]),
        ("run() -> element(3, {a,b}).", ["impossible-call"]),
        ("run() -> leaf:accept(hd([bad,wrong])).", ["impossible-call"]),
        ("run() -> leaf:accept(maps:get(key, #{key => bad})).", ["impossible-call"]),
        ("run() -> #{key := X} = #{key => bad}, leaf:accept(X).", ["impossible-call"]),
        ("run() -> leaf:accept(id(bad)).\nid(X) -> X.", ["impossible-call"]),
        ("run() -> f(bad).\nf(X) when X =:= ok -> X.", ["impossible-call"]),
        ("run() -> false andalso error(bad), ok.", []),
        ("run() -> try middle:read() of N -> leaf:accept(N) catch _:_ -> error end.", []),
        ("-spec run() -> no_return().\nrun() -> 1.", ["return-type"]),
        ("run() -> foo(1).\nfoo(0) -> 1;\nfoo(N) -> {ok,foo(N-1)}.", []),
    ]:
        result = codes(change(dict(text=base + body + "\n")))
        assert result == expected, (body, result)
    print("PASS impossible matches, dead code, guard alternatives, contracts, dynamic fallback and bounded recursion")
    with tempfile.TemporaryDirectory(prefix="Erlang loose ") as loose:
        project = Path(loose)
        (project / "src").mkdir()
        (project / "loose.erlproj").write_text("<Project/>")
        (project / "inferred.erl").write_text("-module(inferred).\n-export([value/0]).\nvalue() -> bad.\n")
        target = (project / "src/consumer.erl").as_uri()
        result = call("textDocument/didOpen", textDocument=dict(uri=target,
            text="-module(consumer).\n-export([run/0]).\n-spec run() -> integer().\nrun() -> inferred:value().\n"))
        assert codes(result) == ["return-type"], result
        call("textDocument/didClose", textDocument=dict(uri=target))
        print("PASS standalone src buffer resolves sibling module from nearest erlproj")
    identity = "-spec id(T) -> T.\nid(X) -> X."
    dispatch = "-spec dispatch(fun((A) -> B), A) -> B.\ndispatch(F,X) -> F(X)."
    for expression, extra, expected in [
        ("{id(bad), id(1)}", identity, []),
        ("leaf:accept(id(bad))", identity, ["impossible-call"]),
        ("leaf:accept(dispatch(fun(X) -> X end, bad))", dispatch, ["impossible-call"]),
        ("leaf:accept(dispatch(fun(_) -> 3 end, bad))", dispatch, []),
        ("dispatch(fun leaf:accept/1, bad)", dispatch, ["argument-type"]),
        ("dispatch(fun(_,_) -> ok end, bad)", dispatch, ["argument-type"]),
        ("leaf:accept(hd(lists:map(fun(X) -> X end, [bad])))", "", ["impossible-call"]),
        ("lists:map(fun leaf:accept/1, [bad])", "", ["callback-argument"]),
        ("lists:filter(fun(_) -> bad end, [1])", "", ["callback-result"]),
        ("lists:filter(fun(_) -> bad end, [])", "", []),
        ("lists:filter(fun erlang:is_integer/1, [1,bad])", "", []),
        ("leaf:accept(lists:foldl(fun(_,Acc) -> Acc end, bad, [1,2]))", "", ["impossible-call"]),
        ("lists:foldr(fun(X,Acc) -> X+Acc end, 0, [1,2])", "", []),
        ("lists:flatmap(fun(_) -> bad end, [42])", "", ["callback-result"]),
        ("F = fun leaf:accept/1, F(bad)", "", ["callback-argument"]),
        ("F = fun(X) -> X end, F(1,2)", "", ["callback-argument"]),
        ("F = fun(X) -> X end, leaf:accept(apply(F,[bad]))", "", ["impossible-call"]),
        ("apply(leaf,accept,[bad])", "", ["impossible-call"]),
        ("erlang:apply(leaf,accept,[1])", "", []),
        ("A = bad, F = fun(_) -> A end, leaf:accept(F(ok))", "", ["impossible-call"]),
        ("leaf:accept(wrap(fun(X) -> X end, bad))", "wrap(F,X) -> F(X).", ["impossible-call"]),
        ("leaf:accept(unwrap({ok,bad}))", "-type box(T) :: {ok,T}.\n-spec unwrap(box(A)) -> A.\nunwrap({ok,X}) -> X.", ["impossible-call"]),
        ("leaf:accept(hd(project([bad])))", "-spec project([A]) -> [A].\nproject(X) -> X.", ["impossible-call"]),
        ("leaf:accept(same(ok))", "-spec same(T) -> T when T :: atom().\nsame(X) -> X.", ["impossible-call"]),
        ("F = maker(bad), leaf:accept(F(0))", "-spec maker(A) -> fun((integer()) -> A).\nmaker(X) -> fun(_) -> X end.", ["impossible-call"]),
        ("F = fun Loop(0) -> ok; Loop(N) -> Loop(N-1) end, F(2)", "", []),
        ("leaf:accept(lists:foldl(fun(X,_) -> X end, 0, [1,bad]))", "", ["impossible-call"]),
        ("leaf:accept(lists:foldr(fun(X,_) -> X end, 0, [1,bad]))", "", []),
        ("lists:foldl(fun(_,A) -> A+1 end, bad, [1])", "", ["callback-argument"]),
        ("lists:mapfoldl(fun(_,_) -> bad end, 0, [1])", "", ["callback-result"]),
        ("leaf:accept(element(2,lists:mapfoldl(fun(X,_) -> {ok,X} end,0,[bad])))", "", ["impossible-call"]),
        ("F = fun(X) -> fun(Y) -> {X,Y} end end, G = F(bad), leaf:accept(element(1,G(1)))", "", ["impossible-call"]),
        ("F = fun(X) -> fun(Y) -> {X,Y} end end, G = F(bad), leaf:accept(element(2,G(1)))", "", []),
        ("F = fun Loop(0) -> bad; Loop(N) -> Loop(N-1) end, leaf:accept(F(2))", "", ["impossible-call"]),
        ("leaf:accept(hd(transform(fun(X) -> X end, [bad])))", "transform(F,L) -> lists:map(F,L).", ["impossible-call"]),
        ("leaf:accept(transform(fun(X) -> X end, bad))", "transform(F,X) -> apply(F,[X]).", ["impossible-call"]),
        ("leaf:accept(f(a, bad))", "-spec f(a, T) -> T; (b, T) -> {T}.\nf(a,X) -> X;\nf(b,X) -> {X}.", ["impossible-call"]),
        ("leaf:accept(f(b, 1))", "-spec f(a, T) -> T; (b, T) -> {T}.\nf(a,X) -> X;\nf(b,X) -> {X}.", ["impossible-call"]),
        ("maker()", "-spec maker() -> fun((integer()) -> integer()).\nmaker() -> fun(_) -> bad end.", ["return-type"]),
        ("leaf:accept((fun id/1)(bad))", identity, ["impossible-call"]),
        ("leaf:accept(comp(fun(X) -> X end, fun(_) -> bad end, 1))", "-spec comp(fun((B) -> C),fun((A) -> B),A) -> C.\ncomp(F,G,X) -> F(G(X)).", ["impossible-call"]),
        ("(opaque:get())(1)", "", []),
    ]:
        text = base + "run() -> " + expression + ".\n" + extra + "\n"
        result = codes(change(dict(text=text)))
        assert result == expected, (expression, result, expected)
    print("PASS polymorphic calls, list callbacks, named and anonymous funs, closures, apply and parameterized aliases")
    for expression, extra, expected in [
        ("256 = read8(<<1>>)", "read8(<<X:8>>) -> X.", ["impossible-match"]),
        ("127 = read8(<<1>>)", "read8(<<X:8/signed>>) -> X.", []),
        ("128 = read8(<<1>>)", "read8(<<X:8/signed>>) -> X.", ["impossible-match"]),
        ("bits(<<1:7>>)", "bits(X) when bit_size(X) =:= 8 -> X.", ["impossible-call"]),
        ("bytes(<<1:7>>)", "bytes(X) when byte_size(X) =:= 1 -> X.", []),
        ("bytes(<<1,2>>)", "bytes(X) when byte_size(X) =:= 1 -> X.", ["impossible-call"]),
        ("has(#{})", "has(X) when is_map_key(id,X) -> ok.", ["impossible-call"]),
        ("has(#{id=>42})", "has(X) when is_map_key(id,X) -> ok.", []),
        ("ratio(0)", "ratio(X) -> 5 div X.", ["impossible-call"]),
        ("ratio(-1)", "ratio(X) -> 5 div X.", []),
        ("ordered(3,2)", "ordered(X,Y) when X < Y -> ok.", ["impossible-call"]),
        ("ordered(2,3)", "ordered(X,Y) when X < Y -> ok.", []),
        ("ordered(2,2)", "ordered(X,Y) when X < Y; X =:= Y -> ok.", []),
        ("small(4)", "-spec small(-2..3) -> integer().\nsmall(X) -> X.", ["argument-type"]),
        ("small(-2)", "-spec small(-2..3) -> integer().\nsmall(X) -> X.", []),
        ("small(3+5)", "small(X) when is_integer(X), X >= 1, X < 8 -> X.", ["impossible-call"]),
        ("small(7)", "small(X) when is_integer(X), X >= 1, X < 8 -> X.", []),
        ("4 div (2-2)", "", ["bad-arithmetic"]),
        ("f(2)", "f(X) when is_integer(X), X > 3, X < 4 -> X.", ["impossible-guard"]),
        ("f(2)", "f(X) when is_integer(X) -> if X < 2 -> ok; X < 1 -> bad; true -> ok end.", ["impossible-guard"]),
        ("f(2)", "f(X) when is_integer(X) -> case X >= 0 of true -> ok; false -> positive(X) end.\npositive(X) when is_integer(X), X > 0 -> X.", ["impossible-call"]),
        ("f(2)", "f(X) when is_integer(X) -> case X >= 0 of true -> ok; false -> X end.", []),
        ("f(bad)", "f(X) when X > 0 -> X.", []),
        ("port(0)", "port(X) -> check(X), ok.\ncheck(X) when is_integer(X), X>0 -> X.", ["impossible-call"]),
        ("port(1)", "port(X) -> check(X), ok.\ncheck(X) when is_integer(X), X>0 -> X.", []),
        ("maps:get(b,#{a=>1})", "", ["missing-key"]),
        ("maps:get(b,#{a=>1},ok)", "", []),
        ("M=#{a=>1}, M#{b:=2}", "", ["missing-key"]),
        ("M=#{a=>1}, maps:get(b,M#{b=>ok})", "", []),
        ("getx(#{})", "getx(#{x:=X}) -> X.", ["impossible-call"]),
        ("leaf:accept(getx(#{x=>bad}))", "getx(#{x:=X}) -> X.", ["impossible-call"]),
        ("getx(#{})", "-spec getx(#{x:=integer(),y=>atom()}) -> integer().\ngetx(M) -> maps:get(x,M).", ["argument-type"]),
        ("getx(#{x=>1})", "-spec getx(#{x:=integer(),y=>atom()}) -> integer().\ngetx(M) -> maps:get(x,M).", []),
        ("getx(#{x=>1,y=>3})", "-spec getx(#{x:=integer(),y=>atom()}) -> integer().\ngetx(M) -> maps:get(x,M).", ["argument-type"]),
        ("read8(<<1,2>>)", "read8(<<X:8>>) -> X.", ["impossible-call"]),
        ("read8(<<1>>)", "read8(<<X:8>>) -> X.", []),
        ("read8(<<1:7>>)", "-spec read8(<<_:8>>) -> integer().\nread8(<<X:8>>) -> X.", ["argument-type"]),
        ("<<bad:8>>", "", ["bad-segment"]),
        ("1 = byte_size(<<1:7>>)", "", []),
        ("8 = bit_size(<<1:7>>)", "", ["impossible-match"]),
        ("read8(<<1>>)", "read8(<<X:8>>) -> small(X).\nsmall(X) when is_integer(X),X>255 -> X.", ["impossible-call"]),
        ("R=#user{}, leaf:accept(R#user.id)", "-record(user,{id=bad}).", ["impossible-call"]),
        ("R=#user{}, S=R#user{id=2}, leaf:accept(S#user.id)", "-record(user,{id=bad}).", []),
        ("R={other,1}, R#user.id", "-record(user,{id}).", ["bad-record"]),
        ("read({other,1})", "-record(user,{id}).\nread(#user{id=X}) -> X.", ["impossible-call"]),
        ("read({user,bad})", "-record(user,{id :: integer()}).\n-spec read(#user{}) -> integer().\nread(#user{id=X}) -> X.", ["argument-type"]),
    ]:
        text = base + extra + "\nrun() -> " + expression + ".\n"
        result = codes(change(dict(text=text)))
        assert result == expected, (expression, result, expected)
    print("PASS ranges, success domains, guard paths, map fields, record layouts and binary sizes")
    if options.package_project:
        app = options.package_project.resolve()
        assert (app / "obj/project.assets.json").exists()
        assert not list(app.rglob("numeric.erl")) and not list(app.rglob("bridge.erl"))
        source = app / "src/client.erl"
        doc = dict(uri=source.as_uri())
        text = source.read_text(encoding="utf-8-sig")
        result = call("textDocument/didOpen", textDocument=dict(**doc, text=text))
        assert codes(result) == ["impossible-call", "argument-type"], result
        hover = query("hover", "accept")["contents"]["value"]
        assert "integer()" in hover, hover
        fixed = text.replace("helper:load()", "1").replace("typed(bad)", "typed(2)")
        assert not codes(change(dict(text=fixed)))
        print("PASS source-free direct and transitive package diagnostics, hover and unsaved recovery")
    call("shutdown")
    call("exit")
    assert proc.wait(timeout=5) == 0


parser = argparse.ArgumentParser()
parser.add_argument("--erlc", help="Also compile the edited fixtures with this OTP erlc")
parser.add_argument("--package-project", type=Path, help="App folder from validate-erlang-plt.ps1")
parser.add_argument("--server", type=Path, default=server, help="Test a packaged language server")
options = parser.parse_args()
server = options.server.resolve()

with tempfile.TemporaryDirectory(prefix="Erlang language ") as folder:
    with subprocess.Popen(["dotnet", str(server)], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as proc:
        try:
            run(Path(folder))
        finally:
            if proc.poll() is None:
                proc.kill()
