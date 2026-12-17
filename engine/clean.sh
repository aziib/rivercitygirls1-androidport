#!/bin/bash
# Installs the built app on the test emulator, presses Play and follows the start. clean.sh [seconds]
export MSYS_NO_PATHCONV=1 PYTHONIOENCODING=utf8; A="/c/android-sdk/platform-tools/adb.exe -s emulator-5580"
$A install -r "C:\\Claude\\rcg1-android\\build\\shell\\rcg1-shell.apk" | tail -1; $A shell rm -rf /sdcard/Android/data/com.recomp.rcg1/files/engine; $A logcat -c; $A shell am start -W -n com.recomp.rcg1/.MainActivity >/dev/null; sleep 1
cd /c/Users/axioo/AppData/Local/Temp/claude/s/413904275839/scratchpad/w; /c/Python311/python.exe -c "import t; t.tap('play',1,True) or t.tap('Play',1,True)"; sleep ${1:-40}
$A logcat -d -s RcgEngine:* AndroidRuntime:E DEBUG:* libc:F mono-stdout:* | sed -E 's/^.{31}//' > /c/Claude/rcg1-android/build/emu.txt; /c/Python311/python.exe -c "import t;t.shot('emu')"
