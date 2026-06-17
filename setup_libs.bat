@echo off
title Setup Libraries - LoL Stat Reader
setlocal

if not exist "libs"          mkdir libs
if not exist "libs\x64"      mkdir libs\x64
if not exist "libs\tessdata" mkdir libs\tessdata
if not exist "libs\tmp"      mkdir libs\tmp
if not exist "libs\tmp\pkg"  mkdir libs\tmp\pkg

:: ============================================================
:: BUOC 0: Tai nuget.exe neu chua co
:: ============================================================
if not exist "libs\tmp\nuget.exe" (
    echo [INFO] Dang tai nuget.exe...
    powershell -Command "Invoke-WebRequest -Uri 'https://dist.nuget.org/win-x86-commandline/latest/nuget.exe' -OutFile 'libs\tmp\nuget.exe'"
    if not exist "libs\tmp\nuget.exe" (
        echo [!!] Khong tai duoc nuget.exe. Kiem tra ket noi mang.
        pause & exit /b 1
    )
    echo [OK]  nuget.exe san sang.
)

:: ============================================================
:: BUOC 1: Tai OpenCvSharp3-AnyCPU
:: ============================================================
set OCVCACHE=%USERPROFILE%\.nuget\packages\opencvsharp3-anycpu\4.0.0.20181129
set OCVTMP=libs\tmp\pkg\OpenCvSharp3-AnyCPU.4.0.0.20181129

if not exist "%OCVCACHE%\lib\net40\OpenCvSharp.dll" (
    if not exist "%OCVTMP%\lib\net40\OpenCvSharp.dll" (
        echo [INFO] Dang tai OpenCvSharp3-AnyCPU 4.0.0.20181129...
        libs\tmp\nuget.exe install OpenCvSharp3-AnyCPU -Version 4.0.0.20181129 -OutputDirectory "libs\tmp\pkg" -NonInteractive
    )
) else (
    echo [OK]  OpenCvSharp da co trong NuGet cache.
)

:: Chon source: cache truoc, fallback tmp
set OCVSRC=
if exist "%OCVCACHE%\lib\net40\OpenCvSharp.dll" set OCVSRC=%OCVCACHE%
if not defined OCVSRC (
    if exist "%OCVTMP%\lib\net40\OpenCvSharp.dll" set OCVSRC=%OCVTMP%
)
if not defined OCVSRC (
    echo [!!] Khong tim thay OpenCvSharp sau khi tai. Kiem tra ket noi mang.
    goto :tesseract
)

echo [INFO] Copy OpenCvSharp managed DLLs tu: %OCVSRC%
copy "%OCVSRC%\lib\net40\OpenCvSharp.dll"      "libs\" /y >nul 2>&1
copy "%OCVSRC%\lib\net40\OpenCvSharp.Blob.dll" "libs\" /y >nul 2>&1

:: --- Copy OpenCvSharpExtern.dll (native) ---
:: Package OpenCvSharp3-AnyCPU 2018 co the dat file nay o nhieu vi tri khac nhau.
:: Thu tat ca cac path co the:
echo [INFO] Tim va copy OpenCvSharpExtern.dll (native x64)...

set EXTERN_FOUND=0

:: Path 1: build\x64\ (pho bien nhat voi package nay)
if exist "%OCVSRC%\build\x64\OpenCvSharpExtern.dll" (
    copy "%OCVSRC%\build\x64\OpenCvSharpExtern.dll" "libs\" /y >nul 2>&1
    xcopy "%OCVSRC%\build\x64\*"                    "libs\x64\" /y /q >nul 2>&1
    set EXTERN_FOUND=1
    echo [OK]  Tim thay tai build\x64\
)

:: Path 2: lib\net40\x64\ 
if "%EXTERN_FOUND%"=="0" (
    if exist "%OCVSRC%\lib\net40\x64\OpenCvSharpExtern.dll" (
        copy "%OCVSRC%\lib\net40\x64\OpenCvSharpExtern.dll" "libs\" /y >nul 2>&1
        xcopy "%OCVSRC%\lib\net40\x64\*"                    "libs\x64\" /y /q >nul 2>&1
        set EXTERN_FOUND=1
        echo [OK]  Tim thay tai lib\net40\x64\
    )
)

