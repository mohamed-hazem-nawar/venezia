"""تشغيل البرنامج تلقائياً مع بدء ويندوز — لكيسة محطة الحضور (الكارت).
بنسجّل مفتاح في HKCU\\...\\Run يفتح البرنامج بوسيط --kiosk فيدخل وضع الكارت لوحده.
آمن: HKCU (مش محتاج صلاحيات أدمن)، وبيشتغل على ويندوز بس."""
from __future__ import annotations
import sys, os

RUN_KEY = r"Software\Microsoft\Windows\CurrentVersion\Run"
APP_NAME = "VeneziaSalesKiosk"


def is_windows() -> bool:
    return sys.platform.startswith("win")


def _exe_command(extra: str = "--kiosk") -> str:
    """أمر التشغيل — لو البرنامج متحزّم exe نستخدم المسار مباشرة، غير كده نشغّل بايثون + main.py."""
    if getattr(sys, "frozen", False):          # PyInstaller / متحزّم
        return f'"{sys.executable}" {extra}'
    script = os.path.abspath(sys.argv[0] if sys.argv and sys.argv[0] else "main.py")
    return f'"{sys.executable}" "{script}" {extra}'


def is_enabled() -> bool:
    """هل البرنامج مسجّل يفتح تلقائياً مع ويندوز؟"""
    if not is_windows():
        return False
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, RUN_KEY) as k:
            winreg.QueryValueEx(k, APP_NAME)
        return True
    except Exception:
        return False


def enable(extra: str = "--kiosk") -> bool:
    """يسجّل البرنامج في بدء تشغيل ويندوز (وضع الكارت). يرجّع True لو اتعمل فعلاً."""
    if not is_windows():
        return False
    try:
        import winreg
        with winreg.CreateKey(winreg.HKEY_CURRENT_USER, RUN_KEY) as k:
            winreg.SetValueEx(k, APP_NAME, 0, winreg.REG_SZ, _exe_command(extra))
        return True
    except Exception:
        return False


def disable() -> bool:
    """يلغي تسجيل الفتح التلقائي."""
    if not is_windows():
        return False
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, RUN_KEY, 0, winreg.KEY_SET_VALUE) as k:
            try:
                winreg.DeleteValue(k, APP_NAME)
            except FileNotFoundError:
                pass
        return True
    except Exception:
        return False
