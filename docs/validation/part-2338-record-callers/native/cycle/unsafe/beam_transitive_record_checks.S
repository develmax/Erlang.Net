{module, beam_transitive_record_checks}.  %% version = 0

{exports, [{checked,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 12}.


{function, checked, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2338/cycle/unsafe/beam_transitive_record_checks.erl",
                     5}]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,checked},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},2,{atom,entry}]}.
    {move,{atom,again},{x,1}}.
    {call_only,2,{f,4}}. % inspect/2


{function, inspect, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2338/cycle/unsafe/beam_transitive_record_checks.erl",
                     6}]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,inspect},2}.
  {label,4}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[entry]}},
                       {t_tuple,2,true,#{1 => {t_atom,[entry]}}}},
                      {{2,{t_atom,[other]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[other]},
                             2 =>
                                 {t_tuple,2,true,#{1 => {t_atom,[entry]}}}}}}],
                     none,none}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[again,stop]}}]}}.
    {test,is_tagged_tuple,
        {f,3},
        [{tr,{x,0},
             {t_union,none,none,none,
                 [{{2,{t_atom,[entry]}},
                   {t_tuple,2,true,#{1 => {t_atom,[entry]}}}},
                  {{2,{t_atom,[other]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[other]},
                         2 => {t_tuple,2,true,#{1 => {t_atom,[entry]}}}}}}],
                 none,none}},
         2,
         {atom,entry}]}.
    {test,is_eq_exact,{f,5},[{x,1},{atom,stop}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
  {label,5}.
    {call_only,1,{f,7}}. % relay/1


{function, relay, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2338/cycle/unsafe/beam_transitive_record_checks.erl",
                     11}]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,relay},1}.
  {label,7}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[entry]}}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,other},{x,0}]}}.
    {move,{atom,stop},{x,1}}.
    {call_only,2,{f,4}}. % inspect/2


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,module_info},0}.
  {label,9}.
    {move,{atom,beam_transitive_record_checks},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,beam_transitive_record_checks},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
