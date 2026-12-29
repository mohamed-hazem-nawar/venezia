@echo off
chcp 65001 >nul
cd /d "%~dp0"
REM ============================================================
REM   تحديث «الويب الحي»: يسحب آخر كود من GitHub ويعيد التشغيل — في ثواني، من غير بناء exe.
REM   دوس عليه كل ما أقولك إن فيه تحديث جديد.
REM ============================================================
echo ===== سحب آخر تحديث من GitHub =====
git pull origin main
if errorlevel 1 ( echo [خطأ] فشل السحب — تأكد إن النت شغّال و Git متسطّب. & pause & exit /b 1 )

echo ===== تثبيت أي مكتبات جديدة (لو فيه) =====
python -m pip install -r requirements.txt 1>nul 2>nul

echo ===== إعادة تشغيل الويب =====
taskkill /fi "WINDOWTITLE eq VeneziaWebLive*" /t /f >nul 2>&1
timeout /t 2 >nul
start "" "%~dp0web_live_run.bat"

echo.
echo ======================================================
echo  تم التحديث وإعادة التشغيل.
echo  اعمل Refresh (F5) للمتصفح عشان تشوف الجديد.
echo ======================================================
pause
