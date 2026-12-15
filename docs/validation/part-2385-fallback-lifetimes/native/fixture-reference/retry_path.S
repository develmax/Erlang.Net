{module, retry_path}.  %% version = 0

{exports, [{arch,1},
           {attempt,2},
           {base,1},
           {cached,0},
           {collect,0},
           {deliver,3},
           {enabled,2},
           {find,2},
           {join,1},
           {module_info,0},
           {module_info,1},
           {platform,0},
           {probe,0},
           {query,0},
           {read,1},
           {report,4},
           {stage,0}]}.

{attributes, [{on_load,[{init,0}]}]}.

{labels, 67}.


{function, init, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     4}]}.
    {func_info,{atom,retry_path},{atom,init},0}.
  {label,2}.
    {move,{atom,ok},{x,0}}.
    return.


{function, probe, 0, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     5}]}.
    {func_info,{atom,retry_path},{atom,probe},0}.
  {label,4}.
    {allocate,2,0}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,root},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     6}]}.
    {call_ext,1,{extfunc,retry_path,base,1}}.
    {test_heap,2,1}.
    {put_list,{x,0},{literal,["sub","demo"]},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     8}]}.
    {call_ext,1,{extfunc,retry_path,join,1}}.
    {move,{integer,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     9}]}.
    {call_ext,2,{extfunc,retry_path,attempt,2}}.
    {move,{x,0},{y,0}}.
    {test,is_tuple,{f,8},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,7},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,failed}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tagged_tuple,{f,7},[{x,0},2,{atom,retry}]}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     12}]}.
    {call_ext,0,{extfunc,retry_path,platform,0}}.
    {test,is_tagged_tuple,{f,5},[{x,0},2,{atom,local}]}.
    {move,{atom,native},{x,0}}.
    {jump,{f,6}}.
  {label,5}.
    {move,{atom,other},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     14}]}.
    {call_ext,1,{extfunc,retry_path,arch,1}}.
  {label,6}.
    {test_heap,6,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{literal,"sub"},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     16}]}.
    {call_ext,1,{extfunc,retry_path,join,1}}.
    {test_heap,2,1}.
    {put_list,{x,0},{literal,["demo*"]},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     17}]}.
    {call_ext,1,{extfunc,retry_path,join,1}}.
    {move,{atom,loader},{x,1}}.
    {call_ext,2,{extfunc,retry_path,find,2}}.
    {test,is_ne_exact,{f,7},[{x,0},nil]}.
    {test_heap,2,0}.
    {put_list,{y,1},{literal,["demo"]},{x,0}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     21}]}.
    {call_ext,1,{extfunc,retry_path,join,1}}.
    {move,{integer,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     22}]}.
    {call_ext_last,2,{extfunc,retry_path,attempt,2},0}.
  {label,7}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,8}.
    {deallocate,2}.
    return.


{function, base, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     26}]}.
    {func_info,{atom,retry_path},{atom,base},1}.
  {label,10}.
    {test,is_eq_exact,{f,9},[{x,0},{atom,root}]}.
    {move,{atom,top},{x,0}}.
    return.


{function, join, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     27}]}.
    {func_info,{atom,retry_path},{atom,join},1}.
  {label,12}.
    return.


{function, attempt, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     28}]}.
    {func_info,{atom,retry_path},{atom,attempt},2}.
  {label,14}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,3}}.
    {test,is_eq_exact,{f,15},[{x,2},{atom,top}]}.
    {test,is_nonempty_list,{f,13},[{x,3}]}.
    {get_tl,{x,3},{x,4}}.
    {test,is_nonempty_list,{f,15},[{x,4}]}.
    {get_tl,{x,4},{x,4}}.
    {test,is_nil,{f,15},[{x,4}]}.
    {test,is_eq_exact,{f,13},[{x,1},{integer,0}]}.
    {bif,get,{f,0},[{atom,initial}],{x,0}}.
    return.
  {label,15}.
    {test,is_nonempty_list,{f,13},[{x,3}]}.
    {get_tl,{x,3},{x,3}}.
    {test,is_nil,{f,13},[{x,3}]}.
    {test,is_eq_exact,{f,13},[{x,1},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,2}]}}.
    return.


{function, platform, 0, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     30}]}.
    {func_info,{atom,retry_path},{atom,platform},0}.
  {label,17}.
    {bif,get,{f,0},[{atom,platform}],{x,0}}.
    return.


