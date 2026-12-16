-module(explicit_depth).
-export([run/1, wide/1, deep/1, keep/0]).
-compile({inline,[{relay,1},{leaf,1},{bigger,1},{outer,1},{middle,1},{inner,1}]}).
run(X) -> relay(X).
relay(X) -> leaf(X).
leaf(X) -> {kept,X}.
wide(X) -> bigger(X).
bigger(X) -> {result,leaf(X)}.
deep(X) -> outer(X).
outer(X) -> {nested,two,middle(X)}.
middle(X) -> {one,inner(X)}.
inner(X) -> {inner,X}.
keep() -> fun leaf/1.
