%% Compile the original native_record_SUITE regression to Core before
%% optimization. Retain the real #b_set{} pattern, tuple and fallback.
native_record(Directory) ->
    Source = filename:join(Directory,"native_record_SUITE.erl"),
    {ok,Data} = file:read_file(Source),
    <<"61D38EE79A25E53AC945D4370B8530A326B09590BB77B84FC7AE5FD580D55419">> =
        binary:encode_hex(crypto:hash(sha256,Data)),
    {ok,native_record_SUITE,Core} = compile:file(Source,[to_core0,binary,deterministic,report_errors]),
    [Body] = [T || {V,T} <- cerl:module_defs(Core),cerl:var_name(V) =:= {type_opt_ccc,2}],
    [Choice] = cerl_trees:fold(fun find_choice/2,[],Body),
    Expr = cerl:let_arg(Choice),
    Clauses = cerl:case_clauses(cerl:let_body(Choice)),
    [Record] = cerl:clause_pats(hd(Clauses)),
    record = cerl:type(Record),
    tuple = cerl:type(Expr),
    none = cerl_clauses:match(Record,Expr),
    {Expr,Record,Clauses}.

find_choice(Node,Acc) ->
    case cerl:is_c_let(Node) andalso cerl:is_c_tuple(cerl:let_arg(Node))
        andalso cerl:is_c_case(cerl:let_body(Node)) of
        true -> [Node|Acc];
        false -> Acc
    end.
