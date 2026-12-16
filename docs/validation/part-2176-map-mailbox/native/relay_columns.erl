-module(relay_columns).
-export([run/2, inspect/1, accept/2, choose/1, decorate/3]).
run(Msg,Meta) -> relay(incoming,Msg,Meta).
relay(L,{event,V},#{data:=#{kind:=K,mode:=T}}=M) ->
    P = case V of #{id:=_,payload:=R} -> R; _ -> V end,
    push(L,K,T,P,M);
relay(L,{event,V},#{data:=#{kind:=K}}=M) ->
    {A,B} = case V of
        #{id:=_,left:=X,right:=Y} -> {X,Y};
        _ ->
            case select(M) of
                F when is_function(F,1) ->
                    try F(V) of
                        {X,Y} when is_list(X), is_list(Y) -> {X,Y};
                        Other -> {invalid,[V,Other]}
                    catch C:R:S -> {raised,[V,{C,R,S}]} end;
                F when is_function(F,2) ->
                    try F(V,#{size=>size_limit(),flag=>on}) of
                        Text when is_list(Text) orelse is_binary(Text) -> {text,[Text]};
                        Other -> {invalid,[V,Other]}
                    catch C:R -> {failed,[V,{C,R}]} end
            end
    end,
    push(L,K,A,B,M);
relay(L,{A,B},#{data:=#{kind:=K}}=M) when is_list(A), is_list(B) ->
    push(L,K,A,B,M);
relay(_,_,_) -> skipped.

select(#{data:=#{handler:=F}}) -> F;
select(#{handler:=F}) -> F;
select(_) -> fun erlang:hd/1.

size_limit() -> get(test_limit).
inspect(V) -> push(test,tag,mode,item,#{owner=>p,group=>g,data=>V}).
push(L,K,T,P,#{owner:=From,group:=Group,data:=Params}) ->
    {A,B} = split(L,K,T),
    Origin = case maps:get(active,Params,false) of true -> enabled; _ -> From end,
    ?MODULE:accept(message,{A,Group,{Origin,B,P}}).
split(error,K,T) -> {{error,K},T};
split(_,K,T) -> {K,T}.
accept(Tag,Value) -> {Tag,Value}.

choose(#{header:={note,_},info:=R}) when is_map(R) -> {map,[R]};
choose(#{header:={note,_},left:=X,right:=Y}) ->
    try verify(X,Y) of _ -> {X,Y}
    catch _:_ -> {failed,[X,Y]} end;
choose(V) -> other(V).
verify(throw,_) -> throw(denied);
verify(_,_) -> ok.
other(V) -> {unknown,V}.

decorate(red,T,M) -> mark(red,T,M#{color=>red});
decorate(blue,T,M) -> mark(blue,T,M#{color=>blue}).
mark(red,warm,M) -> M;
mark(blue,cold,M) -> M;
mark(_,T,M) -> M#{extra=>[T]}.
