-module(retry_path).
-on_load(init/0).
-export([cached/0,stage/0,read/1,query/0,deliver/3,collect/0,enabled/2,report/4,probe/0,base/1,join/1,attempt/2,platform/0,arch/1,find/2]).
init() -> ok.
probe() ->
    Base = ?MODULE:base(root),
    Name = "demo",
    Full = ?MODULE:join([Base,"sub",Name]),
    case ?MODULE:attempt(Full,0) of
        done -> done;
        {failed,{retry,_}} = Failure ->
            Arch = case ?MODULE:platform() of
                {local,_} -> native;
                _ -> ?MODULE:arch(other)
            end,
            Dir = ?MODULE:join([Base,"sub",Arch]),
            Candidate = ?MODULE:find(?MODULE:join([Dir,Name ++ "*"]),loader),
            case Candidate of
                [] -> Failure;
                _ ->
                    Path = ?MODULE:join([Dir,Name]),
                    ?MODULE:attempt(Path,0)
            end;
        Other -> Other
    end.
base(root) -> top.
join(Parts) -> Parts.
attempt([top,_,_],0) -> get(initial);
attempt([Path,_],0) -> {ok,Path}.
platform() -> get(platform).
arch(other) -> fallback.
find(_,loader) -> get(files).
cached() ->
    case ?MODULE:read(cache) of
        empty ->
            _ = ?MODULE:stage(),
            R = case ?MODULE:query() of
                {item,V} -> use([V]);
                absent -> fallback()
            end,
            case R of
                ok -> ?MODULE:read(result);
                {failed,Why} ->
                    ?MODULE:deliver({reason,convert(Why)},none,[{detail,#{cause=>Why,module=>?MODULE}}])
            end;
        Hit -> Hit
    end.
read(Key) -> get(Key).
stage() -> put(staged,true).
query() -> get(query).
use([V]) -> V.
fallback() -> ok.
convert(crash) -> erlang:error(bad);
convert(V) -> {converted,V}.
deliver(A,B,C) -> {A,B,C}.
collect() ->
    A = first,
    case piece(A) of
        {pass,X} ->
            B = second,
            case piece(B) of
                {pass,Y} ->
                    finish(<<X/binary,Y/binary>>);
                Error ->
                    case ?MODULE:enabled(level,context) of
                        true -> ?MODULE:report(meta,level,fmt,[Error]);
                        false -> ok
                    end,
                    finish(X)
            end;
        Error -> Error
    end.
piece(Key) ->
    case ?MODULE:read(Key) of
        a -> {pass,<<1>>};
        b -> {pass,<<2>>};
        _ -> {failed,Key}
    end.
finish(X) -> {got,X}.
enabled(_,_) -> get(enabled).
report(_,_,_,E) -> put(logged,E).
