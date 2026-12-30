# -*- coding: utf-8 -*-
"""
مشغّل نسخة الويب كـ exe — سيراميكا فينيسيا
بيرفع سيرفر الويب ويتوصّل على الـ SQL Server. (بيشتغل على SQL Server بس — مفيش SQLite.)

الاتصال بقاعدة البيانات:
  - بيقرا سطر الاتصال من ملف «web_config.txt» اللي جنب الـ exe.
  - لازم يكون فيه سطر SQL Server صح، وإلا البرنامج بيوقف ويطلب تظبيطه:
      mssql+pyodbc://USER:PASS@SERVER/DBNAME?driver=ODBC+Driver+17+for+SQL+Server

بعد ما يشتغل: افتح المتصفح على http://127.0.0.1:8000
ومن أجهزة الشبكة: http://آي-بي-الجهاز:8000
"""
import os
import sys

FROZEN = getattr(sys, "frozen", False)
HERE = os.path.dirname(os.path.abspath(sys.executable if FROZEN else __file__))

# نخلي موديولات الويب (app.py / pages_full.py) في المسار
if FROZEN:
    sys.path.insert(0, os.path.join(sys._MEIPASS, "web"))
    sys.path.insert(0, sys._MEIPASS)
else:
    sys.path.insert(0, os.path.join(HERE, "web"))
    sys.path.insert(0, HERE)


BACKUP_HOUR = 0  # الساعة 12 بالليل (منتصف الليل)
KEEP_DAYS = 30   # يمسح النسخ الأقدم من كده


def _backup_root():
    d = os.path.join(HERE, "Backups")
    os.makedirs(os.path.join(d, "database"), exist_ok=True)
    os.makedirs(os.path.join(d, "web_files"), exist_ok=True)
    return d


def _backup_once():
    """ياخد نسخة من قاعدة البيانات + كل ملفات الويب، ويحذف الأقدم من 30 يوم."""
    import datetime as _dt
    import shutil as _sh
    import zipfile as _zip
    ts = _dt.datetime.now().strftime("%Y-%m-%d_%H%M")
    root = _backup_root()
    url = os.environ.get("VENEZIA_DB", "")
    # 1) قاعدة البيانات
    try:
        if url.lower().startswith("mssql"):
            import re as _re
            from sales import db as _db
            m = _re.search(r"/([^/?]+)(?:\?|$)", url)
            dbname = m.group(1) if m else "VeneziaSales"
            bak = os.path.join(root, "database", f"{dbname}_{ts}.bak").replace("\\", "/")
            # AUTOCOMMIT: SQL Server بيرفض النسخ الاحتياطي جوه معاملة + لازم نستنى كل رسايله عشان النسخة تكمل
            with _db._engine.connect().execution_options(isolation_level="AUTOCOMMIT") as cn:
                cur = cn.connection.cursor(); cur.execute(f"BACKUP DATABASE [{dbname}] TO DISK=N'{bak}' WITH INIT")
                while cur.nextset(): pass
                cur.close()
        elif url.lower().startswith("sqlite"):
            path = url.split("sqlite:///")[-1].lstrip("/")
            if os.name != "nt":
                path = "/" + path
            if os.path.exists(path):
                _sh.copy2(path, os.path.join(root, "database", f"data_{ts}.db"))
    except Exception as e:
        print("⚠ نسخة قاعدة البيانات فشلت:", str(e)[:150])
    # 2) ملفات الويب كلها (ومعاها web_config.txt)
    try:
        zp = os.path.join(root, "web_files", f"VeneziaWeb_{ts}.zip")
        broot = os.path.abspath(root)
        with _zip.ZipFile(zp, "w", _zip.ZIP_DEFLATED) as z:
            for base, _dirs, files in os.walk(HERE):
                if os.path.abspath(base).startswith(broot):
                    continue  # ماننسخش فولدر النسخ نفسه
                for f in files:
                    fp = os.path.join(base, f)
                    try:
                        z.write(fp, os.path.relpath(fp, HERE))
                    except Exception:
                        pass
    except Exception as e:
        print("⚠ نسخة ملفات الويب فشلت:", str(e)[:150])
    # 3) حذف النسخ الأقدم من 30 يوم
    import time as _t
    cutoff = _t.time() - KEEP_DAYS * 86400
    for sub in ("database", "web_files"):
        p = os.path.join(root, sub)
        for f in os.listdir(p):
            fp = os.path.join(p, f)
            try:
                if os.path.isfile(fp) and os.path.getmtime(fp) < cutoff:
                    os.remove(fp)
            except Exception:
                pass
    print(f"✅ نسخة احتياطية اتعملت: {root}")


