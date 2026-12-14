-module(measured_pairs).
-export([act/4, one/4, many/4]).
-record(meta,{columns,origin}).
act(simple,R,C,T) ->
    Info = read(T),
    pack({T,kind},R,C,Info#meta.origin);
act(fields,R,C,T) ->
    #meta{origin=O,columns=I} = read(T),
    pack({T,kind},R,C,O,I);
act(direct,R,C,T) -> pack({T,kind},nil,R,C);
act(attempt,R,C,T) ->
    case run(fun() -> apply_action({T,kind},mark,fun result/2,R,C) end) of
        {accepted,V} -> V;
        {failed,Reason} ->
            notify(problem,[T,R,C,Reason]),
            {Id,_Val} = hd(C),
            {failure,Id}
    end;
act(ignore,_R,_C,_T) -> ignored.
pack(A,B,C,D) -> {A,B,C,D}.
pack(A,B,C,D,E) -> {A,B,C,D,E}.
run(F) -> F().
apply_action(T,M,F,R,C) -> F(R,{T,M,C}).
result(ok,X) -> {accepted,X};
result(fail,_) -> {failed,bad};
result(_,_) -> unexpected.
notify(problem,[_,_,_,bad]) -> noted.
read(T) -> T.
fetch(_,Row) -> Row.
record_result(_) -> ok.
one(T,R,C,V) ->
    #meta{columns=Widths,origin=Origin} = read(T),
    Position = if Origin == 0 -> C + 1; true -> 2 + Origin - length(Widths) + C end,
    case fetch(T,R) of
        {found,Row} ->
            New = setelement(Position,Row,V),
            record_result(New),
            changed;
        missing -> ignored
    end.
many(T,R,C,F) ->
    #meta{columns=Widths,origin=Origin} = read(T),
    Offset = if Origin == 0 -> 1; true -> 2 + Origin - length(Widths) end,
    case fetch(T,R) of
        {found,Row} ->
            New = construct(C,Offset,Row),
            record_result(New),
            deliver(F,[R,New]);
        missing ->
            {Id,_Val} = hd(C),
            {failure,Id}
    end.
construct(C,O,Row) -> {C,O,Row}.
deliver(F,L) -> {F,L}.
