# -*- coding: utf-8 -*-
# ============================================================
#  التحديث التلقائي من فولدر السيرفر المحلي
#  Local-server auto-update for the installed desktop app.
#
#  الفكرة:
#   - جنب ملف VeneziaSales.exe بيبقى فيه ملف اسمه update_source.txt
#     جواه مسار فولدر التحديث على السيرفر (مثلاً \\sa\Venezia-update).
#   - فولدر السيرفر بيبقى فيه:  VeneziaSales_Setup.exe  +  version.txt
#   - أول ما البرنامج يفتح: يقارن version.txt اللي على السيرفر
#     بنسخة البرنامج الحالية. لو مختلفة → فيه تحديث جديد:
#       ينسخ ملف التسطيب لمكان مؤقت، يشغّله بصمت، ويقفل نفسه.
#       الـinstaller بيقفل البرنامج، يحدّث الملفات في Program Files،
#       وبعلامة /AUTORELAUNCH بيرجع يفتح البرنامج لوحده بالنسخة الجديدة.
#   - لو update_source.txt مش موجود → البرنامج يشتغل عادي من غير تحديث.
#   - أي خطأ (السيرفر مش متوصّل، صلاحيات...) → يكمل فتح عادي، مايقفش أبدًا.
# ============================================================
import os
import sys
import shutil
import tempfile
import subprocess


SETUP_NAME = "VeneziaSales_Setup.exe"
VERSION_NAME = "version_sales.txt"
SOURCE_FILE = "update_source.txt"


def _app_dir() -> str:
    """فولدر البرنامج المسطّب (مكان الـexe)."""
    if getattr(sys, "frozen", False):
        return os.path.dirname(sys.executable)
    return os.path.dirname(os.path.abspath(os.path.join(__file__, "..")))


def _read_text(path: str) -> str:
    try:
        with open(path, "r", encoding="utf-8-sig") as fh:
            return fh.read().strip()
    except Exception:
        return ""


def source_folder() -> str:
    """مسار فولدر التحديث — بأولوية:
      (2) الأساسي: من قاعدة البيانات المركزية (إعداد update_folder) — تظبّطه مرة واحدة ويوصل كل الأجهزة.
      (1) الاحتياطي: من ملف update_source.txt جنب الـexe. ولو الملف موجود والقاعدة فاضية،
          بيتسجّل في القاعدة تلقائيًا عشان باقي الأجهزة تاخده من غير أي ملف.
    """
    # (2) الأساسي: قاعدة البيانات المركزية
    try:
        from sales import dbconfig
        if dbconfig.exists():
            try:
                from sales import db
                db.init()
            except Exception:
                pass
            from sales import services
            v = (services.get_setting("update_folder", "") or "").strip()
            if v:
                return v
    except Exception:
        pass
    # (1) الاحتياطي: الملف المحلي — ولو لقيناه نسجّله في القاعدة للمرة الجاية
    f = os.path.join(_app_dir(), SOURCE_FILE)
    if os.path.exists(f):
        file_val = _read_text(f)
        if file_val:
            try:
                from sales import services
                services.set_settings({"update_folder": file_val})
            except Exception:
                pass
            return file_val
    return ""


def _info_box(text: str) -> None:
    """رسالة ويندوز بسيطة (من غير Qt — لسه ما اتفتحش) عشان المستخدم يعرف إيه اللي بيحصل."""
    try:
        import ctypes
        # MB_OK | MB_ICONINFORMATION | MB_SETFOREGROUND | MB_TOPMOST | MB_RTLREADING
        ctypes.windll.user32.MessageBoxW(
            0, text, "سيراميكا فينيسيا — تحديث", 0x40 | 0x10000 | 0x40000 | 0x100000
        )
    except Exception:
        pass


def check_and_apply() -> None:
    """يتنده أول ما البرنامج يفتح، قبل ما الواجهة تتبني."""
    # التحديث للنسخة المسطّبة بس (مش وقت التطوير)
    if not getattr(sys, "frozen", False):
        return
    # على جهاز التوكن (وسيط التوقيع) بيفتح مع الويندوز — ما نزنّش عليه بتحديث وقت الإقلاع
    if "--agent" in sys.argv:
        return

    try:
        src = source_folder()
        if not src:
            return  # مفيش سيرفر تحديث متظبّط → اشتغل عادي

        setup = os.path.join(src, SETUP_NAME)
        ver_file = os.path.join(src, VERSION_NAME)
        if not (os.path.exists(setup) and os.path.exists(ver_file)):
            return

        server_ver = _read_text(ver_file)
        if not server_ver:
            return

        try:
            from sales import __version__ as current_ver
        except Exception:
            current_ver = ""
        current_ver = str(current_ver).strip()

        # نفس الرقم → مفيش جديد
        if server_ver == current_ver:
            return

        # فيه نسخة جديدة — ننسخ ملف التسطيب لمكان مؤقت (السيرفر ممكن يقطع وسط التسطيب)
        tmp_setup = os.path.join(tempfile.gettempdir(), "VeneziaSales_Setup_update.exe")
        try:
            shutil.copy2(setup, tmp_setup)
        except Exception:
            tmp_setup = setup  # لو النسخ فشل نشغّل من على السيرفر مباشرة

        _info_box(
            "فيه نسخة جديدة من البرنامج.\n"
            "هتتسطّب دلوقتي بصمت، وبعدها البرنامج هيفتح لوحده بالنسخة الجديدة.\n\n"
            "لو ويندوز سأل عن الصلاحية، اضغط Yes."
        )

        log = os.path.join(tempfile.gettempdir(), "venezia_update.log")
        # /SILENT تسطيب صامت · /SUPPRESSMSGBOXES من غير أسئلة · /NORESTART ما يعيدش تشغيل الويندوز
        # /AUTORELAUNCH علامة بتخلّي الـinstaller يرجع يفتح البرنامج بعد التسطيب (معرّفة في VeneziaSales.iss)
        subprocess.Popen(
            [tmp_setup, "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART",
             "/AUTORELAUNCH", "/LOG=" + log],
            close_fds=True,
        )
        # نقفل البرنامج عشان الـinstaller يقدر يستبدل الملفات
        os._exit(0)

    except Exception:
        # أي مشكلة → نكمّل فتح البرنامج عادي
        return
