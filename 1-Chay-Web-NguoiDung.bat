@echo off
chcp 65001 >nul
echo ====================================================================
echo   KHOI DONG WEB NGUOI DUNG - HENRY HOMESTAY (ASP.NET CORE MVC)
echo   Dia chi truy cap: http://localhost:5188
echo ====================================================================
cd /d "%~dp0HenryHomestay.Web"
dotnet build "%~dp0HenryHomestay.Web\HenryHomestay.Web.csproj"
if errorlevel 1 (
    echo.
    echo [LOI] Khong the build HenryHomestay.Web. Vui long kiem tra loi va thu lai.
    pause
    exit /b 1
)
start "" cmd /c "timeout /t 2 /nobreak >nul & start http://localhost:5188"
dotnet run --no-build --project "%~dp0HenryHomestay.Web\HenryHomestay.Web.csproj" --urls="http://localhost:5188"
pause
