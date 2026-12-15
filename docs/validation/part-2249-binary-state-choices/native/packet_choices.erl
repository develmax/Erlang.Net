-module(packet_choices).
-export([read/2,choose/2,create/4]).
read({packet,13,{1,2},Data},#{child:=#{cache:=H,count:=N,entry:={row,I,_,_}}=C}=S) ->
    case run(H,Data,N,I) of
        {failure,_}=E -> E;
        B ->
            S1=S#{child=>C#{count=>N+2,cache=>H}},
            {unpack(B),S1}
    end;
read({packet,13,{1,2},Data},#{child:=#{count:=N,entry:={row,I,K,L},
            policy:={pref,_,A,7},limits:=#{quota:=Q,trial:=T,allowed:=J}}=C}=S) ->
    H=case C of
        #{cache:=Found} when Found =/= missing -> Found;
        _ ->
            Mode=?MODULE:choose(A,byte_size(K)),
            ?MODULE:create(Mode,K,L,false)
    end,
    case run(H,Data,N,I) of
        {failure,_} when T =:= true andalso J =:= false andalso Q > 1 ->
            ignore(S,C,Q,A,Data,H);
        {failure,_}=E -> E;
        B when J =:= true andalso Q > 1 ->
            accept(S,C,Q,N,B,H);
        B ->
            S1=S#{child=>C#{count=>N+2,cache=>H}},
            {unpack(B),S1}
    end;
read({packet,11,{1,2},<<4,9>>},S) -> {{packet,11,{1,3},<<4,9>>},S};
read({packet,11,{1,2},<<_First,X>>},#{child:=#{policy:={pref,_,_,open}}}=S)
    when (X == 10 orelse X == 5) ->
    {{packet,11,{1,3},<<4,X>>},S};
read({packet,10,{1,2},<<5>>},S) -> {{packet,10,{1,3},<<5>>},S};
read({packet,T,{1,2},B},#{child:=#{policy:={pref,<<1>>,_,_}}}=S) ->
    {{packet,T,{1,3},B},S};
read({packet,T,_,_},_) -> {failure,{unknown,T}}.
run(H,Data,N,I) ->
    case ?MODULE:choose({H,N,I},Data) of
        Bin when is_binary(Bin) -> Bin;
        _ -> {failure,invalid}
    end.
choose({_,_,_},D) -> D;
choose(A,Size) -> {A,Size}.
create(Mode,K,L,F) -> {Mode,K,L,F}.
unpack(B) -> {data,B}.
ignore(S,C,Q,A,D,H) -> {ignore,S,C,Q,A,D,H}.
accept(S,C,Q,N,D,H) -> {accept,S,C,Q,N,D,H}.
