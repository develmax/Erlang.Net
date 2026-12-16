-module(checked_retry).
-export([run/0,load/2,select/0,query/1,candidates/2,report/2]).
run() ->
    Root=?MODULE:query(root),
    File="test",
    Path=filename:join([Root,"bin",File]),
    Status=case ?MODULE:load(Path,initial) of
        ready -> ready;
        {failed,{missing,_}}=Previous ->
            Type=case ?MODULE:select() of
                {selected,_} -> "chosen";
                _ -> ?MODULE:query(default)
            end,
            Dir=filename:join([Root,"bin",Type]),
            Matches=?MODULE:candidates(filename:join([Dir,File ++ "*"]),flag),
            case Matches of
                [] -> Previous;
                _ ->
                    Other=filename:join([Dir,File]),
                    ?MODULE:load(Other,retry)
            end;
        Rest -> Rest
    end,
    case Status of
        ready -> success;
        {failed,{Code,Detail}} ->
            case ?MODULE:query(mode) of
                silent -> success;
                _ -> ?MODULE:report(issue,[Code,Detail]),Status
            end
    end.
load(Path,Key) -> put(Key,Path), get({reply,Key}).
select() -> get(selection).
query(Key) -> get(Key).
candidates(Path,_) -> put(pattern,Path), get(files).
report(Tag,Args) -> put(report,{Tag,Args}).
