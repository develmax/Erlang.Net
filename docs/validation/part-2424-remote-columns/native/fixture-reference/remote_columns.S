{module, remote_columns}.  %% version = 0

{exports, [{cols,2},
           {get,1},
           {get,2},
           {key,1},
           {module_info,0},
           {module_info,1},
           {open,2},
           {project,3},
           {put,1},
           {put,2},
           {replace,2},
           {run,2}]}.

{attributes, []}.

{labels, 40}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     3}]}.
    {func_info,{atom,remote_columns},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,row}]}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{atom,key},{x,2}}.
    {move,{atom,foo},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     4}]}.
    {apply,1}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,2}}.
    {move,{atom,get},{x,3}}.
    {move,{atom,names},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     5}]}.
    {apply,2}.
    {swap,{y,2},{x,0}}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {get_tl,{x,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,2}.
    {call_ext,2,{extfunc,lists,zip,2}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     6}]}.
    {call,2,{f,38}}. % '-run/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,put},{x,3}}.
    {move,{y,1},{x,0}}.
    {apply_last,2,2}.


{function, replace, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     7}]}.
    {func_info,{atom,remote_columns},{atom,replace},2}.
  {label,4}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,key},{x,2}}.
    {move,{atom,bar},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     8}]}.
    {apply,1}.
    {swap,{y,1},{x,0}}.
    {move,{atom,get},{x,2}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     9}]}.
    {apply,1}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {test_heap,2,1}.
    {get_tl,{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {move,{atom,put},{x,2}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     10}]}.
    {apply_last,1,2}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     9}]}.
    {badmatch,{x,0}}.


{function, cols, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     11}]}.
    {func_info,{atom,remote_columns},{atom,cols},2}.
  {label,7}.
    {allocate,4,2}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3}]}}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,get},{x,3}}.
    {move,{literal,[one,two,three,four,five]},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     12}]}.
    {apply,2}.
    {test,is_nonempty_list,{f,8},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,8},[{x,2}]}.
    {get_list,{x,2},{y,3},{x,2}}.
    {test,is_nonempty_list,{f,8},[{x,2}]}.
    {get_list,{x,2},{y,2},{x,2}}.
    {test,is_nonempty_list,{f,8},[{x,2}]}.
    {get_list,{x,2},{y,1},{x,2}}.
    {test,is_nonempty_list,{f,8},[{x,2}]}.
    {get_list,{x,2},{y,0},{x,2}}.
    {test,is_nil,{f,8},[{x,2}]}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     13}]}.
    {call,1,{f,13}}. % inc/1
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {swap,{y,2},{x,0}}.
    {call,1,{f,13}}. % inc/1
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {swap,{y,1},{x,0}}.
    {call,1,{f,13}}. % inc/1
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {test_heap,7,1}.
    {put_tuple2,{x,0},{list,[{atom,row},{y,2},{y,3},{y,1},{x,0},{y,0}]}}.
    {deallocate,4}.
    return.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     12}]}.
    {badmatch,{x,0}}.


{function, project, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     14}]}.
    {func_info,{atom,remote_columns},{atom,project},3}.
  {label,10}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,a}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,1}}.
    {move,{atom,key},{x,2}}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     15}]}.
    {apply,1}.
    {move,{y,0},{x,2}}.
    {move,{atom,open},{x,3}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     16}]}.
    {apply,2}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,get},{x,3}}.
    {trim,1,1}.
    {move,{atom,key},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     17}]}.
    {apply,2}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,34},1}. % '-project/3-lc$^0/1-0-'/2
  {label,11}.
    {move,{x,1},{x,0}}.
    return.


{function, inc, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     20}]}.
    {func_info,{atom,remote_columns},{atom,inc},1}.
  {label,13}.
    {gc_bif,'+',{f,0},1,[{x,0},{integer,1}],{x,0}}.
    return.


{function, inc_pair, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     21}]}.
    {func_info,{atom,remote_columns},{atom,inc_pair},2}.
  {label,15}.
    {gc_bif,'+',{f,0},2,[{x,0},{x,1}],{x,0}}.
    return.


{function, key, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     22}]}.
    {func_info,{atom,remote_columns},{atom,key},1}.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,k},{x,0}]}}.
    return.


{function, open, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     23}]}.
    {func_info,{atom,remote_columns},{atom,open},2}.
  {label,19}.
    {test,is_eq_exact,{f,18},[{x,0},{literal,{k,a}}]}.
    {test,is_nil,{f,18},[{x,1}]}.
    {move,{integer,10},{x,0}}.
    return.


{function, get, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     24}]}.
    {func_info,{atom,remote_columns},{atom,get},1}.
  {label,21}.
    return.


{function, get, 2, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     25}]}.
    {func_info,{atom,remote_columns},{atom,get},2}.
  {label,23}.
    {test,is_eq_exact,{f,24},[{x,0},{literal,{k,foo}}]}.
    {test,is_eq_exact,{f,24},[{x,1},{atom,names}]}.
    {move,{literal,[a,b]},{x,0}}.
    return.
  {label,24}.
    {move,{x,1},{x,0}}.
    return.


{function, put, 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     28}]}.
    {func_info,{atom,remote_columns},{atom,put},1}.
  {label,26}.
    return.


{function, put, 2, 28}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     29}]}.
    {func_info,{atom,remote_columns},{atom,put},2}.
  {label,28}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,remote_columns},{atom,module_info},0}.
  {label,30}.
    {move,{atom,remote_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,remote_columns},{atom,module_info},1}.
  {label,32}.
    {move,{x,0},{x,1}}.
    {move,{atom,remote_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-project/3-lc$^0/1-0-', 2, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     18}]}.
    {func_info,{atom,remote_columns},{atom,'-project/3-lc$^0/1-0-'},2}.
  {label,34}.
    {test,is_nonempty_list,{f,35},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,2,{f,15}}. % inc_pair/2
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,34}}. % '-project/3-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_number,any},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,35}.
    {test,is_nil,{f,36},[{x,0}]}.
    return.
  {label,36}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/2-lc$^0/1-0-', 2, 38}.
  {label,37}.
    {line,[{location,"artifacts/beam-local/part-2424/next-probe/remote_columns.erl",
                     6}]}.
    {func_info,{atom,remote_columns},{atom,'-run/2-lc$^0/1-0-'},2}.
  {label,38}.
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test,is_nonempty_list,{f,39},[{x,0}]}.
    {allocate,3,2}.
    {move,{x,1},{y,2}}.
    {get_list,{x,0},{x,0},{y,1}}.
    {get_tuple_element,{x,0},0,{y,0}}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{x,0}}.
    {call,3,{f,10}}. % project/3
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,0},{y,1}}.
    {trim,1,2}.
    {move,{x,2},{x,0}}.
    {call,2,{f,38}}. % '-run/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,39}.
    return.
