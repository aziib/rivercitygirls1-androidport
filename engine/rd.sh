#!/bin/bash
# rd.sh readall | run <scene> <frames>
cd "$(dirname "$0")"; export DOTNET_ROOT='C:\Claude\tools\dotnet'
timeout ${T:-280} /c/Claude/tools/dotnet/dotnet.exe ../build/pchost/PcHost.dll ../build/linked 'E:\Games\RiverCityGirls\RiverCityGirls_Data' "$@" > ../build/$1.txt 2>&1; echo "exit $?"
