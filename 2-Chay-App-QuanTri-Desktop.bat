@echo off
chcp 65001 >nul
echo ====================================================================
echo   KHOI DONG UNG DUNG QUAN TRI DESKTOP - HENRY HOMESTAY (WINFORMS)
echo ====================================================================
dotnet build "%~dp0HenryHomestay.Admin\HenryHomestay.Admin.csproj"
if errorlevel 1 (
    echo.
    echo [LOI] Khong the build HenryHomestay.Admin. Hay dong app dang mo (neu co) roi thu lai.
    pause
    exit /b 1
)
cd /d "%~dp0HenryHomestay.Admin\bin\Debug\net10.0-windows"
if not exist "HenryHomestay.Admin.exe" (
    echo.
    echo [LOI] Khong tim thay tap tin thuc thi HenryHomestay.Admin.exe.
    pause
    exit /b 1
)
start "" "HenryHomestay.Admin.exe"
