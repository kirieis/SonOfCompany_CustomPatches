@echo off
setlocal enabledelayedexpansion
rem ============================================================================
rem  build_all.bat - Compile every C# mod project (*.csproj) in this repository
rem  into a DLL. Each project folder produces one DLL in .\compiled_dlls\<Name>\
rem
rem  Usage:
rem    build_all.bat                 Compile all projects into .\compiled_dlls\<Name>\
rem    build_all.bat deploy          Compile and copy each DLL to BepInEx\plugins\<Name>\
rem    build_all.bat <Filter>        Compile only projects whose name matches <Filter>
rem
rem  Optional environment overrides (or edit the defaults below):
rem    set LETHAL_COMPANY_MANAGED=C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed
rem    set BEPINEX_DIR=C:\Users\YOU\AppData\Roaming\r2modmanPlus-local\LethalCompany\profiles\SonOfCompany\BepInEx
rem ============================================================================

cd /d "%~dp0"

set "OUT=%~dp0compiled_dlls"
if "%LETHAL_COMPANY_MANAGED%"=="" set "LETHAL_COMPANY_MANAGED=F:\Games\Lethal.Company.v81_ - Copy (2)\Lethal Company_Data\Managed"
if "%BEPINEX_DIR%"=="" set "BEPINEX_DIR=F:\Games\Lethal.Company.v81_ - Copy (2)\BepInEx"
set "GAME_PLUGINS=!BEPINEX_DIR!\plugins"
set "DEPLOY=0"
set "FILTER="

if /i "%~1"=="deploy" (
    set "DEPLOY=1"
    if not "%~2"=="" set "FILTER=%~2"
) else if not "%~1"=="" (
    set "FILTER=%~1"
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET SDK [dotnet] was not found in PATH. Please install the .NET SDK first.
    if /i not "%SONOFCOMPANY_NO_PAUSE%"=="1" pause
    exit /b 1
)

if not exist "!OUT!" mkdir "!OUT!"

set /a TOTAL=0
set /a OK=0
set /a FAIL=0

for /f "delims=" %%P in ('dir /b /s "*.csproj" ^| findstr /v /i /c:"\obj\\" /c:"\bin\\" /c:"\compiled_dlls\\" /c:"\.git\\"') do (
    set "SKIP=0"
    if not "!FILTER!"=="" (
        echo %%~nxP | findstr /i /c:"!FILTER!" >nul
        if errorlevel 1 set "SKIP=1"
    )
    if "!SKIP!"=="0" (
        set /a TOTAL+=1
        set "PROJ_NAME=%%~nP"
        set "STAGE_DIR=!OUT!\._stage_!PROJ_NAME!"
        set "DEST_DIR=!OUT!\!PROJ_NAME!"

        echo.
        echo ===== Building !PROJ_NAME! [%%~nxP] =====
        if exist "!STAGE_DIR!" rmdir /s /q "!STAGE_DIR!"

        dotnet build "%%P" -c Release --no-restore -p:CopyLocalLockFileAssemblies=false -p:LethalCompanyManaged="!LETHAL_COMPANY_MANAGED!" -p:BepInExDir="!BEPINEX_DIR!" -o "!STAGE_DIR!"
        if errorlevel 1 (
            echo [INFO] Retrying with package restore...
            dotnet build "%%P" -c Release -p:CopyLocalLockFileAssemblies=false -p:LethalCompanyManaged="!LETHAL_COMPANY_MANAGED!" -p:BepInExDir="!BEPINEX_DIR!" -o "!STAGE_DIR!"
        )

        if errorlevel 1 (
            echo [FAILED] %%~nxP
            set /a FAIL+=1
        ) else (
            if not exist "!DEST_DIR!" mkdir "!DEST_DIR!"
            del /q "!DEST_DIR!\*" >nul 2>nul
            if exist "!STAGE_DIR!\!PROJ_NAME!.dll" (
                copy /y "!STAGE_DIR!\!PROJ_NAME!.dll" "!DEST_DIR!\" >nul
            ) else (
                for %%D in ("!STAGE_DIR!\*.dll") do (
                    copy /y "%%~fD" "!DEST_DIR!\" >nul
                )
            )
            echo [OK] !PROJ_NAME!.dll  -^>  !DEST_DIR!
            set /a OK+=1

            if "!DEPLOY!"=="1" (
                if not exist "!GAME_PLUGINS!\!PROJ_NAME!" mkdir "!GAME_PLUGINS!\!PROJ_NAME!"
                copy /y "!DEST_DIR!\*.dll" "!GAME_PLUGINS!\!PROJ_NAME!\" >nul
                if exist "%%~dpProulette_spin.mp3" copy /y "%%~dpProulette_spin.mp3" "!GAME_PLUGINS!\!PROJ_NAME!\" >nul
                echo [DEPLOYED] !PROJ_NAME! -^> !GAME_PLUGINS!\!PROJ_NAME!
            )
        )
        if exist "!STAGE_DIR!" rmdir /s /q "!STAGE_DIR!"
    )
)

echo.
echo ============================================================
echo  Projects found: !TOTAL!   Succeeded: !OK!   Failed: !FAIL!
echo  Output folder : !OUT!
echo ============================================================
if !FAIL! GTR 0 (
    if /i not "%SONOFCOMPANY_NO_PAUSE%"=="1" pause
    exit /b 1
)
if /i not "%SONOFCOMPANY_NO_PAUSE%"=="1" pause
exit /b 0