{function, arch, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     31}]}.
    {func_info,{atom,retry_path},{atom,arch},1}.
  {label,19}.
    {test,is_eq_exact,{f,18},[{x,0},{atom,other}]}.
    {move,{atom,fallback},{x,0}}.
    return.


{function, find, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     32}]}.
    {func_info,{atom,retry_path},{atom,find},2}.
  {label,21}.
    {test,is_eq_exact,{f,20},[{x,1},{atom,loader}]}.
    {bif,get,{f,0},[{atom,files}],{x,0}}.
    return.


{function, cached, 0, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     33}]}.
    {func_info,{atom,retry_path},{atom,cached},0}.
  {label,23}.
    {allocate,1,0}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,cache},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     34}]}.
    {call_ext,1,{extfunc,retry_path,read,1}}.
    {test,is_eq_exact,{f,27},[{x,0},{atom,empty}]}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     36}]}.
    {call_ext,0,{extfunc,retry_path,stage,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     37}]}.
    {call_ext,0,{extfunc,retry_path,query,0}}.
    {test,is_tuple,{f,25},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,29},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,item}]}.
    {test_heap,2,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     38}]}.
    {call,1,{f,37}}. % use/1
    {test,is_tuple,{f,24},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,28},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,failed}]}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     44}]}.
    {call,1,{f,41}}. % convert/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[converted]}}}}]}}.
    {put_map_assoc,{f,0},
                   {literal,#{}},
                   {x,1},
                   1,
                   {list,[{atom,cause},
                          {y,0},
                          {atom,module},
                          {atom,retry_path}]}}.
    {test_heap,8,2}.
    {put_tuple2,{x,0},{list,[{atom,reason},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,detail},{x,1}]}}.
    {put_list,{x,1},nil,{x,2}}.
    {move,{atom,none},{x,1}}.
    {call_ext_last,3,{extfunc,retry_path,deliver,3},1}.
  {label,24}.
    {test,is_eq_exact,{f,28},[{x,0},{atom,ok}]}.
    {jump,{f,26}}.
  {label,25}.
    {test,is_eq_exact,{f,29},[{x,0},{atom,absent}]}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     39}]}.
    {call,0,{f,39}}. % fallback/0
    {'%',{var_info,{x,0},[{type,{t_atom,[ok]}}]}}.
  {label,26}.
    {move,{atom,result},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     42}]}.
    {call_ext_last,1,{extfunc,retry_path,read,1},1}.
  {label,27}.
    {deallocate,1}.
    return.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     41}]}.
    {case_end,{x,0}}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     37}]}.
    {case_end,{x,0}}.


{function, read, 1, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     48}]}.
    {func_info,{atom,retry_path},{atom,read},1}.
  {label,31}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, stage, 0, 33}.
  {label,32}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     49}]}.
    {func_info,{atom,retry_path},{atom,stage},0}.
  {label,33}.
    {move,{atom,true},{x,1}}.
    {move,{atom,staged},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, query, 0, 35}.
  {label,34}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     50}]}.
    {func_info,{atom,retry_path},{atom,query},0}.
  {label,35}.
    {bif,get,{f,0},[{atom,query}],{x,0}}.
    return.


{function, use, 1, 37}.
  {label,36}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     51}]}.
    {func_info,{atom,retry_path},{atom,use},1}.
  {label,37}.
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nil,{f,36},[{tr,{x,2},{t_list,any,nil}}]}.
    {move,{x,1},{x,0}}.
    return.


{function, fallback, 0, 39}.
  {label,38}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     52}]}.
    {func_info,{atom,retry_path},{atom,fallback},0}.
  {label,39}.
    {move,{atom,ok},{x,0}}.
    return.


{function, convert, 1, 41}.
  {label,40}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     53}]}.
    {func_info,{atom,retry_path},{atom,convert},1}.
  {label,41}.
    {test,is_eq_exact,{f,42},[{x,0},{atom,crash}]}.
    {move,{atom,bad},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,42}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,converted},{x,0}]}}.
    return.


