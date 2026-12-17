{module, projected_reads}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{other,1},{reversed,1},{run,1}]}.

{attributes, []}.

{labels, 26}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     3}]}.
    {func_info,{atom,projected_reads},{atom,run},1}.
  {label,2}.
    {call_only,1,{f,22}}. % '-run/1-lc$^0/1-0-'/1


{function, reversed, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     4}]}.
    {func_info,{atom,projected_reads},{atom,reversed},1}.
  {label,4}.
    {call_only,1,{f,17}}. % '-reversed/1-lc$^0/1-0-'/1


{function, other, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     5}]}.
    {func_info,{atom,projected_reads},{atom,other},1}.
  {label,6}.
    {call_only,1,{f,12}}. % '-other/1-lc$^0/1-0-'/1


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,projected_reads},{atom,module_info},0}.
  {label,8}.
    {move,{atom,projected_reads},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,projected_reads},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_reads},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-other/1-lc$^0/1-0-', 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     5}]}.
    {func_info,{atom,projected_reads},{atom,'-other/1-lc$^0/1-0-'},1}.
  {label,12}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {allocate,2,2}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,1},0,{y,0}}.
    {move,{y,0},{x,0}}.
    {call_ext,1,{extfunc,erlang,erase,1}}.
    {swap,{y,1},{x,0}}.
    {call,1,{f,12}}. % '-other/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,13}.
    {call_only,1,{f,12}}. % '-other/1-lc$^0/1-0-'/1
  {label,14}.
    {test,is_nil,{f,15},[{x,0}]}.
    return.
  {label,15}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-reversed/1-lc$^0/1-0-', 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     4}]}.
    {func_info,{atom,projected_reads},{atom,'-reversed/1-lc$^0/1-0-'},1}.
  {label,17}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,18},[{x,1}]}.
    {test,test_arity,{f,18},[{x,1},2]}.
    {allocate,2,2}.
    {get_tuple_element,{x,1},1,{y,1}}.
    {bif,get,{f,0},[{y,1}],{y,0}}.
    {call,1,{f,17}}. % '-reversed/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,18}.
    {call_only,1,{f,17}}. % '-reversed/1-lc$^0/1-0-'/1
  {label,19}.
    {test,is_nil,{f,20},[{x,0}]}.
    return.
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^0/1-0-', 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2484/next-probe/projected_reads.erl",
                     3}]}.
    {func_info,{atom,projected_reads},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,22}.
    {test,is_nonempty_list,{f,24},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,23},[{x,1}]}.
    {test,test_arity,{f,23},[{x,1},3]}.
    {allocate,2,2}.
    {get_tuple_element,{x,1},0,{y,1}}.
    {bif,get,{f,0},[{y,1}],{y,0}}.
    {call,1,{f,22}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,1},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,23}.
    {call_only,1,{f,22}}. % '-run/1-lc$^0/1-0-'/1
  {label,24}.
    {test,is_nil,{f,25},[{x,0}]}.
    return.
  {label,25}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