:: Path 3: lib\net40\ (mot so ban dat thang day)
if "%EXTERN_FOUND%"=="0" (
    if exist "%OCVSRC%\lib\net40\OpenCvSharpExtern.dll" (
        copy "%OCVSRC%\lib\net40\OpenCvSharpExtern.dll" "libs\" /y >nul 2>&1
        set EXTERN_FOUND=1
        echo [OK]  Tim thay tai lib\net40\
    )
)

:: Path 4: runtimes\win-x64\native\ (NuGet4+ style)
if "%EXTERN_FOUND%"=="0" (
    if exist "%OCVSRC%\runtimes\win-x64\native\OpenCvSharpExtern.dll" (
        copy "%OCVSRC%\runtimes\win-x64\native\OpenCvSharpExtern.dll" "libs\" /y >nul 2>&1
        xcopy "%OCVSRC%\runtimes\win-x64\native\*"                    "libs\x64\" /y /q >nul 2>&1
        set EXTERN_FOUND=1
        echo [OK]  Tim thay tai runtimes\win-x64\native\
    )
)

:: Path 5: quet de quy toan bo package (last resort)
if "%EXTERN_FOUND%"=="0" (
    echo [INFO] Quet toan bo package de tim OpenCvSharpExtern.dll...
    for /r "%OCVSRC%" %%f in (OpenCvSharpExtern.dll) do (
        echo     Tim thay: %%f
        copy "%%f" "libs\" /y >nul 2>&1
        set EXTERN_FOUND=1
    )
)

if "%EXTERN_FOUND%"=="0" (
    echo [!!] KHONG TIM THAY OpenCvSharpExtern.dll trong package!
)

:: QUAN TRONG: Copy OpenCvSharpExtern.dll ra cung thu muc voi .exe
:: .NET tim native DLL theo PATH va thu muc cua .exe, KHONG tim trong libs\
if exist "libs\OpenCvSharpExtern.dll" (
    copy "libs\OpenCvSharpExtern.dll" "." /y >nul 2>&1
    echo [OK]  Da copy OpenCvSharpExtern.dll ra thu muc hien tai (cung cho voi .exe)
)

:: Copy tat ca DLL trong libs\x64\ ra cung cho (phong khi can)
if exist "libs\x64\*.dll" (
    copy "libs\x64\*.dll" "." /y >nul 2>&1
)

:tesseract
:: ============================================================
:: BUOC 2: Tai Tesseract
:: ============================================================
set TESSCACHE=%USERPROFILE%\.nuget\packages\tesseract\4.1.1
set TESSTMP=libs\tmp\pkg\Tesseract.4.1.1

if not exist "%TESSCACHE%\lib\net40\Tesseract.dll" (
    if not exist "%TESSTMP%\lib\net40\Tesseract.dll" (
        echo [INFO] Dang tai Tesseract 4.1.1...
        libs\tmp\nuget.exe install Tesseract -Version 4.1.1 -OutputDirectory "libs\tmp\pkg" -NonInteractive
    )
) else (
    echo [OK]  Tesseract da co trong NuGet cache.
)

set TESSSRC=
if exist "%TESSCACHE%\lib\net40\Tesseract.dll" set TESSSRC=%TESSCACHE%
if not defined TESSSRC (
    if exist "%TESSTMP%\lib\net40\Tesseract.dll" set TESSSRC=%TESSTMP%
)
if not defined TESSSRC (
    echo [!!] Khong tim thay Tesseract sau khi tai.
    goto :traineddata
)

echo [INFO] Copy Tesseract managed DLL tu: %TESSSRC%
copy "%TESSSRC%\lib\net40\Tesseract.dll" "libs\" /y >nul 2>&1
copy "%TESSSRC%\lib\net40\Tesseract.dll" "."     /y >nul 2>&1

