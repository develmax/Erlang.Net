{module, protected_rows}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 19}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     4}]}.
    {func_info,{atom,protected_rows},{atom,run},1}.
  {label,2}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,12},0,0,{x,1},{list,[]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     13}]}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {call_last,1,{f,6},0}. % finish/1


{function, read, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     15}]}.
    {func_info,{atom,protected_rows},{atom,read},1}.
  {label,4}.
    return.


{function, finish, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     16}]}.
    {func_info,{atom,protected_rows},{atom,finish},1}.
  {label,6}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,0}]}}.
    return.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,protected_rows},{atom,module_info},0}.
  {label,8}.
    {move,{atom,protected_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,protected_rows},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-fun-1-', 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     5}]}.
    {func_info,{atom,protected_rows},{atom,'-run/1-fun-1-'},2}.
  {label,12}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {'try',{y,1},{f,13}}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     7}]}.
    {call,1,{f,4}}. % read/1
    {test,is_tagged_tuple,{f,14},[{x,0},2,{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     9}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{y,0},{x,1}}.
    {call,2,{f,16}}. % '-run/1-lc$^0/1-0-'/2
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,13}.
    {try_case,{y,1}}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,14}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     7}]}.
    {badmatch,{x,0}}.


{function, '-run/1-lc$^0/1-0-', 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     9}]}.
    {func_info,{atom,protected_rows},{atom,'-run/1-lc$^0/1-0-'},2}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tagged_tuple,{f,17},[{x,2},3,{atom,row}]}.
    {get_tuple_element,{x,2},2,{x,3}}.
    {test,is_eq_exact,{f,17},[{x,3},{atom,ready}]}.
    {allocate,3,3}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{y,2}}.
    {get_tuple_element,{x,2},1,{y,0}}.
    {move,{atom,item},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     8}]}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,0},{y,1}}.
    {trim,1,2}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2379/next-probe/protected_rows.erl",
                     9}]}.
    {call,2,{f,16}}. % '-run/1-lc$^0/1-0-'/2
    {test_heap,6,1}.
    {put_tuple2,{x,1},{list,[{atom,result},{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,17}.
    {call_only,2,{f,16}}. % '-run/1-lc$^0/1-0-'/2
  {label,18}.
    {move,{x,1},{x,0}}.
    return.
