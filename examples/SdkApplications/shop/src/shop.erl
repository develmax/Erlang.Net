-module(shop).
-include_lib("pricing/include/price.hrl").
-export([main/0]).
main() -> price:value() + ?FEE.
