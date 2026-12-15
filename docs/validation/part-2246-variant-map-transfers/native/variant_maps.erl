-module(variant_maps).
-record(packet,{kind,payload,accepted=false}).
-export([run/5]).
run(#{state:=#{early:=_}=S}=Root,Limit,Seq,Data,Key) when is_binary(Data) ->
    process(Root,S,Limit,Seq,Data,Key).
process(Root,#{early:=Early}=S,Limit,Seq,Data,Key) ->
    case P = decode(Data) of
        #packet{kind=5,payload= <<42,_/binary>>} ->
            R1=Root#{state=>S#{seq=>Seq+1}},
            {P,R1};
        #packet{kind=7,payload=B} ->
            Rest = cost(Limit,B),
            if Rest < 0 -> {error,{limit,Rest}};
               true ->
                   E1=Early#{remaining=>Rest},
                   S1=S#{seq=>Seq+1,early=>E1,handle=>Key},
                   R2=Root#{state=>S1},
                   {P#packet{accepted=true},R2}
            end;
        #packet{kind=Kind} -> {error,{other,Kind}}
    end.
cost(N,B) -> N-max(1,byte_size(B)).
decode(B) ->
    Size=byte_size(B)-1,
    case B of
        <<Raw:Size/binary,0:8>> -> decode(Raw);
        <<Raw:Size/binary,Type:8>> when Type =:= 7 orelse Type =:= 5 orelse Type =:= 9 ->
            case byte_size(Raw) > 3 of
                true -> {failed,{overflow,byte_size(Raw)}};
                false -> #packet{kind=Type,payload=Raw}
            end;
        _ -> {failed,empty}
    end.
