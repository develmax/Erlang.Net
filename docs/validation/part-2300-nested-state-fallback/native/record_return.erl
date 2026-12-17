-module(record_return).
-export([post/2]).
-record(branch,{info,value,group,rest}).
-record(leaf,{info,value,tail}).
-record(label,{info,value,tag,extra}).
-record(state,{map=#{},seen=[],data=none}).
post(#branch{}=Node,#state{data={previous,Original,Keys,V,T}}=S) ->
    {S1,Values}=take(Keys,S),
    Changed=apply_values(Original,Values),
    S2=restore(S1#state{seen=V,data=T}),
    {Node#branch{value=Changed},S2};
post(#branch{}=Node,S) -> {Node,restore(S)};
post(#label{}=Node,S) -> {Node,restore(S)};
post(#leaf{}=Node,S) -> {Node,restore(S)};
post(Node,S) -> {Node,S}.
take(Keys,#state{map=M}=S) -> {S#state{map=maps:without(Keys,M)},maps:with(Keys,M)}.
apply_values(A,B) -> maps:merge(A,B).
restore(#state{data=none}=S) -> S;
restore(#state{data={saved,T}}=S) -> S#state{data=T}.
