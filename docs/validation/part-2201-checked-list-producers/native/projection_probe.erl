-module(projection_probe).
-export([route/2, package/2, pipeline/4, render/4, finish/2]).
-record(wide,{task,app,batch}).
-record(narrow,{key,ignored}).
-record(settings,{dest,env,opts}).
-record(doc,{kind,attrs=[],marker}).
-record(pair,{name,text}).

route(#wide{}=R,C) -> pipeline(R#wide.task,R#wide.app,R#wide.batch,C);
route(#narrow{}=R,C) -> package(R#narrow.key,C).
package(K,C) ->
    O=C#settings.opts,
    D=C#settings.dest,
    E=C#settings.env,
    packaged(K,D,E,O).
packaged(K,D,E,O) -> {K,D,E,O}.

pipeline(P,A,M,C) ->
    D=C#settings.dest,
    E=C#settings.env,
    O=C#settings.opts,
    T=header(A,O),
    Theme=theme(O),
    {Data,Flag}=produce(P,D,M,E,O),
    audit(D,Data,T,Theme,O),
    render(D,T,E,O),
    confirm(D,T),
    post(A,Data,D),
    prefinal(D,O),
    final_step(D),
    case Flag of true -> exit(blocked); false -> complete end.
header(A,O) -> {A,O}.
theme(O) -> {theme,O}.
produce(P,D,M,E,O) -> {{D,M,E,O},P}.
audit(D,{D,_,_,O},{_,O},{theme,O},O) -> approved.
confirm(_,_) -> confirmed.
post(A,{D,A,_,_},D) -> posted.
prefinal(_,_) -> accepted.
final_step(stop) -> throw(late);
final_step(_) -> ready.

render(D,T,E,O) ->
    Source=choose(fixed,O,origin(D,base)),
    Code=metadata(Source,[{select,true}]),
    Raw=load_part(Source,fixed,E,O),
    Original=combine(T,Raw,E,O),
    Added=#pair{name=tag,text=atom_to_list(Code)},
    #doc{attrs=Tail}=Original,
    Revised=Original#doc{attrs=[Added|Tail]},
    F=fun(Q) -> Q:finish(Revised,O) end,
    Text=visit(F,O),
    Extra=[{tag,Code}],
    emit(Text,D,done,Extra).
origin(D,base) -> D.
choose(fixed,O,D) -> {O,D}.
metadata({_,invalid_code},_) -> 0;
metadata(_,_) -> good.
load_part({O,D},fixed,E,O) -> {E,D}.
combine(_,_,wrong,_) -> bad;
combine(T,{E,D},E,O) -> #doc{kind=T,attrs=[{E,D}],marker=O}.
visit(F,_) -> F(?MODULE).
finish(#doc{marker=O}=R,O) -> {R,O}.
emit(Text,D,done,Extra) -> {Text,D,Extra}.
