-module(beam_shared_tagged_receive).
-export([tagged_loop/2]).
tagged_loop(Key, Observer) ->
    receive
        {packet, _, _} = Message ->
            report(Observer, reported, [Message]),
            tagged_loop(Key, Observer);
        {stopped, Key, _} ->
            done(Observer),
            exit(stopped)
    end.
report(Observer, Tag, [Message]) -> Observer ! {Tag, Message}.
done(Observer) -> Observer ! closed.
