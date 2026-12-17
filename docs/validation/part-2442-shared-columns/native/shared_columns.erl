-module(shared_columns).
-export([run/2,choose/2,fallback/2,reverse/2]).
run(plain,3) -> same;
run(custom,4) -> same;
run(K,V) -> shared_columns:fallback(K,V).
choose(on,"first") -> "yes";
choose(off,"second") -> "yes";
choose(_,_) -> [].
fallback(K,V) -> {K,V}.
reverse(k,2) -> yes;
reverse(v,3) -> yes;
reverse(K,V) -> shared_columns:fallback(V,K).
