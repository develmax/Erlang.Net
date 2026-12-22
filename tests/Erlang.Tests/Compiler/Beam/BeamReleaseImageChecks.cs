using Erlang.Compiler;
using static Erlang.Tests.BeamDocumentationEmissionChecks;

namespace Erlang.Tests;

internal static class BeamReleaseImageChecks
{
    internal const string TestName = "compiler/beam/rebuild-installed-otp-release-images";
    private const string Failure = "Regenerated OTP release image differs: ";

    internal static Task Run()
    {
        // Preserve install-relative filenames. Inferring a build directory
        // from a module name would hide an incorrect include or make rule.
        string[] sources =
        [
            "lib/diameter-2.7.3/src/base/diameter_app.erl",
            "lib/diameter-2.7.3/src/transport/diameter_transport.erl",
            "lib/diameter-2.7.3/src/transport/diameter_tcp_sup.erl",
            "lib/erts-17.1.4/src/erl_tracer.erl",
            "lib/erts-17.1.4/src/prim_buffer.erl",
            "lib/et-1.8/src/et.erl",
            "lib/kernel-11.0.6/src/logger_handler.erl",
            "lib/kernel-11.0.6/src/logger_handler_watcher.erl",
            "lib/stdlib-8.1.3/src/erl_abstract_code.erl",
            "lib/megaco-4.9.2/src/engine/megaco_encoder.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_mib_data.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_error_io.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_user_default.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_notification_delivery_info_receiver.erl",
            "lib/ssl-11.8.1/src/ssl_crl_cache_api.erl",
            "lib/common_test-1.32/src/ct_suite.erl",
            "lib/inets-9.8.3/src/inets_app/inets_service.erl",
            "lib/inets-9.8.3/src/http_lib/http_uri.erl",
            "lib/inets-9.8.3/src/http_client/httpc_handler_sup.erl",
            "lib/megaco-4.9.2/src/engine/megaco_edist_compress.erl",
            "lib/megaco-4.9.2/src/engine/megaco_transport.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_authentication_service.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_discovery_handler.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_error_report.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_get_mechanism.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_mib_storage.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_network_interface.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_network_interface_filter.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_notification_filter.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_set_mechanism.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_network_interface.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_network_interface_filter.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_user.erl",
            "lib/ssh-6.1.1/src/ssh_daemon_channel.erl",
            "lib/ssh-6.1.1/src/ssh_channel.erl",
            "lib/ssh-6.1.1/src/ssh_server_key_api.erl",
            "lib/ssh-6.1.1/src/ssh_client_key_api.erl",
            "lib/ssh-6.1.1/src/ssh_server_channel.erl",
            "lib/ssh-6.1.1/src/ssh_sftpd_file_api.erl",
            "lib/ssh-6.1.1/src/ssh_lsocket_sup.erl",
            "lib/ssh-6.1.1/src/ssh_tcpip_forward_acceptor_sup.erl",
            "lib/ssl-11.8.1/src/ssl_session_cache_api.erl",
            "lib/tftp-1.4/src/tftp.erl",
            "lib/wx-2.7.1/doc/examples/demo/ex_slider.erl",
            "lib/wx-2.7.1/src/gen/wxClipboardTextEvent.erl",
            "lib/wx-2.7.1/src/gen/wx_misc.erl",
            "lib/wx-2.7.1/src/gen/wxDisplay.erl",
            "lib/wx-2.7.1/src/gen/wxDisplayChangedEvent.erl",
            "lib/wx-2.7.1/src/gen/wxInitDialogEvent.erl",
            "lib/wx-2.7.1/src/gen/wxGraphicsObject.erl",
            "lib/wx-2.7.1/src/gen/wxPaintDC.erl",
            "lib/wx-2.7.1/src/gen/wxClientDC.erl",
            "lib/wx-2.7.1/src/gen/wxWindowDC.erl",
            "lib/wx-2.7.1/src/gen/wxBoxSizer.erl",
            "lib/wx-2.7.1/src/gen/wxGraphicsMatrix.erl",
            "lib/wx-2.7.1/src/gen/wxIdleEvent.erl",
            "lib/wx-2.7.1/src/gen/wxPickerBase.erl",
            "lib/wx-2.7.1/src/gen/wxJoystickEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMouseEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSizerFlags.erl",
            "lib/wx-2.7.1/src/gen/wxAuiPaneInfo.erl",
            "lib/wx-2.7.1/src/gen/wxCloseEvent.erl",
            "lib/wx-2.7.1/src/gen/wxEvent.erl",
            "lib/wx-2.7.1/src/gen/wxClipboard.erl",
            "lib/wx-2.7.1/src/gen/wxCaret.erl",
            "lib/wx-2.7.1/src/gen/wxAuiManagerEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFindReplaceData.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellFloatEditor.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellFloatRenderer.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellNumberEditor.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellTextEditor.erl",
            "lib/wx-2.7.1/src/gen/wxTextDataObject.erl",
            "lib/wx-2.7.1/src/gen/wxToolTip.erl",
            "lib/wx-2.7.1/src/gen/wxPalette.erl",
            "lib/wx-2.7.1/src/gen/wxControl.erl",
            "lib/wx-2.7.1/src/gen/wxCommandEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFileDataObject.erl",
            "lib/wx-2.7.1/src/gen/wxPrintData.erl",
            "lib/wx-2.7.1/src/gen/wxTreeEvent.erl",
            "lib/wx-2.7.1/src/gen/wxUpdateUIEvent.erl",
            "lib/wx-2.7.1/src/gen/wxDCOverlay.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellRenderer.erl",
            "lib/wx-2.7.1/src/gen/wxMirrorDC.erl",
            "lib/wx-2.7.1/src/gen/wxNotifyEvent.erl",
            "lib/wx-2.7.1/src/gen/wxAuiNotebookEvent.erl",
            "lib/wx-2.7.1/src/gen/wxBookCtrlEvent.erl",
            "lib/wx-2.7.1/src/gen/wxContextMenuEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFontDialog.erl",
            "lib/wx-2.7.1/src/gen/wxHelpEvent.erl",
            "lib/wx-2.7.1/src/gen/wxNavigationKeyEvent.erl",
            "lib/wx-2.7.1/src/gen/wxOverlay.erl",
            "lib/wx-2.7.1/src/gen/wxPaletteChangedEvent.erl",
            "lib/wx-2.7.1/src/gen/wxQueryNewPaletteEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSetCursorEvent.erl",
            "lib/wx-2.7.1/src/gen/wxShowEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSpinEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSplitterEvent.erl",
            "lib/wx-2.7.1/src/gen/wxStdDialogButtonSizer.erl",
            "lib/wx-2.7.1/src/gen/wxAuiSimpleTabArt.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellBoolRenderer.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellNumberRenderer.erl",
            "lib/wx-2.7.1/src/gen/wxGridCellStringRenderer.erl",
            "lib/wx-2.7.1/src/gen/wxLogNull.erl",
            "lib/wx-2.7.1/src/gen/wxPostScriptDC.erl",
            "lib/wx-2.7.1/src/gen/wxScreenDC.erl",
            "lib/wx-2.7.1/src/gen/wxActivateEvent.erl",
            "lib/wx-2.7.1/src/gen/wxCalendarEvent.erl",
            "lib/wx-2.7.1/src/gen/wxChildFocusEvent.erl",
            "lib/wx-2.7.1/src/gen/wxColourPickerEvent.erl",
            "lib/wx-2.7.1/src/gen/wxDateEvent.erl",
            "lib/wx-2.7.1/src/gen/wxDropFilesEvent.erl",
            "lib/wx-2.7.1/src/gen/wxEraseEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFileDirPickerEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFocusEvent.erl",
            "lib/wx-2.7.1/src/gen/wxFontPickerEvent.erl",
            "lib/wx-2.7.1/src/gen/wxGridEvent.erl",
            "lib/wx-2.7.1/src/gen/wxHtmlLinkEvent.erl",
            "lib/wx-2.7.1/src/gen/wxIconizeEvent.erl",
            "lib/wx-2.7.1/src/gen/wxKeyEvent.erl",
            "lib/wx-2.7.1/src/gen/wxListEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMenuEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMouseCaptureChangedEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMoveEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSashEvent.erl",
            "lib/wx-2.7.1/src/gen/wxScrollEvent.erl",
            "lib/wx-2.7.1/src/gen/wxScrollWinEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSizeEvent.erl",
            "lib/wx-2.7.1/src/gen/wxStyledTextEvent.erl",
            "lib/wx-2.7.1/src/gen/wxWebViewEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMaximizeEvent.erl",
            "lib/wx-2.7.1/src/gen/wxMouseCaptureLostEvent.erl",
            "lib/wx-2.7.1/src/gen/wxPaintEvent.erl",
            "lib/wx-2.7.1/src/gen/wxSysColourChangedEvent.erl",
            "lib/wx-2.7.1/src/gen/wxTaskBarIconEvent.erl",
            "lib/wx-2.7.1/src/gen/wxWindowCreateEvent.erl",
            "lib/wx-2.7.1/src/gen/wxWindowDestroyEvent.erl",
            "lib/asn1-5.5.3/src/asn1ct_rtt.erl",
            "lib/asn1-5.5.3/src/asn1ct_table.erl",
            "lib/observer-2.19/src/cdv_gen_cb.erl",
            "lib/observer-2.19/src/cdv_persistent_cb.erl",
            "lib/observer-2.19/src/cdv_atom_cb.erl",
            "lib/observer-2.19/src/cdv_timer_cb.erl",
            "lib/observer-2.19/src/cdv_fun_cb.erl",
            "lib/observer-2.19/src/cdv_dist_cb.erl",
            "lib/observer-2.19/src/cdv_port_cb.erl",
            "lib/observer-2.19/src/cdv_ets_cb.erl",
            "lib/observer-2.19/src/cdv_mod_cb.erl",
            "lib/observer-2.19/src/cdv_sched_cb.erl",
            "lib/observer-2.19/src/cdv_proc_cb.erl",
            "lib/observer-2.19/src/cdv_bin_cb.erl",
            "lib/observer-2.19/src/cdv_int_tab_cb.erl",
            "lib/observer-2.19/src/cdv_mem_cb.erl",
            "lib/observer-2.19/src/cdv_term_cb.erl",
            "lib/observer-2.19/src/cdv_detail_wx.erl",
            "lib/observer-2.19/src/cdv_html_wx.erl",
            "lib/megaco-4.9.2/src/engine/megaco_config_misc.erl",
            "lib/megaco-4.9.2/src/binary/megaco_ber_encoder.erl",
            "lib/megaco-4.9.2/src/binary/megaco_binary_encoder.erl",
            "lib/megaco-4.9.2/src/binary/megaco_per_encoder.erl",
            "lib/kernel-11.0.6/src/pg2.erl",
            "lib/kernel-11.0.6/src/erl_reply.erl",
            "lib/kernel-11.0.6/src/erl_signal_handler.erl",
            "lib/kernel-11.0.6/src/prim_tty_sighandler.erl",
            "lib/sasl-4.4/src/sasl_report_tty_h.erl",
            "lib/compiler-10.0.10/src/erl_bifs.erl",
            "lib/compiler-10.0.10/src/beam_opcodes.erl",
            "lib/mnesia-4.28/src/mnesia_registry.erl",
            "lib/mnesia-4.28/src/mnesia_checkpoint_sup.erl",
            "lib/mnesia-4.28/src/mnesia_sp.erl",
            "lib/mnesia-4.28/src/mnesia_ext_sup.erl",
            "lib/os_mon-2.12.2/src/os_mon_mib.erl",
            "lib/runtime_tools-2.5.1/src/erts_alloc_config.erl",
            "lib/ftp-1.2.6/src/ftp_app.erl",
            "lib/inets-9.8.3/src/inets_app/inets_app.erl",
            "lib/inets-9.8.3/src/inets_app/inets_lib.erl",
            "lib/inets-9.8.3/src/http_server/httpd_connection_sup.erl",
            "lib/inets-9.8.3/src/http_server/httpd_acceptor_sup.erl",
            "lib/snmp-5.20.7/src/agent/snmpa_discovery_handler_default.erl",
            "lib/snmp-5.20.7/src/misc/snmp_pdus_basic.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_net_if_filter.erl",
            "lib/kernel-11.0.6/src/inet6_tcp_dist.erl",
            "lib/ssl-11.8.1/src/inet6_tls_dist.erl",
            "lib/ssl-11.8.1/doc/examples/src/client_server.erl",
            "lib/ssl-11.8.1/src/ssl_srp_primes.erl",
            "lib/ssl-11.8.1/src/ssl_app.erl",
            "lib/ssl-11.8.1/src/ssl_admin_sup.erl",
            "lib/ssh-6.1.1/src/ssh_no_io.erl",
            "lib/odbc-2.17.3/src/odbc_app.erl",
            "lib/odbc-2.17.3/src/odbc_sup.erl",
            "lib/diameter-2.7.3/src/transport/diameter_etcp_sup.erl",
            "lib/diameter-2.7.3/src/base/diameter_config_sup.erl",
            "lib/diameter-2.7.3/src/base/diameter_watchdog_sup.erl",
            "lib/diameter-2.7.3/src/base/diameter_peer_fsm_sup.erl",
            "lib/diameter-2.7.3/src/base/diameter_service_sup.erl",
            "lib/xmerl-2.2.1/src/xmerl_text.erl",
            "lib/xmerl-2.2.1/src/xmerl_sgml.erl",
            "lib/xmerl-2.2.1/src/xmerl_xpath_lib.erl",
            "lib/xmerl-2.2.1/src/xmerl_xlate.erl",
            "lib/xmerl-2.2.1/src/xmerl_b64Bin_scan.erl",
            "lib/public_key-1.21.10/src/KEMAlgorithmInformation-2023.erl",
            "lib/runtime_tools-2.5.1/src/runtime_tools_sup.erl",
            "lib/kernel-11.0.6/src/disk_log_sup.erl",
            "lib/ssl-11.8.1/src/tls_connection_sup.erl",
            "lib/ssl-11.8.1/src/dtls_connection_sup.erl",
            "lib/ssl-11.8.1/src/dtls_listener_sup.erl",
            "lib/ssl-11.8.1/src/ssl_sup.erl",
            "lib/ssl-11.8.1/src/ssl_connection_sup.erl",
            "lib/ssl-11.8.1/src/ssl_dist_connection_sup.erl",
            "lib/ssl-11.8.1/src/ssl_dist_admin_sup.erl",
            "lib/ssl-11.8.1/src/ssl_dist_sup.erl",
            "lib/ssl-11.8.1/src/ssl_listen_tracker_sup.erl",
            "lib/ssl-11.8.1/src/tls_server_session_ticket_sup.erl",
            "lib/ssl-11.8.1/src/tls_dyn_connection_sup.erl",
            "lib/ssl-11.8.1/src/tls_dist_server_sup.erl",
            "lib/ssl-11.8.1/src/tls_dist_sup.erl",
            "lib/ssl-11.8.1/src/tls_server_sup.erl",
            "lib/ssl-11.8.1/src/tls_sup.erl",
            "lib/ssl-11.8.1/src/dtls_server_sup.erl",
            "lib/ssl-11.8.1/src/dtls_sup.erl",
            "lib/ssl-11.8.1/src/dtls_server_session_cache_sup.erl",
            "lib/ssl-11.8.1/src/ssl_server_session_cache_sup.erl",
            "lib/ssl-11.8.1/src/ssl_upgrade_server_session_cache_sup.erl",
            "lib/ssl-11.8.1/src/ssl_client_session_cache_db.erl",
            "lib/ssl-11.8.1/src/dtls_v1.erl",
            "lib/ssl-11.8.1/src/dtls_socket.erl",
            "lib/ssl-11.8.1/src/inet_epmd_tls_socket.erl",
            "lib/tftp-1.4/src/tftp_app.erl",
            "lib/mnesia-4.28/src/mnesia_app.erl",
            "lib/runtime_tools-2.5.1/src/runtime_tools.erl",
            "lib/stdlib-8.1.3/src/dets_sup.erl",
            "lib/stdlib-8.1.3/src/erl_posix_msg.erl",
            "lib/stdlib-8.1.3/src/shell_default.erl",
            "lib/crypto-5.11/src/crypto_ec_curves.erl",
            "lib/snmp-5.20.7/src/manager/snmpm_user_old.erl",
            "lib/mnesia-4.28/src/mnesia_backend_type.erl"
        ];
        string[] inputs =
        [
            "lib/diameter-2.7.3/include/diameter.hrl",
            "lib/inets-9.8.3/src/http_server/httpd_internal.hrl",
            "lib/kernel-11.0.6/include/dist.hrl",
            "lib/kernel-11.0.6/include/dist_util.hrl",
            "lib/kernel-11.0.6/include/logger.hrl",
            "lib/kernel-11.0.6/include/net_address.hrl",
            "lib/megaco-4.9.2/src/engine/megaco_message_internal.hrl",
            "lib/observer-2.19/src/crashdump_viewer.hrl",
            "lib/observer-2.19/src/observer_defs.hrl",
            "lib/public_key-1.21.10/asn1/KEMAlgorithmInformation-2023.asn1",
            "lib/public_key-1.21.10/include/public_key.hrl",
            "lib/snmp-5.20.7/include/snmp_types.hrl",
            "lib/snmp-5.20.7/src/misc/snmp_debug.hrl",
            "lib/ssh-6.1.1/src/ssh.hrl",
            "lib/ssh-6.1.1/src/ssh_connect.hrl",
            "lib/ssh-6.1.1/src/ssh_transport.hrl",
            "lib/ssl-11.8.1/src/ssl_api.hrl",
            "lib/ssl-11.8.1/src/ssl_cipher.hrl",
            "lib/ssl-11.8.1/src/ssl_handshake.hrl",
            "lib/ssl-11.8.1/src/ssl_internal.hrl",
            "lib/ssl-11.8.1/src/ssl_record.hrl",
            "lib/tftp-1.4/src/tftp.hrl",
            "lib/wx-2.7.1/include/wx.hrl",
            "lib/wx-2.7.1/src/gen/wxe_funcs.hrl",
            "lib/wx-2.7.1/src/wxe.hrl",
            "lib/xmerl-2.2.1/include/xmerl.hrl"
        ];
        var temporary = Directory.CreateTempSubdirectory("erlang-release-beam-");
        try
        {
            CompareSpecMetadata(temporary.FullName, "spec_probe");
            CompareSpecMetadata(temporary.FullName, "beam_qualified_spec_probe");
            CompareImportMetadata(temporary.FullName);
            CompareRecordGuardMetadata(temporary.FullName);
            CompareDebugFunctions(temporary.FullName, "beam_map_catch_debug_probe", 2);
            CompareDebugFunctions(temporary.FullName, "beam_comprehension_debug_probe", 5);
            CompareDebugFunctions(
                temporary.FullName,
                "beam_string_sigils",
                7,
                "beam_string_sigils_debug.beam"
            );
            CompareDebugFunctions(temporary.FullName, "beam_macro_sigil_probe", 1);
            CompareDebugFunctions(temporary.FullName, "beam_grouped_debug_probe", 4);
            CompareDebugFunctions(temporary.FullName, "beam_guard_grouping_probe", 1);
            CompareDebugFunctions(temporary.FullName, "beam_record_wildcard_probe", 1);
            CompareAdjacentStringDebug(temporary.FullName);
            string library = Path.Combine(temporary.FullName, "lib");

            string Stage(string relative)
            {
                string path = Path.Combine(temporary.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(Path.GetFileName(relative)));

                return Path.GetFullPath(path);
            }

            foreach (string input in inputs)
            {
                Stage(input);
            }

            foreach (string relative in sources)
            {
                string path = Stage(relative);
                string application = relative.Split('/')[1];
                string module = Path.GetFileNameWithoutExtension(path);
                byte[] expected = BeamModuleEmissionChecks.Read(module + ".beam");
                var profile = OtpWindowsReleaseProfiles.FindForSource(application, relative, path)
                    ?? throw new InvalidOperationException(Failure + relative);
                var buildProfile = OtpWindowsReleaseProfiles.BindIncludes(
                    library,
                    application,
                    path,
                    profile
                );
                byte[] actual = CodeGeneration.CompileBeamFile(
                    path,
                    otpLibraryDirectory: library,
                    buildProfile: buildProfile
                );
                // OTP 29.2.1 ships erl_tracer from 10.0.4. Keep every shipped chunk except
                // Docs, rebuilt independently with 10.0.10 using the original source path.
                if (module == "erl_tracer")
                {
                    string shipped = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(expected));
                    if (shipped != "CB002C3122B29120D84618754B04C13DB66FDDAFB6B50076F5651E7F4FB55E06")
                        throw new InvalidOperationException(Failure + module);

                    byte[] rebuilt = BeamModuleEmissionChecks.Read("erl_tracer_current_docs.beam");
                    if (!Chunks(expected).Where(chunk => chunk.Id != "Docs")
                        .Select(chunk => (chunk.Id, Convert.ToHexString(chunk.Data)))
                        .SequenceEqual(Chunks(rebuilt).Where(chunk => chunk.Id != "Docs")
                            .Select(chunk => (chunk.Id, Convert.ToHexString(chunk.Data)))))
                    {
                        throw new InvalidOperationException(Failure + module);
                    }

                    expected = rebuilt;
                }

                if (!Matches(expected, actual))
                {
                    throw new InvalidOperationException(Failure + module);
                }
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }

    private static void CompareRecordGuardMetadata(string directory)
    {
        const string source = "beam_record_guard_probe.erl";
        string path = Path.Combine(directory, source);
        File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(source));
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            "/otp/" + source,
            "/otp",
            [],
            []
        );
        byte[] expected = Chunks(BeamModuleEmissionChecks.Read("beam_record_guard_probe_debug.beam")).Single(chunk => chunk.Id == "Dbgi").Data;
        byte[] actual = Chunks(CodeGeneration.CompileBeamFile(path, buildProfile: profile)).Single(chunk => chunk.Id == "Dbgi").Data;
        Term[] functions = Functions(expected);
        if (functions.Length != 3 || !functions.SequenceEqual(Functions(actual)))
        {
            throw new InvalidOperationException(Failure + source + " Dbgi functions");
        }

    }

    private static void CompareDebugFunctions(
        string directory,
        string module,
        int count,
        string? reference = null
    )
    {
        string source = module + ".erl";
        string path = Path.Combine(directory, source);
        File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(source));
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            "/otp/" + source,
            "/otp",
            [],
            []
        );
        byte[] expected = Chunks(BeamModuleEmissionChecks.Read(reference ?? module + ".beam")).Single(chunk => chunk.Id == "Dbgi").Data;
        byte[] actual = Chunks(CodeGeneration.CompileBeamFile(path, buildProfile: profile)).Single(chunk => chunk.Id == "Dbgi").Data;
        Term[] functions = Functions(expected);
        if (functions.Length != count || !functions.SequenceEqual(Functions(actual)))
        {
            throw new InvalidOperationException(Failure + source + " Dbgi functions");
        }
    }

    private static Term[] Functions(byte[] debug) =>
        ExternalTermFormat.Decode(RawEtf(debug)) is TupleTerm { Items: [_, _, TupleTerm { Items: [var forms, _] }] }
            ? Cons.Items(forms).OfType<TupleTerm>()
                .Where(form => form.Items is [Atom { Name: "function" }, _, _, _, _]).ToArray()
            : [];

    private static void CompareImportMetadata(string directory)
    {
        const string source = "beam_import_probe.erl";
        string path = Path.Combine(directory, source);
        File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(source));
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            "/otp/" + source,
            "/otp",
            [],
            []
        );
        byte[] expected = Chunks(BeamModuleEmissionChecks.Read("beam_import_probe_debug.beam")).Single(chunk => chunk.Id == "Dbgi").Data;
        byte[] actual = Chunks(CodeGeneration.CompileBeamFile(path, buildProfile: profile)).Single(chunk => chunk.Id == "Dbgi").Data;
        Term[] imports = ImportForms(expected);
        if (imports.Length != 2 || !imports.SequenceEqual(ImportForms(actual)))
        {
            throw new InvalidOperationException(Failure + source + " Dbgi imports");
        }

        static Term[] ImportForms(byte[] debug) =>
            ExternalTermFormat.Decode(RawEtf(debug)) is TupleTerm { Items: [_, _, TupleTerm { Items: [var forms, _] }] }
                ? Cons.Items(forms).OfType<TupleTerm>()
                    .Where(form => form.Items is [Atom { Name: "attribute" }, _, Atom { Name: "import" }, _]).ToArray()
                : [];
    }

    private static void CompareAdjacentStringDebug(string directory)
    {
        const string source = "beam_adjacent_strings_probe.erl";
        string path = Path.Combine(directory, source);
        File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(source));
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            "/otp/" + source,
            "/otp",
            [],
            []
        );
        byte[] debug = Chunks(CodeGeneration.CompileBeamFile(path, buildProfile: profile)).Single(chunk => chunk.Id == "Dbgi").Data;
        Term decoded = ExternalTermFormat.Decode(RawEtf(debug));
        if (decoded is not TupleTerm { Items: [_, _, TupleTerm { Items: [var forms, _] }] }
            || !Cons.Items(forms).OfType<TupleTerm>().Any(form => form.Items is [
                Atom { Name: "function" }, _, Atom { Name: "text" }, _, var textClauses
            ] && Cons.Items(textClauses).SingleOrDefault() is TupleTerm { Items: [_, _, _, _, var textBody] }
                && Cons.Items(textBody).SingleOrDefault() is TupleTerm { Items: [Atom { Name: "string" }, _, var text] }
                && text.Equals(Term.String("prefix слово")))
            || !Cons.Items(forms).OfType<TupleTerm>().Any(form => form.Items is [
                Atom { Name: "function" }, _, Atom { Name: "binary_text" }, _, var binaryClauses
            ] && Cons.Items(binaryClauses).SingleOrDefault() is TupleTerm { Items: [_, _, _, _, var binaryBody] }
                && Cons.Items(binaryBody).SingleOrDefault() is TupleTerm { Items: [Atom { Name: "bin" }, _, var elements] }
                && Cons.Items(elements).SingleOrDefault() is TupleTerm
                {
                    Items: [Atom { Name: "bin_element" }, _, TupleTerm { Items: [Atom { Name: "string" }, _, var value] }, _, _]
                } && value.Equals(Term.String("onetwo"))))
        {
            throw new InvalidOperationException(Failure + source + " Dbgi");
        }
    }

    private static void CompareSpecMetadata(string directory, string module)
    {
        string source = module + ".erl";
        const string releaseDirectory = "/daily_build/otp_src/spec612";
        string path = Path.Combine(directory, source);
        File.WriteAllBytes(path, BeamModuleEmissionChecks.Read(source));
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            releaseDirectory + "/" + source,
            releaseDirectory,
            [],
            []
        );
        var expected = Chunks(BeamModuleEmissionChecks.Read(module + ".beam")).ToDictionary(chunk => chunk.Id, chunk => chunk.Data);
        var actual = Chunks(CodeGeneration.CompileBeamFile(path, buildProfile: profile)).ToDictionary(chunk => chunk.Id, chunk => chunk.Data);
        if (!Specs(expected["Dbgi"]).SequenceEqual(Specs(actual["Dbgi"]))
            || !RawEtf(expected["Docs"]).AsSpan().SequenceEqual(RawEtf(actual["Docs"])))
        {
            throw new InvalidOperationException(Failure + source);
        }
    }

    private static IEnumerable<Term> Specs(byte[] debug)
    {
        Term decoded = ExternalTermFormat.Decode(RawEtf(debug));
        if (decoded is not TupleTerm { Items: [_, _, TupleTerm { Items: [var forms, _] }] })
        {
            throw new InvalidOperationException(Failure + "Dbgi");
        }

        return Cons.Items(forms).Where(form => form is TupleTerm { Items: [Atom { Name: "attribute" }, _, Atom { Name: "spec" }, _] });
    }

    internal static bool Matches(byte[] expected, byte[] actual)
    {
        if (BeamOtpEtfCompression.HasPinnedCompressor)
        {
            return expected.AsSpan().SequenceEqual(actual);
        }

        var original = Chunks(expected);
        var generated = Chunks(actual);

        return original.Count == generated.Count && original.Zip(generated).All(pair =>
            pair.First.Id == pair.Second.Id && (pair.First.Id is "Docs" or "Dbgi"
                ? RawEtf(pair.First.Data).AsSpan().SequenceEqual(RawEtf(pair.Second.Data))
                : pair.First.Data.AsSpan().SequenceEqual(pair.Second.Data)));
    }
}
