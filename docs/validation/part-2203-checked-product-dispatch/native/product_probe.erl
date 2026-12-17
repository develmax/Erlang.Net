-module(product_probe).
-export([run/2,fold/1,open/3,cells/3,select/2,pattern/1,same/3,guarded/1,split/3,trimmed/1,uncertain/1]).
run(_R,[{Key,X,Y,Props}|_]) ->
    M=proplists:get_value(data,Props,#{}),
    Z=maps:get(extra,M,none),
    L=case Key of left -> pair(X,Y); right -> triple(X,Y,Z); _ -> [] end,
    consume(L,1,#{}).
pair(_,_) -> [missing,[],flag].
triple(_,_,_) -> [{key,test},<<"error">>].
fold(Key) ->
    R=case Key of first -> pair(a,b); second -> triple(a,b,c); _ -> [] end,
    consume(R,1,#{}).
consume([[]|T],I,M) -> consume(T,I+1,M);
consume([{key,V}|T],I,M) -> consume(T,I,M#{key=>expand(V)});
consume([V|T],I,M) -> consume(T,I+1,M#{I=>expand(V)});
consume([],_,M) -> M.
open([[]|T],I,M) -> open(T,I+1,M);
open([{key,V}|T],I,M) -> open(T,I,M#{key=>expand(V)});
open([V|T],I,M) -> open(T,I+1,M#{I=>expand(V)});
open([],_,M) -> M.
expand(V) -> {value,V}.
cells(a,[X,Y],_) -> [one(X),two(Y)];
cells(b,[X|_],_) -> [one(X)];
cells(c,[_],_) -> [same];
cells(d,[_],_) -> [same];
cells(e,[X,_],Z) -> case Z of yes -> [pair(X,a),ok]; _ -> [pair(X,b)] end;
cells(_,_,_) -> [].
one(X) -> {first,X}.
two(X) -> {second,X}.
same(a,[X,X],_) -> [one(X),two(X)];
same(b,[X|_],_) -> [one(X)];
same(_,_,_) -> [].
select(a,[X]) -> apply_it(fun() -> [if not is_atom(X) -> no; true -> yes end] end);
select(b,[X]) -> [if not is_atom(X) -> no; true -> case erlang:module_loaded(X) of true -> ok; false -> idle end end];
select(_,_) -> [].
apply_it(F) -> F().
pattern(X) ->
    case lists:reverse(X) of
        "xy" ++ _ -> io_lib:format("~p",[X]);
        S -> io_lib:format("~s-~p",[S,X])
    end.
guarded(X) when is_list(X) ->
    try lists:flatten(X) of
        L ->
            case lists:all(fun is_integer/1,L) of
                true ->
                    E=file:native_name_encoding(),
                    case unicode:characters_to_list(L,E) of
                        R when is_list(R) ->
                            case lists:member(1,L) of
                                true -> found;
                                false -> {good,L}
                            end;
                        {error,_,_} -> invalid
                    end;
                false -> other
            end
    catch error:_ -> bad end;
guarded(_) -> badarg.
split(a,[_],_) -> [first];
split(b,[_,_],_) -> [second];
split(Tag,[_],_) when Tag =:= c; Tag =:= d -> [middle];
split(e,[_,_],_) -> [first];
split(f,[_],_) -> [last];
split(_,_,_) -> [].
trimmed(X) ->
    case guarded(X) of
        {good,L} ->
            R=case {L,os:type()} of
                {[65|T],{win32,_}} -> T;
                {_,_} -> L
            end,
            case lists:member(65,R) of true -> yes; false -> [] end;
        Error -> Error
    end.
uncertain(X) -> arbitrary([X],1,#{}).
arbitrary([[]|T],I,M) -> arbitrary(T,I+1,M);
arbitrary([{key,V}|T],I,M) -> arbitrary(T,I,M#{key=>expand(V)});
arbitrary([V|T],I,M) -> arbitrary(T,I+1,M#{I=>expand(V)});
arbitrary([],_,M) -> M.