def _backup_scheduler():
    """ياخد نسخة كل يوم الساعة 12 بالليل، لوحده."""
    import datetime as _dt
    import time as _t
    while True:
        now = _dt.datetime.now()
        nxt = now.replace(hour=BACKUP_HOUR, minute=0, second=0, microsecond=0)
        if nxt <= now:
            nxt += _dt.timedelta(days=1)
        _t.sleep(max(60, (nxt - now).total_seconds()))
        try:
            _backup_once()
        except Exception as e:
            print("⚠ النسخ التلقائي فشل:", str(e)[:150])


def _check_update():
    """تحديث تلقائي للويب على جهاز السيرفر نفسه — مش من فولدر الشير بتاع البرنامجين.

    الويب سيرفر واحد (مش أجهزة كتير)، فالتحديث بيتعمل على السيرفر مباشرة:
    بتحط ملف Venezia_Web.zip (زي ما هو من الـRelease) في فولدر محلي جنب الويب اسمه «update».
    أول ما الويب يفتح (بيفتح لوحده عند إقلاع الجهاز) بيلاقي الزيب → يفك الضغط،
    يبدّل ملفاته مع الحفاظ على web_config.txt، يمسح الزيب، ويرجع يفتح بالنسخة الجديدة.
    فولدر الشير على الشبكة (\\sa\\Venezia-update) مخصص للبرنامجين المكتبيين بس — الويب مالوش دعوة بيه.
    """
    if not FROZEN or os.name != "nt":
        return
    try:
        updir = os.path.join(HERE, "update")
        zip_path = os.path.join(updir, "Venezia_Web.zip")
        if not os.path.exists(zip_path):
            return  # مفيش نسخة جديدة متحطّة → اشتغل عادي

        # فك الزيب لمكان مؤقت
        import tempfile as _tmp, zipfile as _zip, shutil as _sh, subprocess as _sp
        staging = os.path.join(_tmp.gettempdir(), "venezia_web_new")
        _sh.rmtree(staging, ignore_errors=True)
        os.makedirs(staging, exist_ok=True)
        with _zip.ZipFile(zip_path) as z:
            z.extractall(staging)
        inner = os.path.join(staging, "Venezia_Web")
        new_dir = inner if os.path.isdir(inner) else staging

        exe = sys.executable
        exe_name = os.path.basename(exe)
        install_dir = os.path.dirname(exe)
        # سكريبت: يستنى الويب يقفل → يبدّل الملفات (مع الحفاظ على web_config.txt) → يمسح الزيب → يفتح تاني
        bat = os.path.join(_tmp.gettempdir(), "venezia_web_update.bat")
        with open(bat, "w", encoding="utf-8") as f:
            f.write(
                "@echo off\r\n"
                "chcp 65001 >nul\r\n"
                "timeout /t 2 /nobreak >nul\r\n"
                ":wait\r\n"
                f'tasklist /fi "imagename eq {exe_name}" | find /i "{exe_name}" >nul '
                "&& (timeout /t 1 /nobreak >nul & goto wait)\r\n"
                f'if exist "{install_dir}\\web_config.txt" copy /y "{install_dir}\\web_config.txt" "%TEMP%\\venezia_web_config_keep.txt" >nul\r\n'
                f'xcopy /e /i /y "{new_dir}\\*" "{install_dir}\\" >nul\r\n'
                f'if exist "%TEMP%\\venezia_web_config_keep.txt" copy /y "%TEMP%\\venezia_web_config_keep.txt" "{install_dir}\\web_config.txt" >nul\r\n'
                f'del /q "{zip_path}" >nul 2>&1\r\n'
                f'start "" "{exe}"\r\n'
                'del "%~f0"\r\n'
            )
        _sp.Popen(["cmd.exe", "/c", bat], close_fds=True, creationflags=0x08000000)  # CREATE_NO_WINDOW
        os._exit(0)  # اقفل عشان السكريبت يقدر يبدّل الملفات
    except Exception:
        return  # أي مشكلة → كمّل تشغيل عادي


