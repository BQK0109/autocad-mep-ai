@echo off
chcp 65001 >nul
echo ======================================================
echo   CAI DAT TU DONG NAP - AutoCAD MEP/ELV AI v2.1
echo ======================================================
echo.
echo LUU Y: Hay tat AutoCAD 2023 truoc khi bam phim bat ky!
pause >nul

set "SRC_DIR=%~dp0dist\v2.1.0\AutoCADMepAi.bundle"
set "DST_DIR=%APPDATA%\Autodesk\ApplicationPlugins\AutoCADMepAi.bundle"

if not exist "%SRC_DIR%\Contents\AutoCADMepAi.dll" (
    echo [LOI] Khong tim thay file build tai: %SRC_DIR%
    pause
    exit /b 1
)

if exist "%DST_DIR%" (
    rmdir /s /q "%DST_DIR%"
)

xcopy /e /i /y "%SRC_DIR%" "%DST_DIR%" >nul
if errorlevel 1 (
    echo [LOI] Khong the chep plugin vao %DST_DIR%. Hay kiem tra da tat AutoCAD chua!
    pause
    exit /b 1
)

echo.
echo [THANH CONG] Da cai dat xong vao:
echo   %DST_DIR%
echo.
echo Bay gio ban mo AutoCAD 2023 len va go lenh MEPAI la chay ngay (khong can NETLOAD)!
echo.
pause
