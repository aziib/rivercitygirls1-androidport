#!/bin/bash
# Builds the engine and connects the game's libraries to it. Usage: make.sh [Managed folder]
cd "$(dirname "$0")" || exit 1
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_ROOT='C:\Claude\tools\dotnet'
D=/c/Claude/tools/dotnet/dotnet.exe; M="${1:-E:\\Games\\RiverCityGirls\\RiverCityGirls_Data\\Managed}"; B=../build
run() { $D build "$1" -c Release -o "$2" 2>&1 | grep -E "error|rror\(s\)" | sort -u | sed 's/ \[C:.*//' | grep -v "0 Error"; return 0; }
[ -f $B/rewire/Rewire.dll ] || run Rewire $B/rewire
[ -d $B/refs ] || $D $B/rewire/Rewire.dll refs "$M" $B/refs
run Engine $B/engine
[ -f $B/engine/RcgAndroid.dll -a -z "$MODS" ] || { run ../managed/RcgAndroid $B/mods; cp $B/mods/Rcg{Hooks,Android}.dll $B/engine/; }   # MODS=1 builds the cheats and the companion again
$D $B/rewire/Rewire.dll link "$M" $B/engine/RcgEngine.dll $B/linked
run PcHost $B/pchost
