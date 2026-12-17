-module(field_plans_probe).
-export([send/2,pack/3,convert/2]).
-record(cfg,{addr,spare,cb,params,version,auth}).
-record(addr,{id,remote}).
-record(data,{version,id,body}).
-record(packet,{auth,data}).
-record(result,{key,flags,body,tail,extra}).
send(#cfg{version=V,cb=M,params=Args},Msg) ->
    catch M:sublist(Args,V,Msg).
pack(#cfg{addr=A,auth=H},V,B) ->
    I=A#addr.id,
    D=#data{version=V,id=I,body=B},
    #packet{auth=H,data=D}.
convert(#cfg{version=V},T) when is_integer(V), V>=4 ->
    #result{key=K,flags=F,body=B,tail=L,extra=E}=T,
    {value,K,F,B,L,E};
convert(_,T) ->
    #result{key=K,flags=F,body=B}=T,
    {value,K,F,B}.
