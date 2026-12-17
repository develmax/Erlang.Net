-module(branch_results).
-export([run/1,keep/1]).
run(0) -> lists:append(seed(),item(0));
run(A) -> lists:append(seed(),item(A)).
keep(0) -> {lists:append(seed(),item(0)),0};
keep(A) -> {lists:append(seed(),item(A)),A}.
seed() -> put(order,seed),[first].
item(A) -> seed=erase(order),[A].
