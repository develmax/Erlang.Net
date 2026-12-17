-module(optional_routes).
-export([enabled/1, change/1, prepare/1, join/3, route/2]).
read(_,_,unset,F,_,_) -> F();
read(_,_,V,_,_,_) -> V.
enabled(X) -> missing =/= read(k,flag,X,fun() -> missing end,source,4).
change(X) ->
    {_Unused,A,B,_Other} = read(k,value,X,fun() -> none end,source,5),
    case select(A,B,X) of
        {found,{U,V}} ->
            {_First,_Second,Out} = finish(V,U,X),
            Out;
        Error={failed,_} -> Error
    end.
select(bad,B,_) -> {found,B};
select(fail,B,_) -> {failed,B};
select(A,B,_) -> {found,{A,B}}.
finish(invalid,_,_) -> wrong;
finish(V,U,X) -> {one,two,{V,U,X}}.
prepare([A,B]) ->
    effect(stage,start),
    Meta = #{color=>blue,mode=>some},
    Row = case enabled(B) of
        false -> [make(_Who=self(),A,B)];
        _ -> []
    end,
    {ready,{Meta,Row}}.
effect(X,Y) -> {X,Y}.
make(Who,A,B) -> {Who,A,B}.
lookup(K,L) -> lists:keyfind(K,1,L).
join(L,X,Y) ->
    case lookup(slot,L) of
        {_,_,busy,_} -> {no,again};
        false ->
            Entry = make(L,X,Y),
            case install(L,Entry) of
                {done,_Status} -> {ready,L};
                {failed,Why} -> {failed,Why}
            end
    end.
install(_,{_,_,R}) -> R.
route(L,C) ->
    case unique(L) of
        {one,{A,B}} -> make(A,B,C);
        {other,empty} ->
            effect(token,#{id=>{marker,L},leaves=>{scope,kind,[L,C]},fixed=>yes})
    end.
unique(L) ->
    case rows(L) of
        [{A,B}] -> {one,{A,B}};
        [] -> {other,empty};
        [_,_|_] -> {other,many}
    end.
rows([]) -> [];
rows([A|R]) -> [{A,idx}|rows(R)].
