# -*- coding: utf-8 -*-
"""فحص ذاتي للبرنامج المبني (EXE) على جهاز افتراضي: VeneziaSales --selftest report.txt
بيشتغل بس لو قاعدة البيانات اسمها بيبدأ بـ ci_ — فعمره ما يفتح بيانات الشركة من غير دخول."""
import sys, time, traceback


def run(path):
    from PySide6.QtWidgets import QApplication
    from PySide6.QtCore import Qt
    from . import db, dbconfig, services as sv
    cfg = dbconfig.load(); out = []; bad = 0
    import faulthandler
    log = open(path + ".log", "w", encoding="utf-8", buffering=1); faulthandler.enable(log)   # لو وقع جوه Qt نعرف أنهي شاشة وأنهي سطر

    def step(name, fn):
        nonlocal bad
        log.write(name + "\n")
        try: r = fn(); out.append(f"OK   {name}" + (f" - {r}" if r else ""))
        except Exception as e: bad += 1; out.append(f"FAIL {name} - {type(e).__name__}: {str(e)[:300]} @ {traceback.format_exc().strip().splitlines()[-3].strip()[:160]}")
    if not str(cfg.get("database", "")).startswith("ci_"): out.append("REFUSED: database name must start with ci_"); bad = 1
    else:
        app = QApplication.instance() or QApplication(sys.argv); app.setLayoutDirection(Qt.RightToLeft); user = None
        from .ui import light, fit; light.install(app); fit.install(app)
        step("connect + tables", lambda: db.init() and None); step("database type", lambda: "SQL Server" if db.is_mssql() else "sqlite" if cfg.get("backend") == "sqlite" else (_ for _ in ()).throw(RuntimeError("asked for SQL Server, got sqlite")))
        def ar(): sv.set_settings({"ci_ar": "سيراميكا فينيسيا — م²"}); assert sv.get_setting("ci_ar") == "سيراميكا فينيسيا — م²", sv.get_setting("ci_ar")
        step("arabic round trip", ar)
        step("catalog", lambda: (sv.seed_customers_if_empty(), sv.sync_items_catalog(), sv.normalize_sortings())[0])
        def login():
            nonlocal user
            user = sv.login("admin", "admin1") or (sv.create_user("admin", "admin1", full_name="ci", is_admin=True) and sv.login("admin", "admin1")); assert user, "login"
        step("login", login)
        if user:
            from .ui.main_window import MainWindow
            w = None
            def win(): nonlocal w; w = MainWindow(user); w.resize(1366, 768); w.show(); app.processEvents()
            step("main window", win); n = 0
            for name in list(w._factory) if w else []:
                def go(): w.go(name); [(app.processEvents(), time.sleep(.005)) for _ in range(4)]
                b0 = bad; step(f"screen {name}", go); n += bad == b0
            out.append(f"screens opened: {n}/{len(w._factory) if w else 0}")
            if w: w.grab().save(path + ".png")
    out.append(f"RESULT {'PASS' if not bad else 'FAIL'} ({bad} failed)")
    with open(path, "w", encoding="utf-8") as f: f.write("\n".join(out))
    return 1 if bad else 0
