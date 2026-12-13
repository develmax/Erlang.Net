-module(record_flow).
-export([route/3,touch/1,finish/3,cb/1,strict/2,convert/1,build/4,look/2,apply_one/1,transition/2]).
-record(inner,{x,y}).
-record(outer,{info,data,kind,opt}).
-record(s,{ref,pending}).
route(A,#{payload:=Base}=M,B)->
    ?MODULE:finish(A,?MODULE:touch(M),
                   Base
                      #{z=>fun ?MODULE:cb/1,a=>[tag,B,A]}).
touch(V)->put(touched,true),V.
finish(A,B,C)->{A,B,C}.
cb(X)->X.
strict(A,M)->?MODULE:finish(A,?MODULE:touch(A),M#{missing:=A}).
convert(#{p:=K}=M) when K=:=one; K=:=two ->
    #{pair:={L,R},v:=V}=M,
    {ok,[atom_to_list(K),R,L,V]};
convert(#{p:=K=three,extra:=A}=M) ->
    #{pair:={L,R},v:=V}=M,
    {ok,[atom_to_list(K),A,L,R,V]};
convert(#{p:=K=three}=M) ->
    #{pair:={L,R},v:=V}=M,
    {ok,[atom_to_list(K),L,R,V]}.
build(Kind,R,#outer{info=#inner{x=X,y=Y},data=Db,kind=T,opt=Opt},S)->
    N=?MODULE:look(Db,name),
    A=#{kind=>Kind,r=>R,x=>X,y=>Y,n=>N,s=>S},
    B=case Opt of none->A; _->A#{more=>Opt} end,
    case Kind of special->B#{type=>apply_one(T)}; _->B end.
look(V,name)->put(looked,true),V.
apply_one(T)->{type,T}.
transition({notice,Ref,kind,P,_},#s{ref={active,P,Ref},pending=[{F,N}|Rest]}=S)->
    ?MODULE:look(F,name),
    NewRef=monitor(process,N),
    {updated,S#s{ref={active,N,NewRef},pending=Rest}};
transition({notice,Ref,kind,P,_},#s{ref={active,P,Ref},pending=[]}=S)->
    {updated,S#s{ref=idle}}.
