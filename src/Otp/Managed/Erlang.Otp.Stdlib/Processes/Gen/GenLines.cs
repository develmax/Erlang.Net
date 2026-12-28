// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
namespace Erlang;

// Code locations in OTP-29.2.1 stdlib/src/gen.erl used for exception frames.
internal static class GenLines
{
    internal const int StartWhere = 110;
    internal const int MonitorReturn = 174;
    internal const int CallClause = 221;
    internal const int SelfCall = 232;
    internal const int LocalDown = 249;
    internal const int TimedReceive = 266;
    internal const int Disconnected = 270;
    internal const int TimedDown = 272;
    internal const int CallTimeout = 279;
    internal const int RequestClause = 312;
    internal const int WaitTimeout = 344;
    internal const int WaitMessage = 347;
    internal const int WaitCollection = 363;
    internal const int EmptyWaitTimeout = 365;
    internal const int WaitCollectionTimeout = 369;
    internal const int ReceiveTimeout = 386;
    internal const int ReceiveMessage = 389;
    internal const int CancelSingle = 394;
    internal const int ReceiveCollection = 411;
    internal const int EmptyReceiveTimeout = 413;
    internal const int ReceiveCollectionTimeout = 417;
    internal const int CancelCollection = 424;
    internal const int BadCollectionKey = 427;
    internal const int InvalidCheck = 452;
    internal const int CheckMessage = 444;
    internal const int CheckCollection = 462;
    internal const int CollectionReply = 477;
    internal const int AbsoluteTimeout = 505;
    internal const int BadTimeout = 510;
    internal const int InvalidSize = 523;
    internal const int DuplicateId = 531;
    internal const int InvalidId = 536;
    internal const int InvalidToList = 544;
    internal const int ReplyClause = 549;
    internal const int StopClause = 562;
    internal const int ProcessClause = 574;
    internal const int Lookup = 578;
    internal const int LookupMissing = 582;
    internal const int RegistryLookup = 589;
    internal const int RegistryLost = 597;
    internal const int RegistryMissing = 600;
    internal const int NodeOffline = 609;
    internal const int InvalidServer = 622;
    internal const int RegisterClause = 624;
    internal const int GlobalRegister = 632;
    internal const int ViaRegister = 637;
    internal const int NameClause = 644;
    internal const int UnregisterClause = 649;
    internal const int ProcNameClause = 664;
    internal const int WrongLocal = 671;
    internal const int NoLocal = 673;
    internal const int NoGlobal = 678;
    internal const int WrongGlobal = 682;
    internal const int NoVia = 687;
    internal const int WrongVia = 691;
    internal const int NoParent = 701;
    internal const int NameAbsent = 709;
    internal const int LookupTimeout = 719;
    internal const int LookupSpawn = 727;
    internal const int LookupHibernate = 735;
    internal const int LookupDebug = 743;
}
