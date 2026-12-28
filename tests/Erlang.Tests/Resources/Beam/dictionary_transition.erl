-module(dictionary_transition).
-export([replace/2]).

replace(Key, Value) ->
    Before = get(),
    true = garbage_collect(),
    Previous = put(Key, Value),
    After = get(),
    Keys = get_keys(),
    Matching = get_keys(Value),
    Info = process_info(self(), dictionary),
    Removed = erase(),
    undefined = put(Key, reused),
    reused = erase(Key),
    [] = get(),
    true = garbage_collect(),
    {Before, Previous, After, Keys, Matching, Info, Removed}.
