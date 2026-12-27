// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class FilenameLines
{
    internal const int Cwd = 182;
    internal const int AbsnameBaseBytes = 193;
    internal const int AbsnamePathBytes = 195;
    internal const int AbsnameType = 198;
    internal const int AbsolutePath = 204;
    internal const int Volume = 206;
    internal const int VolumeClause = 211;
    internal const int VolumeBinaryRelative = 216;
    internal const int VolumeBinaryDirectory = 220;
    internal const int VolumeBinaryFallback = 224;
    internal const int VolumeRelative = 230;
    internal const int VolumeDirectory = 234;
    internal const int VolumeFallback = 238;
    internal const int JoinAbsolute = 256;
    internal const int BasenameFlatten = 293;
    internal const int BasenameClause = 314;
    internal const int BasenameExtBytes = 373;
    internal const int BasenamePathBytes = 375;
    internal const int BasenameArg = 395;
    internal const int BasenameSuffix = 396;
    internal const int BasenameSuffixClause = 401;
    internal const int DirnameFlatten = 472;
    internal const int DirnameClause = 475;
    internal const int ExtensionFlatten = 571;
    internal const int ExtensionClause = 574;
    internal const int JoinClause = 620;
    internal const int JoinPair = 621;
    internal const int JoinTwoClause = 638;
    internal const int JoinSecondBytes = 645;
    internal const int JoinFirstBytes = 647;
    internal const int JoinListClause = 664;
    internal const int JoinListConcat = 688;
    internal const int AppendSecond = 744;
    internal const int AppendFirst = 746;
    internal const int AppendList = 748;
    internal const int PathClause = 784;
    internal const int UnixInline = 799;
    internal const int WinFirst = 806;
    internal const int WinSecond = 810;
    internal const int WinThird = 827;
    internal const int RootFlatten = 855;
    internal const int RootClause = 858;
    internal const int RootSuffixBytes = 898;
    internal const int RootNameBytes = 900;
    internal const int RootArg = 902;
    internal const int RootSuffix = 903;
    internal const int RootSuffixClause = 906;
    internal const int SplitFlatten = 948;
    internal const int SplitClause = 1021;
    internal const int NativeJoin = 1059;
    internal const int FlattenClause = 1098;
    internal const int FlattenList = 1099;
    internal const int FlattenAtom = 1101;
    internal const int FlattenTail = 1103;
    internal const int Encode = 1110;
    internal const int EncodeError = 1112;
    internal const int BasedirClause = 1141;
    internal const int BasedirOptions = 1332;
    internal const int BasedirName = 1336;
    internal const int BasedirBase = 1337;
    internal const int BasedirLinuxClause = 1380;
    internal const int BasedirDarwinClause = 1401;
    internal const int NoAppData = 1433;
    internal const int BasedirWindowsClause = 1442;
    internal const int GetEnv = 1463;
    internal const int Home = 1475;
    internal const int ValidateClause = 1495;
}
