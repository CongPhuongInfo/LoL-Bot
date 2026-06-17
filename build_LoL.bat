@echo off
title Build LoLBotReader
echo ============================================
echo  Build LoLBotReader - WinForms x64
echo ============================================

if not exist "libs\OpenCvSharp.dll" (
    echo [!!] Chua co libs\OpenCvSharp.dll - chay setup_libs.bat truoc!
    pause & exit /b 1
)

if not exist "src" mkdir src
if not exist "src\LoLBotReader.vb" (
    echo [!!] Khong tim thay src\LoLBotReader.vb
    pause & exit /b 1
)

set MSBUILD=""
for %%p in (
    "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe"
    "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe"
    "C:\Program Files (x86)\Microsoft Visual Studio\2019\Community\MSBuild\Current\Bin\MSBuild.exe"
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
) do ( if exist %%p ( set MSBUILD=%%p & goto :found ) )
echo [LOI] Khong tim thay MSBuild!
pause & exit /b 1

:found
echo [OK] MSBuild: %MSBUILD%
%MSBUILD% LoLBotReader.vbproj /p:Configuration=Release /p:Platform=x64 /v:minimal /nologo

if %ERRORLEVEL%==0 (
    echo.
    echo  [OK] BUILD THANH CONG!
    echo  Output: build\Release\LoLBotReader.exe
    echo ============================================
    set /p RUN="Chay luon? (y/n): "
    if /i "%RUN%"=="y" start "" "build\Release\LoLBotReader.exe"
) else (
    echo [LOI] Build that bai!
)
pause
