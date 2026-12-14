-module(tuple_columns).
-export([read/3, patch/3, assemble/4, unknown/3]).
-record(meta,{width,seed,flag,hidden,kind,unused,step}).

read(Row,Skip,Columns) ->
    R = unpack(Row,Skip),
    pick(Columns,R).

pick([I|Is],R) -> [element(I,R)|pick(Is,R)];
pick([],_) -> [].

unpack(R,0) ->
    [_,_|Rest] = tuple_to_list(R),
    list_to_tuple(Rest);
unpack(R,N) ->
    list_to_tuple(drop(flatten_key(R),N)).

drop(L,1) -> L;
drop([_|L],N) -> drop(L,N-1).

flatten_key(T) when is_tuple(T) -> walk(tuple_size(T),T,[]).
walk(I,T,A) when I > 2 ->
    walk(I-1,T,[element(I,T)|A]);
walk(2,T,A) ->
    case element(2,T) of
        K when is_tuple(K) -> lists:append(tuple_to_list(K),A);
        K -> [K|A]
    end.

patch(Pairs,S,R) ->
    if is_number(S) ->
        Offset = if S == 0 -> 0; true -> S+0 end,
        relay(Pairs,Offset,R);
       true -> error(badarith)
    end.

relay(Pairs,D,R) -> change(Pairs,D,R).

unknown([{I,V}|T],D,R) -> unknown(T,D,setelement(I+D,R,V));
unknown([],_,R) -> R.

change([{I,V}|T],D,R) -> change(T,D,setelement(I+D,R,V));
change([],_,R) -> R.

assemble(Name,Input,S,C) ->
    #meta{width=W,seed=D,flag=F,hidden=H,kind=K,step=N}=metadata(Name),
    Keys = parts(K,Input),
    Chosen = choose(N,Keys),
    Start = length(Chosen)+2,
    Cells = expand(Start,W,F,S,C,H),
    L = complete(D,Cells,Start),
    Key = case Keys of [One] -> One; _ -> list_to_tuple(Keys) end,
    list_to_tuple([Name,Key|L]).

metadata(bad) -> broken;
metadata(_) -> #meta{width=4,seed=q,flag=f,hidden=h,kind=k,step=n}.
parts(k,Input) -> Input.
choose(n,Keys) -> Keys.
expand(Start,W,F,S,C,H) -> [{Start,W,F,S,C,H}].
complete(D,Cells,Start) -> [{D,Start}|Cells].
