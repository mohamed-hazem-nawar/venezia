# -*- coding: utf-8 -*-
# ============================================================
#  سيراميكا فينيسيا — Ceramica Venezia ERP
#  © 2026 محمد حازم نوار (Mohamed Hazem Nawar) — جميع الحقوق محفوظة
#  All rights reserved. Proprietary software — see LICENSE.
# ============================================================
import sys, os, traceback
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from PySide6.QtCore import Qt, QTimer
from PySide6.QtGui import QIcon
from PySide6.QtWidgets import QApplication
from sales import db, dbconfig, __version__
from sales.ui import theme
from sales.ui.login import LoginDialog
from sales.ui.main_window import MainWindow
from sales.ui.connection_dialog import ConnectionDialog


def open_database() -> bool:
    """أول تشغيل: يسأل عن مكان البيانات. لو الاتصال فشل: يعرض السبب ويفتح شاشة الاتصال تاني."""
    if not dbconfig.exists():
        if not ConnectionDialog(first_run=True).exec(): return False
    while True:
        try:
            db.init(); return True
        except Exception as e:
            msg = dbconfig.explain(e) if dbconfig.load().get("backend") == "mssql" else f"{e}"
            theme.warn(None, "مقدرتش أفتح قاعدة البيانات:\n\n" + msg + "\n\nهتتفتح شاشة الاتصال عشان تراجع البيانات.")
            if not ConnectionDialog().exec(): return False


def _hook(t, e, tb):
    """أي خطأ وقت الشغل: بيتسجّل، والمستخدم بيشوف رسالة، والبرنامج بيكمّل (كان بيضيع في صمت)."""
    log = os.path.join(db.app_dir(), "error.log")
    try:
        with open(log, "a", encoding="utf-8") as f: f.write(f"\n{__import__('datetime').datetime.now():%d/%m/%Y %H:%M:%S}\n" + "".join(traceback.format_exception(t, e, tb)))
    except OSError: pass
    if getattr(_hook, "busy", False) or QApplication.instance() is None: return
    _hook.busy = True
    try: theme.warn(None, str(e) if isinstance(e, ValueError) else f"حصل خطأ غير متوقع، واللي عملته ممكن يكون ماكمّلش.\n{t.__name__}: {str(e)[:200]}\n\nاتسجّل في: {log}")
    finally: _hook.busy = False


def main():
    sys.excepthook = _hook
    if "--selftest" in sys.argv:                      # فحص الـ EXE على جهاز افتراضي (قاعدة ci_ بس) — sales/selftest.py
        from sales import selftest
        return selftest.run(sys.argv[sys.argv.index("--selftest") + 1])
    # تحديث تلقائي من فولدر السيرفر المحلي — قبل بناء الواجهة.
    # لو فيه نسخة جديدة بيسطّبها ويقفل البرنامج؛ غير كده بيكمّل عادي.
    try:
        from sales import autoupdate
        autoupdate.check_and_apply()
    except Exception:
        pass
    # نمنع Qt من تطبيق وضع ويندوز الداكن من الأساس (شريط العنوان ممكن يفضل غامق بس محتوى البرنامج يفضل فاتح)
    if sys.platform.startswith("win") and "-platform" not in sys.argv:
        sys.argv += ["-platform", "windows:darkmode=1"]
    app = QApplication(sys.argv); app.setLayoutDirection(Qt.RightToLeft)
    from sales.ui import light; light.install(app)      # ألوان فاتحة ثابتة على كل الشاشات والنوافذ — مهما كان وضع ويندوز
    from sales.ui import fit; fit.install(app)          # سكرول + أعمدة متناسقة + نوافذ على قد الشاشة في البرنامج كله

    app.setApplicationVersion(__version__)
    app.setWindowIcon(QIcon(db.resource("assets", "app.ico")))
    from PySide6.QtCore import QStandardPaths
    try: os.chdir(QStandardPaths.writableLocation(QStandardPaths.DesktopLocation) or os.path.expanduser("~"))     # نافذة الحفظ كانت بتفتح على Program Files
    except OSError: pass
    from sales.ui import single
    if not single.first(sys.argv): return 0             # فيه نسخة مفتوحة: اتقال لها تظهر
    if not open_database(): return 0
    if "--kiosk" in sys.argv:                       # كيسة محطة الحضور — تفتح لوحدها في وضع الكارت
        from sales.services import get_setting
        from sales.ui.hr_pages import _KioskWindow
        station = next((a[10:] for a in sys.argv if a.startswith("--station=")), "") or get_setting("kiosk_station", "") or None
        app.setQuitOnLastWindowClosed(True)
        w = _KioskWindow(None, station)             # user=None → الخروج بأي حساب معتمد
        w.showFullScreen()
        return app.exec()
    if "--agent" in sys.argv:                      # وسيط التوقيع (جهاز التوكن)
        from sales.ui.agent_window import AgentWindow
        app.setQuitOnLastWindowClosed(False)
        w = AgentWindow(); w.show(); single.listen(lambda: w)
        if "--minimized" in sys.argv: QTimer.singleShot(1500, w.hide)
        return app.exec()
    from sales import services; services.seed_customers_if_empty(); services.sync_items_catalog(); services.seed_export_agents_if_empty(); services.normalize_sortings(); services.fix_invoice_channels(); __import__('sales.export_sales', fromlist=['x']).seed_price_rules_if_empty()
    from sales import audit; audit.install()
    holder = {}
    single.listen(lambda: holder.get("w"))

    def session(msg=""):
        dlg = LoginDialog()
        if msg: dlg.err.setText(msg)
        if not dlg.exec(): app.quit(); return
        audit.CURRENT = dlg.user.username; audit.log(dlg.user.username, "تسجيل دخول")
        w = MainWindow(dlg.user); holder["w"] = w
        w.logged_out.connect(lambda why: QTimer.singleShot(0, lambda: session(why if "أوتوماتيك" in why else "")))
        w.show()

    app.setQuitOnLastWindowClosed(False)
    session()
    if "w" not in holder: return 0
    return app.exec()


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        log = os.path.join(db.app_dir(), "error.log")
        with open(log, "a", encoding="utf-8") as f: f.write(traceback.format_exc() + "\n")
        try: theme.warn(None, f"حصل خطأ غير متوقع واتسجّل في:\n{log}\n\nابعت الملف ده أو صورة الرسالة.")
        except Exception: pass
        raise
