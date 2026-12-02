# Remaining Windows OTP release images

Baseline matrix from Part 2094. Counts are normalized matching bodies over reference bodies and do not establish whole-file equality. Function names locate diagnostic cases.

| Priority and compiler layer | Release modules and examples | Next check |
| --- | --- | --- |
| 1. Core comprehension lowering and helper ordering | asn1ct_func (10/21, do_generate/1), scheduler (9/20, utilization/2), cprof (25/34, analyse/2), sys_messages (3/19, quote_source/4) | Separate generated helper identity and filter semantics from frame effects. Compare generated local function tables first. |
| 2. Core alias reuse and BEAM frame allocation across calls | net_adm (12/23, host_file/0), snmp_app (11/17, get_env/0), asn1ct_func (call/3, call_gen/4), cprof (analyse/1), sys_messages (fmt_line/2 and line_to_txt/1), diameter_etcp (19/32, acceptor/3), httpd_script_env (12/22, create_env/3) | Follow matched value and call-result lifetimes. Assign Y homes when a value crosses a clobber. Compare late slot compaction after the register schedule. |
| 3. Guards, exceptions and shared continuations | os_mon (7/14, call/3), log_mf_h (10/17, write_index_file/2, init/1, handle_event/2), net_adm (ping/1), xmerl_sax_old_dom (11/12, build_dom/2) | Prove exception ownership, branch-local and shared roots, and success versus cold stack shape before moving allocation or trim. log_mf_h:read_index_file/1 already matches. |
| 4. Inferred values and branch lowering | scheduler (safe_div/2, percent/1), xmerl_sax_old_dom (start and end element branches), sys_messages (line_to_txt/1), httpd_script_env (which_connect_addr/1) | Preserve arithmetic error and guard failure order, record update freshness and inferred argument types. |
| 5. Whole-file sections | Every image whose code or local function set changes | Recompute type, closure, line, atom and literal sections and compare the entire file. |

EUnit remains the exact whole-file control within the selected 12. Other exact controls are fixed in the separate control manifest.
