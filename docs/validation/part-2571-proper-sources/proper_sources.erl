-module(proper_sources).
-export([tag/1,wrap/2,via/2,direct/1,prior/1,mixed/1,leaf/1,guarded/1]).
tag(L) -> {tag,[convert(X) || X <- pairs(L)]}.
wrap(L,K) -> put(step,K), Values=[convert(X,K) || X <- log_pairs(L)], [K|Values].
via(L,K) -> {K,[convert(X) || X <- maybe_pairs(L)]}.
convert(X) -> {value,X}.
convert(X,K) -> {K,X}.
direct(L) -> [A || {A,_} <- pairs(L)].
prior(L) -> [A || {A,_} <- log_pairs(L)].
mixed(L) -> [A || {A,_} <- maybe_pairs(L)].
leaf(L) -> [A || {A,_} <- fixed(L)].
guarded(L) -> [A || {A,_} <- alternatives(L)].
pairs(L) -> [{X,ok} || X <- L].
log_pairs(L) -> put(seen,L), [{X,ok} || X <- L].
maybe_pairs(skip) -> [ok|bad];
maybe_pairs(L) -> pairs(L).
fixed(a) -> [{a,1}];
fixed(b) -> [{b,2}].
alternatives([]) -> [];
alternatives(L) when is_list(L) -> [{X,ok} || X <- L].
