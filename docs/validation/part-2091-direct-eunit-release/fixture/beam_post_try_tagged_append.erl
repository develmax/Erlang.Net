-module(beam_post_try_tagged_append).
-export([options/1]).
options(Options) ->
    try source(input) of
        absent -> Options;
        Text ->
            {scanned, Tokens, _} = scanner(Text),
            {parsed, Value} = parser(Tokens ++ [{end_marker, annotation(1)}]),
            if is_list(Value) -> Options ++ Value;
               true -> Options ++ [Value]
            end
    catch _:_ -> Options
    end.
source(Key) ->
    case get(Key) of
        source_error -> error(source_error);
        Value -> Value
    end.
scanner(scanner_error) -> error(scanner_error);
scanner(wrong_scan) -> {scanner, wrong_scan, meta};
scanner(Value) -> {scanned, [Value], meta}.
annotation(Value) -> Value.
parser([wrong_parse, {end_marker, 1}]) -> {parser, wrong_parse};
parser([Value, {end_marker, 1}]) -> {parsed, Value}.
