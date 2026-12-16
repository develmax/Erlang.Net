-module(keyed_field).
-export([run/1,keep/1]).
run({aa,V}) -> {"a",V};
run({bb,V}) -> {"b",V};
run({cc,V}) -> {"c",V};
run({Key,V}) when is_atom(Key) -> {atom_to_list(Key),V};
run({Key,V}) when is_list(Key) -> {Key,V}.
keep({aa,V}) -> {"a",V};
keep({Key,V}) when is_atom(Key) -> {atom_to_list(Key),V};
keep({Key,V}) when is_list(Key) -> {V,Key}.
