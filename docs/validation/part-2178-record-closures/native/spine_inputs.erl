-module(spine_inputs).
-export([group/1, edge_group/1, take_group/2, checked/2, unwrap/2, identify/1]).
-record(row,{path,kind,value}).

group(C) -> collect(C,[a,b]).
collect(C,[H|_]=L) when is_list(H) -> ?MODULE:take_group(C,L);
collect(C,X) -> collect(C,[X]).
edge_group(C) -> collect_edge(C,[[]]).
collect_edge(C,[H|_]=L) when is_list(H) -> ?MODULE:take_group(C,L);
collect_edge(C,X) -> collect_edge(C,[X]).
take_group(C,L) -> {C,L}.

checked({answer,1,Items},C) -> catch use_rows(Items,C,[]);
checked(Other,_) -> {invalid,{reply,Other}}.
use_rows(fail,C,_) -> throw({caught,C});
use_rows(Items,C,Acc) -> {Items,C,Acc}.

unwrap(#row{path=Path}=R,Table) ->
    case lists:reverse(Path) of
        [end_tag|Rest] -> resolve(lists:reverse(Rest),R,Table);
        _ -> resolve(Path,R,Table)
    end.
resolve(Path,#row{kind=Expected,value=Value}=R,Table) ->
    case ?MODULE:identify(Path) of
        {yes,Key} ->
            case lists:keysearch(Key,1,Table) of
                {value,{Key,Expected}} -> Value;
                {value,{Key,Actual}} -> reject({wrong,{Actual,R}});
                false -> reject({missing,{Key,R}})
            end;
        {no,Why} -> reject({invalid,{Why,R}})
    end.
identify([K]) -> {yes,K};
identify([]) -> {no,empty};
identify(_) -> malformed.
reject(V) -> {error,V}.
