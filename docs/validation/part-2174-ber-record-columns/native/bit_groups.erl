-module(bit_groups).
-export([packet/4, nibble/1, loose/1]).
packet(C,B,D,T) when is_bitstring(B) ->
    K = (8 - (bit_size(B) band 7)) band 7,
    P = {K,<<B/bitstring,0:K>>},
    bounded(C,P,D,T);
packet(C,P={K,B},D,T) when is_integer(K), is_binary(B) -> bounded(C,P,D,T);
packet(C,[H|R],D,T) when is_atom(H) -> indexed(C,[H|R],D,T);
packet(C,[{at,N}|R],D,T) -> indexed(C,[{at,N}|R],D,T);
packet(C,[H|R],D,T) when is_integer(H) -> raw(C,[H|R],D,T);
packet(_,0,_,T) -> stamp(T,<<42>>,1);
packet(_,[],_,T) -> stamp(T,<<42>>,1);
packet(C,N,D,T) when is_integer(N) ->
    V = digits(N),
    raw(C,V,D,T).
digits(0) -> [];
digits(N) when is_integer(N), N >= 0 -> [N band 3 | digits(N bsr 2)].
loose(0) -> [];
loose(N) when is_integer(N), N >= 0 -> [N band 3 | loose(N bsr 2)].
raw(C,V,D,T) -> {C,V,D,T}.
stamp(T,V,N) -> {T,V,N}.
bounded(C,{K,B},_,T) ->
    case C of
        [] -> scrub(T,K,B);
        {_,Max} ->
            W = byte_size(B)*8-K,
            if W > Max -> exit({size,{{actual,W},{max,Max}}});
               true -> scrub(T,K,B)
            end;
        Fixed ->
            case byte_size(B)*8-K of
                L when L =< Fixed -> scrub(T,K,B);
                L -> exit({size,{{actual,L},{limit,Fixed}}})
            end
    end.
scrub(T,K,B) ->
    case K of
        0 when byte_size(B) =:= 0 -> stamp(T,<<42>>,1);
        0 -> Out = <<K,B/binary>>, stamp(T,Out,byte_size(Out));
        Shift ->
            N = byte_size(B)-1,
            <<Prefix:N/binary,Last>> = B,
            stamp(T,[K,binary_to_list(Prefix)++[(Last bsr Shift) bsl Shift]],1+byte_size(B))
    end.
marked(0,[],_) -> [];
marked(0,_,_) -> exit(outside);
marked(N,[I|Ps],I) -> [1|marked(N-1,Ps,I+1)];
marked(N,[H|Ps],I) -> [0|marked(N-1,[H|Ps],I+1)];
marked(N,[],I) -> [0|marked(N-1,[],I+1)].
indexed(C,[H|R],D,T) ->
    Ps = offsets([H|R],D,[]),
    N = case C of [] -> lists:max(Ps)+1; {_,Upper} -> Upper; Size -> Size end,
    Ds = marked(N,Ps,0),
    {L,Unused,Payload} = nibble(Ds),
    stamp(T,[Unused|Payload],L+1).
offsets([],_,A) -> lists:sort(A);
offsets([{at,I}|R],D,A) -> offsets(R,D,[I|A]);
offsets([H|R],D,A) -> offsets(R,D,[maps:get(H,D)|A]).
nibble([A,B,C,D|R]) ->
    V = (A bsl 3) bor (B bsl 2) bor (C bsl 1) bor D,
    batch(R,[V],1);
nibble(R) ->
    {Unused,V} = partial(R,3,0),
    {1,Unused,[V]}.
batch([A,B,C,D|R],Acc,N) ->
    V = (A bsl 3) bor (B bsl 2) bor (C bsl 1) bor D,
    batch(R,[Acc,V],N+1);
batch([],Acc,N) -> {N,0,Acc};
batch(R,Acc,N) ->
    {Unused,V} = partial(R,3,0),
    {N+1,Unused,[Acc,V]}.
partial([],N,A) -> {N+1,A};
partial([H|R],N,A) -> partial(R,N-1,(H bsl N) bor A).