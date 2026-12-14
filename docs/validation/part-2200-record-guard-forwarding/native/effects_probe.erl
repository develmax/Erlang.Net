-module(effects_probe).
-export([make/3, submit/2, ensure/1, contrast/1]).
-record(unit,{owner,id,mode}).
make(A,{_,_}=I,M) -> build(A,I,M);
make(A,I0,M) ->
    {found,I} = resolve(I0,default),
    build(A,I,M).
resolve(invalid,_) -> missing;
resolve(Key,Default) -> {found,{Key,Default}}.
build(A,I,M) ->
    U = #unit{owner=A,id=I,mode=M},
    ensure(U),
    U.
ensure(U) ->
    Defaults=[x,y,z],
    K={U,x},
    case (catch read_row(table,K)) of
        [] -> init_row(U,Defaults);
        [_] -> exists;
        _ -> exists
    end.
contrast(U) ->
    Defaults=[x,y,z],
    K={U,x},
    case (catch read_row(table,K)) of
        [] -> init_row(U,Defaults);
        [_] -> exists;
        _ -> other
    end.
read_row(table,{absent,x}) -> [];
read_row(table,{crash,x}) -> erlang:error(badrow);
read_row(table,{many,x}) -> [a,b];
read_row(table,{improper,x}) -> [a|b];
read_row(table,{throw_nil,x}) -> throw([]);
read_row(table,{_,x}) -> [a].
init_row(U,Values) -> {initialized,U,Values}.
submit(U,Data) when is_record(U, unit) ->
    #unit{owner=A,id=I,mode=M} = U,
    Result = consume(A,I,M,Data),
    _ = case Result of
        accepted -> observe(U), measure(U,byte_size(Data));
        _ -> nothing
    end,
    Result;
submit(U,_Data) -> {failure,{invalid,U}}.
consume(_,_,reject,_) -> denied;
consume(_,_,_,_) -> accepted.
observe(#unit{owner=stop}) -> erlang:error(stopped);
observe(_) -> seen.
measure(_,2) -> measured;
measure(_,N) -> erlang:error({unexpected,N}).
