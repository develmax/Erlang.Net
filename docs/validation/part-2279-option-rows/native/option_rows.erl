-module(option_rows).
-export([set/2,read/2]).
-record(item,{first,second,third}).
set({one,X},R) -> R#item{first=X};
set({two,X},R) -> R#item{second=X};
set({three,X},R) -> R#item{third=X}.
read(F,A) ->
    case get(quiet) of
        true when not false -> ok;
        _ -> apply(lists,F,A)
    end.
