{module, fold_columns}.  %% version = 0

{exports, [{fields,2},
           {find,4},
           {module_info,0},
           {module_info,1},
           {run,2},
           {step,2}]}.

{attributes, []}.

{labels, 36}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     3}]}.
    {func_info,{atom,fold_columns},{atom,run},2}.
  {label,2}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,keys},{x,1}}.
    {move,{atom,row},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     4}]}.
    {call_ext,2,{extfunc,fold_columns,fields,2}}.
    {swap,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     5}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {bif,tl,{f,0},[{tr,{x,0},{t_list,any,nil}}],{x,1}}.
    {move,{y,1},{x,0}}.
    {call_ext,2,{extfunc,lists,zip,2}}.
    {swap,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     6}]}.
    {call_ext,1,{extfunc,lists,droplast,1}}.
    {call,1,{f,34}}. % '-run/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{2 => {t_atom,[true]}}},
                                  nil}}]}}.
    {call_ext,1,{extfunc,maps,from_list,1}}.
    {test_heap,{alloc,[{words,3},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,7},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},
                   [{fun_type,{t_tuple,2,true,#{2 => {t_map,any,any}}}}]}}.
    {put_tuple2,{x,0},{list,[{y,1},{x,0}]}}.
    {move,{y,0},{x,2}}.
    {swap,{x,0},{x,1}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     7}]}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     8}]}.
    {call,1,{f,29}}. % '-run/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,row},{x,0},{x,0}}.
    {call_ext,1,{extfunc,erlang,list_to_tuple,1}}.
    {test,is_tagged_tuple,
          {f,3},
          [{tr,{x,0},{t_tuple,1,false,#{}}},4,{atom,row}]}.
    {deallocate,0}.
    return.
  {label,3}.
    {badmatch,{x,0}}.


{function, fields, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     9}]}.
    {func_info,{atom,fold_columns},{atom,fields},2}.
  {label,5}.
    {test,is_eq_exact,{f,4},[{x,0},{atom,row}]}.
    {test,is_eq_exact,{f,4},[{x,1},{atom,keys}]}.
    {move,{literal,[a,b,c]},{x,0}}.
    return.


{function, step, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     10}]}.
    {func_info,{atom,fold_columns},{atom,step},2}.
  {label,7}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {test,test_arity,{f,6},[{x,0},2]}.
    {test,is_tuple,{f,6},[{x,1}]}.
    {test,test_arity,{f,6},[{x,1},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_map,{f,8},[{x,1}]}.
    {get_map_elements,{f,8},{tr,{x,1},{t_map,any,any}},{list,[{x,2},{x,4}]}}.
    {test,is_eq_exact,{f,8},[{x,4},{atom,true}]}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{y,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     13}]}.
    {call,1,{f,10}}. % inc/1
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {call,2,{f,12}}. % tag/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{2 => {t_number,any}}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,3},{list,[{y,2},{x,0}]}}.
    {move,{integer,1},{x,1}}.
    {move,{y,0},{x,2}}.
    {trim,1,2}.
    {move,{y,1},{x,0}}.
    {call_ext,4,{extfunc,lists,keyreplace,4}}.
    {swap,{y,1},{x,0}}.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {call_ext,2,{extfunc,maps,remove,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,8}.
    {test_heap,8,3}.
    {put_tuple2,{x,0},{list,[{atom,duplicate},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{x,0}]}}.
    {put_tuple2,{x,0},{list,[{literal,{bad}},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     14}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, inc, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     16}]}.
    {func_info,{atom,fold_columns},{atom,inc},1}.
  {label,10}.
    {gc_bif,'+',{f,0},1,[{x,0},{integer,1}],{x,0}}.
    return.


{function, tag, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     17}]}.
    {func_info,{atom,fold_columns},{atom,tag},2}.
  {label,12}.
    {'%',{var_info,{x,1},[{type,{t_number,any}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, find, 4, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     18}]}.
    {func_info,{atom,fold_columns},{atom,find},4}.
  {label,14}.
    {allocate,5,4}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {move,{x,2},{x,1}}.
    {move,{integer,10},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     19}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,4},{x,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     20}]}.
    {call,2,{f,19}}. % lookup/2
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[item]}}}}]}}.
    {move,{x,0},{y,0}}.
    {test,is_eq_exact,{f,15},[{y,3},{atom,true}]}.
    {move,{atom,true},{x,0}}.
    {jump,{f,17}}.
  {label,15}.
    {test,is_eq,{f,16},[{y,4},{integer,10}]}.
    {move,{atom,true},{x,0}}.
    {jump,{f,17}}.
  {label,16}.
    {move,{y,2},{x,1}}.
    {init_yregs,{list,[{y,2},{y,3}]}}.
    {move,{y,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     21}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
  {label,17}.
    {get_tuple_element,{y,0},2,{x,2}}.
    {move,{y,1},{x,3}}.
    {move,{y,4},{x,1}}.
    {call_last,4,{f,23},5}. % join/4


{function, lookup, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     22}]}.
    {func_info,{atom,fold_columns},{atom,lookup},2}.
  {label,19}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,2}}.
    {move,{integer,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     23}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,20},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,2,false,#{}},
                        none,none}}]}.
    {test,is_tagged_tuple,
          {f,21},
          [{tr,{x,0},{t_tuple,2,false,#{}}},3,{atom,item}]}.
    {deallocate,1}.
    return.
  {label,20}.
    {test_heap,8,0}.
    {put_tuple2,{x,0},{list,[{atom,key},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0}]}}.
    {put_tuple2,{x,0},{list,[{literal,{missing}},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     25}]}.
    {call_ext_last,1,{extfunc,erlang,throw,1},1}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     23}]}.
    {case_end,{x,0}}.


{function, join, 4, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     27}]}.
    {func_info,{atom,fold_columns},{atom,join},4}.
  {label,23}.
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,fold_columns},{atom,module_info},0}.
  {label,25}.
    {move,{atom,fold_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,fold_columns},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,fold_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/2-lc$^1/1-1-', 1, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     8}]}.
    {func_info,{atom,fold_columns},{atom,'-run/2-lc$^1/1-1-'},1}.
  {label,29}.
    {test,is_nonempty_list,{f,31},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,30},[{x,1}]}.
    {test,test_arity,{f,30},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,29}}. % '-run/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,30}.
    {call_only,1,{f,29}}. % '-run/2-lc$^1/1-1-'/1
  {label,31}.
    {test,is_nil,{f,32},[{x,0}]}.
    return.
  {label,32}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/2-lc$^0/1-0-', 1, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2427/next-probe/fold_columns.erl",
                     6}]}.
    {func_info,{atom,fold_columns},{atom,'-run/2-lc$^0/1-0-'},1}.
  {label,34}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,35},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{y,0},{x,0}}.
    {call,1,{f,34}}. % '-run/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{2 => {t_atom,[true]}}},
                                  nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{atom,true}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,35}.
    return.
