@echo off
rem MUYEOK 안드로이드 SDK 패키지 설치 (by 무역클로드)
set JAVA_HOME=D:\tools\jdk17
set SDKM=D:\tools\android-sdk\cmdline-tools\latest\bin\sdkmanager.bat
(for /L %%i in (1,1,30) do @echo y) | call %SDKM% --sdk_root=D:\tools\android-sdk --licenses > D:\tools\downloads\android\licenses.log 2>&1
call %SDKM% --sdk_root=D:\tools\android-sdk "platform-tools" "build-tools;35.0.1" "platforms;android-35" "cmake;3.10.2.4988404" "ndk;28.1.13356709" > D:\tools\downloads\android\sdk.log 2>&1
echo SDK EXIT %ERRORLEVEL%
