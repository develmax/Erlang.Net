-module(routed_fields).
-record(row,{left,right,kind,data}).
-export([apply_row/1,alternate/1,decorate/2,read/1,id/1]).
apply_row(R) ->
    F=fun({M,N},V)->routed_fields:id({M,N,V}) end,
    forward(R,F).
alternate(R) ->
    F=fun({M,N},V)->routed_fields:id({V,N,M}) end,
    forward(R,F).
forward(R,F) ->
    choose(R,R#row.left,R#row.right,F).
choose(#row{kind=a}=R,L,H,F) ->
    D=R#row.data,
    K=routed_fields:read(D),
    case lists:keysearch(alpha,1,D) of
        {value,{_,{_,_}=P}} ->
            {yes,R#row{kind=routed_fields:decorate(a,K),
                       left=F(P,L),
                       right=F(K,H)}};
        {value,{_,_}} ->
            {yes,R#row{kind=routed_fields:decorate(a,K),
                       left=F(K,L),
                       right=F(K,H)}}
    end;
choose(#row{kind=b}=R,L,H,F) ->
    D=R#row.data,
    K=routed_fields:read(D),
    case lists:keysearch(beta,1,D) of
        {value,{_,{_,_}=P}} ->
            {yes,R#row{kind=routed_fields:decorate(b,K),
                       left=F(K,L),
                       right=F(P,H)}};
        {value,{_,_}} ->
            {yes,R#row{kind=routed_fields:decorate(b,K),
                       left=F(K,L),
                       right=F(K,H)}}
    end;
choose(#row{kind=c}=R,L,H,F) ->
    D=R#row.data,
    {value,{_,{_,_}=P}}=lists:keysearch(gamma,1,D),
    case routed_fields:read(D) of
        {_,_}=K ->
            {yes,R#row{kind=routed_fields:decorate(c,K),
                       left=F(P,L),
                       right=F(K,H)}};
        none ->
            {yes,R#row{kind="unknown",
                       left=F(P,L),
                       right=F(P,H)}}
    end;
choose(_,_,_,_) -> no.
decorate(T,K) -> {T,K}.
read(D) -> proplists:get_value(key,D,none).
id(V) -> V.
