#!/bin/bash
# Puts the current engine on the test emulator, starts the game and prints its log. emu.sh [seconds]
cd "$(dirname "$0")/.."; export MSYS_NO_PATHCONV=1 PYTHONIOENCODING=utf8
A="/c/android-sdk/platform-tools/adb.exe -s emulator-5580"; W=/c/Users/axioo/AppData/Local/Temp/claude/s/413904275839/scratchpad/w
$A push --sync build/linked/. /sdcard/Android/data/com.recomp.rcg1/files/engine/ 2>&1 | tail -1
$A shell am force-stop com.recomp.rcg1; $A logcat -c; $A shell am start -W -n com.recomp.rcg1/.MainActivity >/dev/null
(cd $W; /c/Python311/python.exe -c "import t;t.tap('play',1)"); sleep ${1:-25}
$A logcat -d -s RcgEngine:* AndroidRuntime:E DEBUG:* libc:F | sed -E 's/^.{31}//' > build/emu.txt; (cd $W; /c/Python311/python.exe -c "import t;t.shot('emu')")
