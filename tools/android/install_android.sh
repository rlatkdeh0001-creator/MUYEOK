#!/usr/bin/env bash
# MUYEOK 안드로이드(Gradle) 빌드 도구 설치 (by 무역클로드). 모두 D:/tools 아래.
set -e
DL=D:/tools/downloads/android; mkdir -p $DL
cd $DL
echo "== JDK 17"
[ -f jdk17.zip ] || curl -sSL -o jdk17.zip "https://api.adoptium.net/v3/binary/latest/17/ga/windows/x64/jdk/hotspot/normal/eclipse?project=jdk"
if [ ! -d D:/tools/jdk17 ]; then unzip -q jdk17.zip -d D:/tools/jdk17_tmp && mv D:/tools/jdk17_tmp/* D:/tools/jdk17 && rmdir D:/tools/jdk17_tmp; fi
D:/tools/jdk17/bin/java.exe -version
echo "== Android cmdline-tools"
[ -f cmdtools.zip ] || curl -sSL -o cmdtools.zip "https://dl.google.com/android/repository/commandlinetools-win-13114758_latest.zip"
if [ ! -d D:/tools/android-sdk/cmdline-tools/latest ]; then mkdir -p D:/tools/android-sdk/cmdline-tools; unzip -q cmdtools.zip -d D:/tools/android-sdk/cmdline-tools/_t && mv D:/tools/android-sdk/cmdline-tools/_t/cmdline-tools D:/tools/android-sdk/cmdline-tools/latest && rmdir D:/tools/android-sdk/cmdline-tools/_t; fi
export JAVA_HOME=D:/tools/jdk17
SDKM='D:\tools\android-sdk\cmdline-tools\latest\bin\sdkmanager.bat'
yes | cmd //c "$SDKM --sdk_root=D:\\tools\\android-sdk --licenses" > $DL/licenses.log 2>&1 || true
cmd //c "$SDKM --sdk_root=D:\\tools\\android-sdk platform-tools build-tools;35.0.1 platforms;android-35 cmake;3.10.2.4988404 ndk;28.1.13356709" > $DL/sdk.log 2>&1
tail -3 $DL/sdk.log
ls D:/tools/android-sdk
echo "== Godot 4.6.3 mono export templates"
T="$APPDATA/Godot/export_templates/4.6.3.stable.mono"
[ -f tpl.tpz ] || curl -sSL -o tpl.tpz "https://github.com/godotengine/godot/releases/download/4.6.3-stable/Godot_v4.6.3-stable_mono_export_templates.tpz"
if [ ! -f "$T/android_source.zip" ]; then mkdir -p "$T"; unzip -q -o tpl.tpz -d $DL/tpl && cp -r $DL/tpl/templates/* "$T/"; fi
ls "$T" | grep -i android
echo "ALL DONE"
