-module(field_sizes).
-export([build_fields/1, wrap_fields/1, wrap_unproved/1, different_fields/1]).
-define(NORMAL_FIELD(X), (if is_binary(X) -> X; is_list(X) -> list_to_binary(X); X == absent -> <<>> end)).
-define(LENGTH_FIELD(X), (byte_size(?NORMAL_FIELD(X))):16, (?NORMAL_FIELD(X))/binary).

wrap_fields(X) -> sized_fields(build_fields(X)).
sized_fields(B) -> <<(byte_size(B)):16,B/binary>>.
build_fields({zero}) -> <<7>>;
build_fields({fields,A,B,T}) ->
    <<9,?LENGTH_FIELD(A),?LENGTH_FIELD(B),T:8>>.

wrap_unproved(X) -> unproved_size(maybe_fields(X)).
maybe_fields(raw) -> dirty;
maybe_fields(X) -> <<X:8>>.
unproved_size(B) -> <<(byte_size(B)):16,B/binary>>.
different_fields({fields,A,B,T}) ->
    <<9,(byte_size(?NORMAL_FIELD(A))):16,(?NORMAL_FIELD(B))/binary,T:8>>.
