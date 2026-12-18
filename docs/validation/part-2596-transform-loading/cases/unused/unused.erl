-module(unused).
-on_load(init/0).
-export([rewrite/2]).
init()->failed.
rewrite(F,_)->F.