{function, deliver, 3, 44}.
  {label,43}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     55}]}.
    {func_info,{atom,retry_path},{atom,deliver},3}.
  {label,44}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, collect, 0, 46}.
  {label,45}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     56}]}.
    {func_info,{atom,retry_path},{atom,collect},0}.
  {label,46}.
    {allocate,2,0}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,first},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     58}]}.
    {call,1,{f,53}}. % piece/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[failed]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[failed]},
                             2 => {t_atom,[first,second]}}}},
                      {{2,{t_atom,[pass]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[pass]},
                             2 => {t_bitstring,8,false}}}}],
                     none,none}}]}}.
    {move,{x,0},{y,1}}.
    {test,is_tagged_tuple,
          {f,50},
          [{tr,{x,0},
               {t_union,none,none,none,
                        [{{2,{t_atom,[failed]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[failed]},
                                     2 => {t_atom,[first,second]}}}},
                         {{2,{t_atom,[pass]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[pass]},
                                     2 => {t_bitstring,8,false}}}}],
                        none,none}},
           2,
           {atom,pass}]}.
    {move,{atom,second},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     61}]}.
    {call,1,{f,53}}. % piece/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[failed]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[failed]},
                             2 => {t_atom,[first,second]}}}},
                      {{2,{t_atom,[pass]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[pass]},
                             2 => {t_bitstring,8,false}}}}],
                     none,none}}]}}.
    {get_tuple_element,{y,1},1,{y,1}}.
    {move,{x,0},{y,0}}.
    {test,is_tagged_tuple,
          {f,47},
          [{tr,{x,0},
               {t_union,none,none,none,
                        [{{2,{t_atom,[failed]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[failed]},
                                     2 => {t_atom,[first,second]}}}},
                         {{2,{t_atom,[pass]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[pass]},
                                     2 => {t_bitstring,8,false}}}}],
                        none,none}},
           2,
           {atom,pass}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     63}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,0},
                   {list,[{atom,append},
                          1,8,nil,
                          {tr,{y,1},{t_bitstring,8,false}},
                          {atom,all},
                          {atom,binary},
                          2,8,nil,
                          {tr,{x,0},{t_bitstring,8,false}},
                          {atom,all}]}}.
    {call_last,1,{f,58},2}. % finish/1
  {label,47}.
    {move,{atom,context},{x,1}}.
    {move,{atom,level},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     65}]}.
    {call_ext,2,{extfunc,retry_path,enabled,2}}.
    {select_val,{x,0},{f,51},{list,[{atom,false},{f,49},{atom,true},{f,48}]}}.
  {label,48}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,3}}.
    {move,{atom,level},{x,1}}.
    {move,{atom,fmt},{x,2}}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,meta},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     66}]}.
    {call_ext,4,{extfunc,retry_path,report,4}}.
  {label,49}.
    {move,{y,1},{x,0}}.
    {call_last,1,{f,58},2}. % finish/1
  {label,50}.
    {deallocate,2}.
    return.
  {label,51}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     65}]}.
    {case_end,{x,0}}.


{function, piece, 1, 53}.
  {label,52}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     73}]}.
    {func_info,{atom,retry_path},{atom,piece},1}.
  {label,53}.
    {'%',{var_info,{x,0},[{type,{t_atom,[first,second]}}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     74}]}.
    {call_ext,1,{extfunc,retry_path,read,1}}.
    {select_val,{x,0},{f,56},{list,[{atom,a},{f,55},{atom,b},{f,54}]}}.
  {label,54}.
    {move,{literal,{pass,<<2>>}},{x,0}}.
    {deallocate,1}.
    return.
  {label,55}.
    {move,{literal,{pass,<<1>>}},{x,0}}.
    {deallocate,1}.
    return.
  {label,56}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,failed},{y,0}]}}.
    {deallocate,1}.
    return.


{function, finish, 1, 58}.
  {label,57}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     79}]}.
    {func_info,{atom,retry_path},{atom,finish},1}.
  {label,58}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,got},{x,0}]}}.
    return.


{function, enabled, 2, 60}.
  {label,59}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     80}]}.
    {func_info,{atom,retry_path},{atom,enabled},2}.
  {label,60}.
    {bif,get,{f,0},[{atom,enabled}],{x,0}}.
    return.


{function, report, 4, 62}.
  {label,61}.
    {line,[{location,"artifacts/beam-local/part-2384/live-probe/retry_path.erl",
                     81}]}.
    {func_info,{atom,retry_path},{atom,report},4}.
  {label,62}.
    {move,{x,3},{x,1}}.
    {move,{atom,logged},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 64}.
  {label,63}.
    {line,[]}.
    {func_info,{atom,retry_path},{atom,module_info},0}.
  {label,64}.
    {move,{atom,retry_path},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 66}.
  {label,65}.
    {line,[]}.
    {func_info,{atom,retry_path},{atom,module_info},1}.
  {label,66}.
    {move,{x,0},{x,1}}.
    {move,{atom,retry_path},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
