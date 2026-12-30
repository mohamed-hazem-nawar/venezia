@echo off
chcp 65001 >nul
cd /d "%~dp0"
REM ============================================================
REM   تجهيز «الويب الحي» مرة واحدة على السيرفر.
REM   المطلوب قبل كده: Python + Git متسطّبين على السيرفر،
REM   والكود متنزّل بـ:  git clone https://github.com/mohamed-hazem-nawar/venezia
REM   وبعدها تدخل فولدر:  venezia\python   (الويب بقى جوه فولدر python في الريبو الموحّد)
REM   شغّل الملف ده مرة واحدة من جوه فولدر python بعد التنزيل.
REM ============================================================
echo ===== التأكد من Python =====
python --version 1>nul 2>nul
if errorlevel 1 (
  echo [خطأ] Python مش متسطّب. نزّله من python.org وعلّم Add to PATH، وبعدين شغّل الملف ده تاني.
  pause & exit /b 1
)
echo ===== التأكد من Git =====
git --version 1>nul 2>nul
if errorlevel 1 (
  echo [خطأ] Git مش متسطّب. نزّله من git-scm.com، وبعدين شغّل الملف ده تاني.
  pause & exit /b 1
)
echo ===== تثبيت مكتبات البرنامج =====
python -m pip install --upgrade pip
python -m pip install -r requirements.txt
if errorlevel 1 ( echo [خطأ] فشل تثبيت المكتبات. & pause & exit /b 1 )
echo.
echo ======================================================
echo  تم التجهيز.
echo  - لتشغيل الويب:        web_live_run.bat
echo  - لتحديثه من GitHub:   web_live_update.bat
echo ======================================================
pause
