#!/bin/bash
# Monta o APK de teste sem Gradle (aapt2 + javac + d8 + apksigner) e instala no celular do cabo.
set -e; cd "$(dirname "$0")"
export JAVA_HOME=${JAVA_HOME:-$(mise where java@temurin-21.0.13.1+2.0.LTS)}; PATH=$JAVA_HOME/bin:$PATH
SDK=${ANDROID_HOME:-$HOME/Android/Sdk}; BT=$SDK/build-tools/36.0.0; AJ=$SDK/platforms/android-36/android.jar
B=${1:-/tmp/mobilepad-tela-teste}; rm -rf "$B"; mkdir -p "$B/classes"
$BT/aapt2 link -o "$B/base.apk" -I $AJ --manifest AndroidManifest.xml
javac -nowarn --release 17 -classpath $AJ -d "$B/classes" $(find src -name "*.java")
$BT/d8 --lib $AJ --min-api 30 --output "$B" $(find "$B/classes" -name "*.class")
(cd "$B" && zip -q -j base.apk classes.dex)
$BT/zipalign -f 4 "$B/base.apk" "$B/alinhado.apk"
$BT/apksigner sign --ks ~/.android/debug.keystore --ks-pass pass:android --out "$B/tela-teste.apk" "$B/alinhado.apk"
adb install -r "$B/tela-teste.apk"