def _ensure_autostart():
    """يسجّل البرنامج يشتغل لوحده كل ما الجهاز يفتح (ويندوز، من غير أدمن)."""
    if os.name != "nt" or not FROZEN:
        return
    try:
        import winreg
        exe = f'"{sys.executable}"'
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,
                            r"Software\Microsoft\Windows\CurrentVersion\Run", 0, winreg.KEY_SET_VALUE) as key:
            winreg.SetValueEx(key, "VeneziaWeb", 0, winreg.REG_SZ, exe)
    except Exception:
        pass


def _read_db_url():
    """بيقرا سطر الاتصال بـ SQL Server من web_config.txt — من غير أي رجوع لـ SQLite."""
    cfg = os.path.join(HERE, "web_config.txt")
    if os.path.exists(cfg):
        try:
            with open(cfg, encoding="utf-8-sig") as f:
                for line in f:
                    line = line.strip()
                    if line and not line.startswith("#"):
                        return line
        except Exception:
            pass
    return ""  # مفيش اتصال — البرنامج هيوقف ويطلب تظبيط SQL Server


def sql_check(report):
    """فحص الويب على SQL Server حقيقي: Venezia_Web --check-sql report.txt (بيانات الدخول من متغيرات البيئة VSQL_*).
    بيشتغل على قاعدة تجربة اسمها ci_web بس — عمره ما يلمس قاعدة الشركة ولا web_config.txt."""
    import re, traceback, datetime as dt
    from urllib.parse import quote_plus
    out, bad = [], [0]
    def step(name, fn):
        try: r = fn(); out.append(f"OK    {name}" + (f" — {r}" if r else ""))
        except Exception as e: bad[0] += 1; out.append(f"FAIL  {name} — {type(e).__name__}: {str(e)[:400]} @ {traceback.format_exc().strip().splitlines()[-3].strip()[:200]}")
        print(out[-1], flush=True)
    from sales import db, dbconfig as dc, services as sv, cycle as cy
    lite = os.environ.get("VSQL_SQLITE", ""); user = os.environ.get("VSQL_USER", "")
    cfg = dict(dc.DEFAULT, backend="mssql", server=os.environ.get("VSQL_SERVER", r".\SQLEXPRESS"), database="ci_web", auth="sql" if user else "windows", username=user, password_enc=dc.protect(os.environ.get("VSQL_PW", "")) if user else "")
    def create():
        if lite: return "SQLite (اختبار داخلي)"
        import pyodbc
        con = pyodbc.connect(dc.odbc_string(cfg, database="master"), autocommit=True, timeout=10); cur = con.cursor()
        ver = cur.execute("SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(40))").fetchone()[0]
        cur.execute("IF DB_ID('ci_web') IS NOT NULL BEGIN ALTER DATABASE [ci_web] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [ci_web]; END"); con.close(); dc.ensure_database(cfg); return f"إصدار {ver} — {dc.pick_driver()}"
    step("الاتصال وعمل قاعدة التجربة ci_web", create)
    if not bad[0]:
        url = "sqlite:///" + lite if lite else dc.url(cfg, ""); os.environ["VENEZIA_DB"] = url
        step("إنشاء الجداول", lambda: db.init(url) and None); step("التشغيل التاني مابيكسرش حاجة", lambda: db.init(url) and None)
        step("الكتالوج والعملاء", lambda: f"{sv.seed_items_if_empty()} صنف، {sv.seed_customers_if_empty()} عميل، {sv.seed_export_agents_if_empty()} وكيل")
    if not bad[0]:
        def ar(): sv.set_settings({"ci_ar": "سيراميكا فينيسيا — م²"}); assert sv.get_setting("ci_ar") == "سيراميكا فينيسيا — م²", sv.get_setting("ci_ar")
        step("العربي", ar); step("أول مدير", lambda: sv.create_user("admin", "admin1234", full_name="تجربة", is_admin=True) and None)
        def flow():
            from sqlalchemy import select
            from sales.models import Item, Customer, Invoice, Delivery
            with db.session() as s:
                it = next(i for i in s.scalars(select(Item).order_by(Item.code).limit(500)) if i.meters_per_box and sv.canon_sorting(i.sorting) == "أول"); c = s.scalars(select(Customer).where(Customer.kind != "export").order_by(Customer.id)).first().id; line = lambda b: [dict(item_id=it.id, code=it.code, m_per_box=it.meters_per_box, boxes=b, qty=0, unit_price=100, discount_pct=2.5, vat_rate=14, tone="")]
            p = cy.save_permit(dict(date=dt.date.today(), customer_id=c, payment="آجل", channel="local"), line(10), "admin", None, True); cy.approve_permits([p], "admin", override=True); cy.direct_to_warehouse([p], "admin")
            d = cy.create_delivery(p, {l["id"]: 10 for l in cy.permit_remaining(p)[1]}, "admin"); cy.sales_issue([d], "admin"); cy.gate_exit([d], "admin"); cy.review_approve([d], "admin"); cy.issue_invoices([d], "admin")
            with db.session() as s: inv = s.get(Invoice, s.get(Delivery, d).invoice_id); assert inv.status == "نهائية", inv.status; r = f"{inv.number} بإجمالي {inv.total:,.2f}"; iid = inv.id
            rl = sv.returnable_lines(iid)["lines"]; sv.create_return(iid, {rl[0]["line_id"]: 1}, "admin", dt.date.today(), "تجربة", "نهائية"); return r
        step("دورة بيع كاملة ومرتجع", flow)
        import app as webapp
        webapp._DB_READY = True; cl = webapp.app.test_client()
        def login(): r = cl.post("/login", data=dict(username="admin", password="admin1234"), follow_redirects=True); assert r.status_code == 200 and "logout" in r.get_data(as_text=True), r.status_code
        step("الدخول من المتصفح", login); seen = set(); ok = 0
        q = re.findall(r'href="(/[^"#]*)"', cl.get("/").get_data(as_text=True))
        while q and len(seen) < 400:
            x = q.pop(0).replace("&amp;", "&")
            if x in seen or any(k in x for k in ("logout", "static", "setup", "export", "xlsx", "backup", "delete")): continue
            seen.add(x); b0 = bad[0]
            def page():
                r = cl.get(x); assert r.status_code < 500, f"HTTP {r.status_code}"
                if "text/html" in (r.content_type or "") and len(seen) < 200: q.extend(re.findall(r'href="(/[^"#]*)"', r.get_data(as_text=True))[:150])
            webapp.app.config["PROPAGATE_EXCEPTIONS"] = True; step(f"صفحة {x}", page); ok += bad[0] == b0
        out.append(f"الصفحات اللي فتحت: {ok}/{len(seen)}")
    out.append(f"النتيجة: {'كله سليم' if not bad[0] else str(bad[0]) + ' مشكلة'}"); print(out[-1])
    with open(report, "w", encoding="utf-8-sig") as f: f.write("\n".join(out))
    return 1 if bad[0] else 0