echo [INFO] Copy Tesseract native x64...
if exist "%TESSSRC%\build\x64" (
    xcopy "%TESSSRC%\build\x64\*" "libs\x64\" /y /q >nul 2>&1
    copy  "%TESSSRC%\build\x64\*.dll" "." /y >nul 2>&1
    echo [OK]  Tim thay tai build\x64\
) else if exist "%TESSSRC%\x64" (
    xcopy "%TESSSRC%\x64\*" "libs\x64\" /y /q >nul 2>&1
    copy  "%TESSSRC%\x64\*.dll" "." /y >nul 2>&1
    echo [OK]  Tim thay tai x64\
) else if exist "%TESSSRC%\runtimes\win-x64\native" (
    xcopy "%TESSSRC%\runtimes\win-x64\native\*" "libs\x64\" /y /q >nul 2>&1
    copy  "%TESSSRC%\runtimes\win-x64\native\*.dll" "." /y >nul 2>&1
    echo [OK]  Tim thay tai runtimes\win-x64\native\
) else (
    echo [!!] Khong tim thay Tesseract native DLLs - quet de quy...
    for /r "%TESSSRC%" %%f in (leptonica*.dll tesseract*.dll) do (
        echo     Tim thay: %%f
        copy "%%f" "libs\x64\" /y >nul 2>&1
        copy "%%f" "."         /y >nul 2>&1
    )
)

:traineddata
:: ============================================================
:: BUOC 3: Tai eng.traineddata
:: ============================================================
if not exist "libs\tessdata\eng.traineddata" (
    echo [INFO] Dang tai eng.traineddata...
    powershell -Command "Invoke-WebRequest -Uri 'https://github.com/tesseract-ocr/tessdata/raw/main/eng.traineddata' -OutFile 'libs\tessdata\eng.traineddata'"
    if exist "libs\tessdata\eng.traineddata" (
        echo [OK]  eng.traineddata da tai xong.
    ) else (
        echo [!!] Khong tai duoc eng.traineddata.
    )
) else (
    echo [OK]  eng.traineddata da co.
)

:: ============================================================
:: BUOC 4: Don dep
:: ============================================================
echo [INFO] Don dep thu muc tam...
rmdir /s /q "libs\tmp" >nul 2>&1

:: ============================================================
:: BUOC 5: Ket qua
:: ============================================================
echo.
echo ============================================
echo  Kiem tra libs\
echo ============================================
if exist "libs\OpenCvSharp.dll"          (echo  [OK] libs\OpenCvSharp.dll        ) else (echo  [!!] libs\OpenCvSharp.dll         - THIEU)
if exist "libs\OpenCvSharpExtern.dll"    (echo  [OK] libs\OpenCvSharpExtern.dll  ) else (echo  [!!] libs\OpenCvSharpExtern.dll   - THIEU)
if exist "libs\Tesseract.dll"            (echo  [OK] libs\Tesseract.dll           ) else (echo  [!!] libs\Tesseract.dll            - THIEU)
if exist "libs\tessdata\eng.traineddata" (echo  [OK] libs\tessdata\eng.traineddata) else (echo  [!!] libs\tessdata\eng.traineddata - THIEU)
echo.
echo ============================================
echo  Kiem tra thu muc hien tai (cung voi .exe)
echo ============================================
if exist "OpenCvSharpExtern.dll" (echo  [OK] OpenCvSharpExtern.dll  ) else (echo  [!!] OpenCvSharpExtern.dll  - THIEU ^<^<^< NGUYEN NHAN LOI CHINH)
if exist "Tesseract.dll"         (echo  [OK] Tesseract.dll          ) else (echo  [!!] Tesseract.dll          - co the OK neu dung LoadLibrary)
echo ============================================
echo.

if not exist "OpenCvSharpExtern.dll" (
    echo [!!] CANH BAO: OpenCvSharpExtern.dll khong nam cung voi .exe!
    echo      Day la nguyen nhan cua loi:
    echo      TypeInitializationException - OpenCvSharp.NativeMethods
    echo.
    echo      Hay copy thu cong:
    echo        libs\OpenCvSharpExtern.dll  ->  cung thu muc voi file .exe
    echo.
)

echo [INFO] Setup hoan tat.
echo.
pause
endlocal
