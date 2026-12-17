-module(case_products).
-export([run/1]).
run(none) -> {none,none};
run({Tag,X}) when is_atom(Tag) ->
    case X of
        low -> {Tag,[]};
        high ->
            K=[first,second], B=[], V=[],
            {Tag,[{K,V,B}]};
        Number when is_integer(Number) ->
            K=[first,second], B=[], V=[{lt,Number}],
            {Tag,[{K,V,B}]};
        none -> {Tag,none};
        _ -> exit({bad_value,X})
    end.