def main():
    if "--check-sql" in sys.argv: sys.exit(sql_check(sys.argv[sys.argv.index("--check-sql") + 1]))
    _check_update()   # تحديث تلقائي من فولدر السيرفر المحلي قبل رفع السيرفر
    port = int(os.environ.get("PORT", "8000"))
    cfg = os.path.join(HERE, "web_config.txt")
    # نكتب ملف إعداد أول مرة بمثال SQL Server جاهز
    if not os.path.exists(cfg):
        try:
            with open(cfg, "w", encoding="utf-8") as f:
                f.write("# اكتب سطر الاتصال بـ SQL Server هنا (سطر واحد، من غير # في أوله).\n"
                        "# غيّر: USER=اليوزر، PASS=الباسورد، SERVER=اسم السيرفر، DBNAME=اسم قاعدة البيانات.\n"
                        "# mssql+pyodbc://USER:PASS@SERVER/DBNAME?driver=ODBC+Driver+17+for+SQL+Server\n")
        except Exception:
            pass

    url = _read_db_url()
    os.environ["VENEZIA_DB"] = url
    import app as webapp  # web/app.py

    # نجرّب نفتح الاتصال. لو مفيش اتصال صح، السيرفر بيشتغل برضه ويفتح على «شاشة الإعداد»
    # عشان المستخدم يكتب بيانات SQL Server من المتصفح — زي شاشة الاتصال في البرنامج المكتبي (مفيش تعديل ملفات بالإيد).
    from sales import db
    if url.lower().startswith("mssql"):
        try:
            db.init(url)
            webapp._DB_READY = True  # القاعدة اتفتحت واتأكدنا منها
        except Exception as e:
            print("⚠ الاتصال المحفوظ مش شغّال — هتظهر شاشة الإعداد في المتصفح عشان تظبطه.")
            print("   التفاصيل:", str(e)[:300])
            os.environ["VENEZIA_DB"] = ""   # يخلّي البرنامج يروح لوضع الإعداد
            webapp._DB_ERR = str(e)[:200]
    else:
        print("ℹ مفيش اتصال محفوظ — افتح المتصفح واكتب بيانات SQL Server في شاشة الإعداد.")
        os.environ["VENEZIA_DB"] = ""

    # التشغيل الذاتي عند إقلاع الجهاز + النسخ الاحتياطي التلقائي اليومي
    _ensure_autostart()
    import threading as _th
    _th.Thread(target=_backup_scheduler, daemon=True).start()

    print("=" * 56)
    print("   سيراميكا فينيسيا — نسخة الويب")
    if webapp._DB_READY:
        print("   ✅ متوصّل بـ SQL Server")
    else:
        print("   ⚙ محتاج إعداد — افتح المتصفح واكتب بيانات الاتصال في شاشة الإعداد")
    print(f"   افتح المتصفح على:   http://127.0.0.1:{port}")
    print(f"   أو من الشبكة على:   http://آي-بي-الجهاز:{port}")
    print(f"   النسخ الاحتياطي التلقائي: كل يوم 12 بالليل → {os.path.join(HERE, 'Backups')}")
    print("   التشغيل الذاتي عند فتح الجهاز: مفعّل")
    print("   (سيب الشاشة دي مفتوحة طول ما الويب شغّال)")
    print("=" * 56)
    # يفتح المتصفح لوحده على شاشة البرنامج (أو شاشة الإعداد أول مرة) — على جهاز السيرفر نفسه
    def _open_browser():
        import time as _t, webbrowser as _wb
        _t.sleep(1.5)
        try: _wb.open(f"http://127.0.0.1:{port}")
        except Exception: pass
    _th.Thread(target=_open_browser, daemon=True).start()
    webapp.app.run(host="0.0.0.0", port=port, debug=False)


if __name__ == "__main__":
    for _s in (sys.stdout, sys.stderr):      # لو اشتغل من غير شاشة (في الخلفية/خدمة) الحروف العربي ماتوقّعوش
        try: _s.reconfigure(encoding="utf-8", errors="replace")
        except Exception: pass
    try:
        main()
    except Exception as e:
        print("حصل خطأ في تشغيل الويب:", e)
        try:
            input("اضغط Enter عشان تقفل... ")
        except Exception:
            pass
        sys.exit(1)
