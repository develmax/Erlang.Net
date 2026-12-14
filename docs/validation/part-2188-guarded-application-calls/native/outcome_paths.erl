-module(outcome_paths).
-export([act/3, unchecked/1]).
act(Key,Data,Mode) when is_atom(Key) -> act([Key],Data,Mode);
act(Keys,Data,Mode) when is_list(Keys) ->
    Options = #{data => Data, mode => Mode},
    case gather(Keys,[],#{},[],[],Options) of
        {ready,Map,_Flags,Values} when Mode =:= async ->
            Id = fresh(),
            launch(maps:to_list(Map),Id,[],Values,Data);
        {ready,Map,_Flags,Values} when Mode =:= sync ->
            0 = map_size(Map),
            {done,lists:reverse(Values)};
        {failed,Problem,Values} ->
            _ = [release(V) || V <- Values],
            {failed,Problem}
    end.
gather([],_,M,_,Values,_) -> {ready,M,[],Values};
gather([fail|_],_,_,_,Values,_) -> {failed,refused,Values};
gather([full|_],_,M,_,Values,_) -> {ready,M#{busy => true},[],Values};
gather([H|T],A,M,B,Values,O) -> gather(T,A,M,B,[H|Values],O).
fresh() -> initial.
launch(_,_,_,Values,Data) -> drain(Data,Values,false).
release(explode) -> erlang:error(release_failure);
release(_) -> done.
unchecked(Values) -> _ = [release(V) || V <- Values], done.
size_of(Q) -> length(Q).
get_response([V],_,_) -> V;
get_response(_,_,_) -> none.
turn(Q,Items) ->
    case get_response(Q,infinity,true) of
        {{reply,ok},Key,Next} -> {ready,Key,Next,[Key|Items]};
        {{reply,{error,{seen,Key}}},Key,Next} -> {ready,Key,Next,Items};
        {{reply,{error,Why}},Key,Next} -> {failed,{Key,Why},Next};
        {{error,{Reason,_Ref}},_Key,_Next} -> exit(Reason);
        none -> exit(no_response)
    end.
drain(Q,Items,Problem) ->
    case size_of(Q) of
        0 when Problem =:= false -> {done,lists:reverse(Items)};
        0 ->
            _ = [release(V) || V <- Items],
            {failed,Problem};
        _ ->
            case turn(Q,Items) of
                {ready,_Item,Next,New} -> drain(Next,New,Problem);
                {failed,Why,Next} -> drain(Next,Items,Why)
            end
    end.
