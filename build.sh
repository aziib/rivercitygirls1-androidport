#!/bin/bash
# Builds the app shell with only the installed SDK and JDK (no Gradle downloads needed).
set -e
cd "$(dirname "$0")"
SDK=/c/android-sdk
BT=$SDK/build-tools/36.1.0
JAR=$SDK/platforms/android-36/android.jar
export JAVA_HOME='C:\Program Files\Android\Android Studio\jbr'
JBIN='/c/Program Files/Android/Android Studio/jbr/bin'
O=build/shell
rm -rf $O && mkdir -p $O/classes $O/dex
# Gradle takes the package from the namespace setting; aapt2 needs it in the manifest.
sed 's/<manifest /<manifest package="com.recomp.rcg1" /' app/src/main/AndroidManifest.xml > $O/AndroidManifest.xml
$BT/aapt2.exe compile --dir app/src/main/res -o $O/res.zip
$BT/aapt2.exe link -o $O/base.apk --java $O/gen -I "$(cygpath -m $JAR)" --manifest $O/AndroidManifest.xml \
  --min-sdk-version 29 --target-sdk-version 34 --version-code 1 --version-name 0.1 $O/res.zip
"$JBIN/javac.exe" -nowarn -Xlint:-deprecation --release 17 -cp "$(cygpath -m $JAR)" -d $O/classes app/src/main/java/com/recomp/rcg1/*.java $O/gen/com/recomp/rcg1/R.java
# The engine host for each processor type, and the Mono runtime it loads.
NDK=$SDK/ndk/27.0.12077973/toolchains/llvm/prebuilt/windows-x86_64
for A in arm64-v8a:android-arm64:aarch64 ${X64:+x86_64:android-x64:x86_64}; do
  IFS=: read ABI RID CPU <<< "$A"
  N=runtime/pkg/${RID#android-}/runtimes/$RID/native; L=$O/apk/lib/$ABI; mkdir -p $L
  cp $N/libmonosgen-2.0.so $N/libSystem.*.so $N/libmono-component-marshal-ilgen.so $L/
  $NDK/bin/clang.exe --target=$CPU-linux-android29 -shared -O2 -fPIC -Wl,-z,max-page-size=16384 -I$N/include/mono-2.0 app/src/main/jni/host.c -L$N -lmonosgen-2.0 -llog -lEGL -landroid -o $L/librcghost.so
  $NDK/bin/clang.exe --target=$CPU-linux-android29 -shared -O3 -fPIC -Wl,-z,max-page-size=16384 app/src/main/jni/convert.c -o $L/librcgconv.so
done
# The C# libraries are the same for every processor except the core one, which each runtime brings itself.
mkdir -p $O/apk/assets/framework
F=runtime/pkg/arm64; [ -n "$X64" ] && F=runtime/pkg/x64   # X64=1 makes the emulator build
cp $F/runtimes/*/lib/net8.0/*.dll $F/runtimes/*/native/System.Private.CoreLib.dll $O/apk/assets/framework/
# The game's save files need BinaryFormatter, which Microsoft's Android build leaves out; this is the full library of the same version.
DOTNET_ROOT='C:\Claude\tools\dotnet' /c/Claude/tools/dotnet/dotnet.exe build/rewire/Rewire.dll pure "$(cygpath -m /c/Claude/tools/dotnet/shared/Microsoft.NETCore.App/8.0.34/System.Runtime.Serialization.Formatters.dll)" $O/apk/assets/framework/System.Runtime.Serialization.Formatters.dll
cp build/rewire/{Rewire,Mono.Cecil}.dll build/engine/{RcgEngine,RcgHooks,RcgAndroid}.dll $O/apk/assets/framework/
"$JBIN/jar.exe" cf $O/classes.jar -C $O/classes .
"$JBIN/java.exe" -cp "$(cygpath -m $BT/lib/d8.jar)" com.android.tools.r8.D8 --min-api 29 --lib "$(cygpath -m $JAR)" --output $O/dex $O/classes.jar runtime/pkg/arm64/runtimes/android-arm64/native/libSystem.Security.Cryptography.Native.Android.jar
"$JBIN/jar.exe" uf $O/base.apk -C $O/dex classes.dex -C $O/apk lib -C $O/apk assets
$BT/zipalign.exe -f 4 $O/base.apk $O/aligned.apk
"$JBIN/java.exe" -jar "$(cygpath -m $BT/lib/apksigner.jar)" sign --ks "$(cygpath -m ~/.android/debug.keystore)" \
  --ks-pass pass:android --out $O/rcg1-shell.apk $O/aligned.apk
ls -la $O/rcg1-shell.apk
