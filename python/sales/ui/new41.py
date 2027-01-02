"""إضافات 1-2027: طلبات الشراء، ملف ضريبة المرتبات، الإذن الداخلي والأرصدة اليومية وبيان المتر، وشهادة العميل (نفس MainWindow.New41.cs)."""
import datetime as dt
import html

from PySide6.QtCore import QDate, Qt
from PySide6.QtWidgets import (QCheckBox, QComboBox, QDateEdit, QDialog, QDoubleSpinBox, QFileDialog, QFormLayout, QGridLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QSpinBox, QTabWidget, QVBoxLayout, QWidget)
from sqlalchemy import select

from .. import db, paytax as pt, purreq as pq, services as sv, whday as wd
from ..models import Customer, Item
from . import cycle_widgets as cw, table_tools as tt, theme
from .transfer_ui import ask_reason, q3

M2 = lambda v: f"{float(v or 0):,.2f}"


def _date(v=None):
    d = QDateEdit(QDate(v.year, v.month, v.day) if v else QDate.currentDate()); d.setCalendarPopup(True); d.setDisplayFormat("dd/MM/yyyy"); return d


def _num(v=0.0, dec=2): n = QDoubleSpinBox(); n.setRange(0, 1e9); n.setDecimals(dec); n.setGroupSeparatorShown(True); n.setValue(float(v or 0)); return n


def _red(): l = QLabel(""); l.setWordWrap(True); l.setStyleSheet(f"color:{theme.RED};font-weight:bold"); return l


class _Form(QDialog):
    """فورم موحّد: خانات + رسالة خطأ + حفظ."""
    def __init__(self, title, parent=None, width=620, ok="💾 حفظ", ro=False):
        super().__init__(parent); self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle(title); self.setMinimumWidth(width); self.v = QVBoxLayout(self); self.g = QGridLayout(); self.v.addLayout(self.g); self._n = 0; self._w = 0
        self.body = QVBoxLayout(); self.v.addLayout(self.body); self.err = _red(); self.v.addWidget(self.err); h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("إغلاق" if ro else "إلغاء", "", self.reject))
        if not ro: h.addWidget(theme.btn(ok, "primary", self._ok))
        self.v.addLayout(h)

    def done_building(self):
        for b in self.findChildren(QPushButton): b.setAutoDefault(False); b.setDefault(False)

    def field(self, label, w, wide=False):
        if wide and self._n % 2: self._n += 1
        r, c = self._n // 2, self._n % 2; self.g.addWidget(QLabel(label), r * 2, c); self.g.addWidget(w, r * 2 + 1, c, 1, 2 if wide else 1); self._n += 2 if wide else 1; return w

    def _ok(self):
        self.err.setText("")
        try: self.save()
        except ValueError as e: self.err.setText(str(e)); return
        self.accept()


def _find_item(text):
    with db.session() as s: i = s.scalar(select(Item).where(Item.code == text.strip())) if text.strip() else None
    return i


class _ItemBox(QHBoxLayout):
    """كود الصنف + بحث F2."""
    def __init__(self, dlg, on_change, free=False):
        super().__init__(); self.dlg = dlg; self.e = QLineEdit(); self.e.setPlaceholderText("اكتب كود الصنف" + (" أو اسم صنف جديد" if free else "") + " (F2 بحث)"); self.addWidget(self.e, 1); self.addWidget(theme.btn("🔍 بحث (F2)", "", self.pick)); self.e.textChanged.connect(lambda *_: on_change())
        from PySide6.QtGui import QKeySequence, QShortcut
        QShortcut(QKeySequence("F2"), dlg, activated=self.pick)

    def pick(self):
        from .items_page import ItemPicker
        d = ItemPicker(self.dlg, self.e.text().strip())
        if d.exec() and d.picked:
            with db.session() as s: self.e.setText(s.get(Item, d.picked).code)


# ================================================================== طلبات الشراء
class PurReqDialog(_Form):
    def __init__(self, user, rid=0, parent=None):
        o = pq.get(rid) if rid else None; self.ro = not pq.can_edit(user) or bool(o and o["status"] != pq.OPEN)
        super().__init__("طلب شراء جديد" if not o else f"طلب شراء {o['number']}" + (f" — {o['status']}" if self.ro else ""), parent, 920, "💾 حفظ الطلب", self.ro); self.user = user; self.rid = rid; self.rows = [dict(x) for x in o["lines"]] if o else []; self.num = ""
        self.dept = self.field("القسم الطالب *", QComboBox()); self.dept.setEditable(True); self.dept.addItems(pq.depts()); self.dept.setCurrentText(o["dept"] if o else "")
        self.who = self.field("اسم الموظف من القسم الطالب *", QLineEdit(o["requester"] if o else "")); self.d = self.field("التاريخ", _date(o["date"] if o else None)); self.wh = self.field("المخزن", QComboBox()); self.wh.addItems(pq.WHS)
        if o: self.wh.setCurrentText(o["wh"])
        self.notes = self.field("ملاحظات", QLineEdit(o["notes"] if o else ""), True); h = _ItemBox(self, self.show_bal, True); self.item = h.e; self.unit = QLineEdit(); self.unit.setPlaceholderText("الوحدة"); self.unit.setMaximumWidth(110); self.qty = _num(0, 3)
        for w in (self.unit, QLabel("الكمية"), self.qty, theme.btn("➕ إضافة الصنف", "green", self.add), theme.btn("شيل السطر المحدد", "", self.drop)): h.addWidget(w)
        self.bal = QLabel(""); self.bal.setStyleSheet("color:#0F766E;font-weight:bold"); self.t = cw.table(["الكود", "اسم الصنف", "الوحدة", "الرصيد", "الكمية", "رصيد بعد"], (110, 320, 90, 100, 100, 110), multi=False)
        if self.ro:
            for w in (self.dept, self.who, self.d, self.wh, self.notes): w.setEnabled(False)
            for i in range(h.count()): h.itemAt(i).widget().hide()
        self.body.addLayout(h); self.body.addWidget(self.bal); self.body.addWidget(self.t, 1); self.wh.currentIndexChanged.connect(lambda *_: self.show_bal()); self.fill(); self.done_building(); self.resize(940, 640)

    def cur(self):
        t = self.item.text().strip(); n, u, b = pq.item(self.wh.currentText(), t); return (t, n, u, b) if n else ("", t, "", 0.0)

    def show_bal(self):
        if not self.item.text().strip(): self.bal.setText(""); return
        c, n, u, b = self.cur(); self.bal.setText(f"{n} — الرصيد: {q3(b)} {u}" if c else "صنف مش في الدليل — هيتكتب بالاسم")
        if u: self.unit.setText(u)

    def add(self):
        self.err.setText(""); c, n, u, b = self.cur(); q = self.qty.value()
        if not n: self.err.setText("اكتب الصنف"); return False
        if q <= 0: self.err.setText("اكتب الكمية"); return False
        self.rows = [x for x in self.rows if not (x["code"] == c if c else not x["code"] and x["name"] == n)] + [dict(code=c, name=n, unit=self.unit.text().strip(), stock=b, qty=q, notes="")]
        self.item.clear(); self.unit.clear(); self.qty.setValue(0); self.fill(); self.item.setFocus(); return True

    def drop(self): i = cw.current_id(self.t); self.rows = [x for k, x in enumerate(self.rows, 1) if k != i]; self.fill()
    def fill(self): cw.fill(self.t, [dict(id=i, c=x["code"], n=x["name"], u=x["unit"], s=q3(x["stock"]), q=q3(x["qty"]), a=q3(x["stock"] + x["qty"])) for i, x in enumerate(self.rows, 1)], [("c", "b"), ("n", "r"), ("u", ""), ("s", ""), ("q", ""), ("a", "")])

    def save(self):
        if self.item.text().strip() and not self.add(): raise ValueError(self.err.text())
        self.rid, self.num = pq.save(self.user, self.rid, self.d.date().toPython(), self.dept.currentText(), self.who.text(), self.wh.currentText(), self.notes.text(), self.rows)


def print_purreq(parent, rid):
    r = pq.get(rid); l = r["lines"]
    h = cw.document_html("طلب شراء", r["number"], [("القسم الطالب", r["dept"]), ("اسم الطالب", r["requester"]), ("التاريخ", cw.dmy(r["date"])), ("المخزن", r["wh"]), ("الحالة", r["status"]), ("فاتورة الشراء", r["done_ref"]), ("ملاحظات", r["notes"])],
                         ["م", "كود الصنف", "اسم الصنف", "الوحدة", "الرصيد", "الكمية المطلوبة", "رصيد بعد"], [(i, x["code"], x["name"], x["unit"], q3(x["stock"]), q3(x["qty"]), q3(x["stock"] + x["qty"])) for i, x in enumerate(l, 1)], [("عدد الأصناف", len(l))], ("مقدم الطلب", "أمين المخزن", "المشتريات", "المدير"))
    tt.print_html(parent, f"طلب شراء {r['number']}", h, landscape=False)


class PurReqPage(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user; ed = pq.can_edit(user); v = cw.page_layout(self)
        v.addWidget(cw.banner("طلبات الشراء", "ورقة داخلية: القسم يطلب، والمشتريات تشتري. الفاتورة بتتعمل عادي من غير طلب.", ([theme.btn("➕ طلب شراء جديد", "primary", lambda: self.open(0))] if ed else []) + [theme.btn("🔄 تحديث", "", self.reload)], "#1E3A8A"))
        self.k = cw.Kpis(4); v.addWidget(self.k); b = QHBoxLayout(); self.q = cw.search_box("رقم الطلب / القسم / الطالب / الصنف…", self.reload); b.addWidget(self.q, 1); self.dr = cw.DateRange(90, on_change=self.reload); b.addWidget(self.dr)
        self.st = cw.combo([pq.OPEN, pq.DONE, pq.OFF], "كل الحالات"); self.st.currentIndexChanged.connect(self.reload); b.addWidget(self.st); v.addLayout(b); b = QHBoxLayout()
        b.addWidget(theme.btn("🖨 طباعة الطلب", "", lambda: self.act(lambda r: print_purreq(self, r["id"]))))
        if ed:
            for s, k, f in (("✏️ تعديل", "", lambda r: self.open(r["id"])), ("✔ اتشترى", "green", self.bought), ("🚫 إلغاء الطلب", "", self.cancel)): b.addWidget(theme.btn(s, k, lambda _=False, g=f: self.act(g)))
            b.addWidget(theme.btn("📥 استيراد Excel", "", self.imp)); b.addWidget(theme.btn("⬇ نموذج", "", self.template))
        b.addStretch(); v.addLayout(b); self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1)
        self.t = cw.table(["رقم الطلب", "التاريخ", "القسم الطالب", "اسم الطالب", "المخزن", "أصناف", "الأصناف", "الحالة", "فاتورة الشراء", "سبب الإلغاء", "ملاحظات", "المستخدم"], (125, 105, 150, 150, 170, 75, 300, 95, 120, 140, 180, 100), multi=False)
        self.t2 = cw.table(["رقم الطلب", "التاريخ", "القسم الطالب", "اسم الطالب", "المخزن", "كود الصنف", "اسم الصنف", "الوحدة", "الرصيد وقت الطلب", "الكمية", "ملاحظات", "الحالة"], (125, 105, 150, 150, 160, 115, 240, 85, 130, 95, 160, 90))
        for t, n in ((self.t, "الطلبات"), (self.t2, "تفاصيل الأصناف")): w = QWidget(); l = QVBoxLayout(w); l.addWidget(t); l.addLayout(cw.view_tools(self, t, "طلبات الشراء — " + n)); self.tabs.addTab(w, n)
        self.t.doubleClicked.connect(lambda *_: self.act(lambda r: self.open(r["id"]))); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); st = self.st.currentText(); self.rows = pq.rows(d1, d2, "" if st == "كل الحالات" else st, self.q.text().strip()); S = lambda x: sum(r["status"] == x for r in self.rows)
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), ("dept", ""), ("requester", ""), ("wh", ""), ("n", ""), ("items", "r"), ("status", "s"), ("done_ref", ""), ("reason", "r"), ("notes", "r"), ("user", "")])
        cw.fill(self.t2, [dict(id=x["id"], a=r["number"], d=r["date"], p=r["dept"], w=r["requester"], h=r["wh"], c=x["code"], n=x["name"], u=x["unit"], s=q3(x["stock"]), q=q3(x["qty"]), m=x["notes"], t=r["status"]) for r in self.rows for x in r["lines"]],
                [("a", "b"), ("d", "d"), ("p", ""), ("w", ""), ("h", ""), ("c", ""), ("n", "r"), ("u", ""), ("s", ""), ("q", ""), ("m", "r"), ("t", "s")])
        self.k.set([("الطلبات", len(self.rows), "#1E3A8A"), ("مفتوحة", S(pq.OPEN), theme.AMBER), ("اتشترت", S(pq.DONE), theme.GREEN), ("ملغية", S(pq.OFF), theme.RED)])

    def act(self, f):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None)
        if not r: self.tabs.setCurrentIndex(0); theme.info(self, "اختار طلب الأول"); return
        try: f(r)
        except ValueError as e: theme.warn(self, str(e))

    def open(self, rid):
        d = PurReqDialog(self.user, rid, self)
        if not d.exec(): return
        self.reload()
        if theme.ask(self, f"اتحفظ الطلب {d.num} ✓\n\nتطبعه دلوقتي؟", "تم"): print_purreq(self, d.rid)

    def bought(self, r):
        from PySide6.QtWidgets import QInputDialog
        if r["status"] != pq.OPEN: raise ValueError("الطلب ده مش مفتوح")
        t, ok = QInputDialog.getText(self, f"طلب {r['number']} اتشترى", "رقم فاتورة الشراء (اختياري):")
        if ok: pq.bought(self.user, r["id"], t); self.reload()

    def cancel(self, r):
        if r["status"] != pq.OPEN: raise ValueError(f"الطلب ده «{r['status']}» — ماينفعش يتلغي")
        w = ask_reason(self, f"إلغاء الطلب {r['number']}", "سبب الإلغاء *")
        if w: pq.cancel(self.user, r["id"], w); self.reload()

    def imp(self):
        from . import import_dialog as imp
        if imp.run(self, self.user, "طلبات الشراء", pq.importer(self.user)): self.reload()

    def template(self):
        from . import import_dialog as imp
        imp.save_template(self, "طلبات الشراء", pq.HEAD, [["الصيانة", "محمد أحمد", f"{dt.date.today():%d/%m/%Y}", "مخزن قطع الغيار", "SP-9", "رولمان بلي 6205", "عدد", 10, ""]], ["السطور اللي ليها نفس القسم والطالب والتاريخ والمخزن بتبقى طلب واحد.", "كود الصنف اختياري: لو موجود في الدليل، الاسم والرصيد بييجوا لوحدهم.", "القسم واسم الطالب والكمية إجباري."], {"المخزن": pq.WHS})


# ================================================================== ملف ضريبة المرتبات
class PayTaxDialog(_Form):
    def __init__(self, user, y, m, x, parent=None):
        super().__init__(("تعديل — " if x.id else "إضافة موظف — ") + f"{pt.MONTHS[m]} {y}", parent, 740); self.user, self.y, self.m, self.x = user, y, m, x; r = pt.share_rate(y, m); self.w = {}
        for k, l in (("code", "الكود *"), ("name", "الاسم *"), ("national_id", "الرقم القومي (14)"), ("mobile", "الموبايل (11)"), ("ins_job", "الوظيفة بالتأمينات"), ("company", "اسم الجهة"), ("ins_no", "الرقم التأميني"), ("ins_date", "تاريخ الالتحاق بالتأمينات (مثلاً 20100131)")): self.w[k] = self.field(l, QLineEdit(getattr(x, k)))
        for k, l in (("base", "الأساسي التأميني *"), ("allowances", "البدلات (30%)"), ("increments", "العلاوات (الخاصة المعفاة)"), ("emp_share", f"حصة العامل ({r * 100:g}%)"), ("exemption", "الإعفاء الشخصي الشهري")): self.w[k] = self.field(l, _num(getattr(x, k)))
        self._raw = {k: getattr(x, k) for k in ("base", "allowances", "increments", "emp_share", "exemption")}; self.res = QLabel(""); self.res.setWordWrap(True); self.res.setStyleSheet("color:#166534;font-weight:bold"); self.body.addWidget(self.res)
        def base(v): self.w["allowances"].setValue(v * pt.ALLOW_PCT); self.w["emp_share"].setValue(v * r); self.calc()
        self.w["base"].valueChanged.connect(base)
        for k in ("allowances", "increments", "emp_share", "exemption"): self.w[k].valueChanged.connect(lambda *_: self.calc())
        self.calc(); self.done_building()

    def get(self):
        o = pt.Ln(id=self.x.id, manual=self.x.manual)
        for k, w in self.w.items():
            if isinstance(w, QDoubleSpinBox): setattr(o, k, self._raw[k] if abs(w.value() - self._raw[k]) < .005 else w.value())        # القيمة المحفوظة بكسورها لو ما اتلمستش
            else: setattr(o, k, w.text().strip())
        o.national_id = o.national_id.replace(" ", ""); o.ins_date = o.ins_date.replace("-", "").replace("/", ""); return o

    def calc(self): l = self.get(); self.res.setText(f"الشامل {M2(l.gross)} — الوعاء السنوي {M2(l.year)} — الضريبة الشهرية {M2(l.tax)} — تكافلية {M2(l.solid)}")
    def save(self): pt.save(self.user, self.y, self.m, self.get())


class PayTaxPage(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user; ed = pt.can_edit(user); v = cw.page_layout(self); z = dt.date.today().replace(day=1) - dt.timedelta(days=1)
        v.addWidget(cw.banner("ملف ضريبة المرتبات", "على الأجر التأميني — للرفع على منظومة الضرائب الموحدة", ([theme.btn("⬇ جلب من التسكين والمرتب", "green", self.fetch), theme.btn("➕ إضافة موظف", "primary", lambda: self.edit(None))] if ed else []) + [theme.btn("🔄 تحديث", "", self.reload)], "#5B21B6"))
        self.k = cw.Kpis(6); v.addWidget(self.k); b = QHBoxLayout(); self.q = cw.search_box("كود / اسم / رقم قومي / رقم تأميني…", self.reload); b.addWidget(self.q, 1); self.ys = QSpinBox(); self.ys.setRange(2020, 2100); self.ys.setValue(z.year); self.ms = QComboBox(); self.ms.addItems(pt.MONTHS[1:]); self.ms.setCurrentIndex(z.month - 1)
        for l, w in (("السنة", self.ys), ("الشهر", self.ms)): b.addWidget(QLabel(l)); b.addWidget(w)
        self.ys.valueChanged.connect(self.reload); self.ms.currentIndexChanged.connect(self.reload); v.addLayout(b); self.cl = QLabel(""); self.cl.setWordWrap(True); self.cl.setStyleSheet("font-weight:bold;color:#0F172A"); v.addWidget(self.cl); b = QHBoxLayout()
        for s, k, f in (("⬆ ملف الرفع CSV", "green", lambda: self.out("csv")), ("📄 نموذج القطاع الخاص Excel", "", lambda: self.out("tpl")), ("📊 شيت التجميع بالمعادلات", "", lambda: self.out("sheet"))): b.addWidget(theme.btn(s, k, f))
        b.addStretch(); v.addLayout(b)
        if ed:
            b = QHBoxLayout()
            for s, k, f in (("💵 العلاوات للمحدد", "", self.incr), ("📥 استيراد Excel", "", self.imp), ("⬇ نموذج", "", self.template), ("📑 انسخ من شهر", "", self.copy), ("✏️ تعديل", "", self.edit_sel), ("🗑 شيل المحدد من الشهر", "danger", self.drop), ("🧾 المطالبات", "", self.claims)): b.addWidget(theme.btn(s, k, f))
            b.addStretch(); v.addLayout(b)
        self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1)
        self.t = cw.table(["الكود", "الاسم", "الرقم القومي", "الموبايل", "الوظيفة بالتأمينات", "الرقم التأميني", "تاريخ الالتحاق", "الأساسي التأميني", "البدلات", "الأجر الشامل", "العلاوات", "حصة العامل", "إعفاء شخصي", "الوعاء السنوي", "الضريبة السنوية", "الضريبة الشهرية", "مساهمة تكافلية", "المصدر"],
                          (105, 230, 135, 115, 190, 130, 130, 145, 100, 125, 100, 120, 120, 130, 140, 140, 140, 90)); self.t2 = cw.table(["الكود", "الاسم", "المشكلة"], (110, 280, 420))
        for t, n in ((self.t, "بيانات الشهر"), (self.t2, "مراجعة قبل الرفع")): w = QWidget(); l = QVBoxLayout(w); l.addWidget(t); l.addLayout(cw.view_tools(self, t, "ملف ضريبة المرتبات — " + n)); self.tabs.addTab(w, n)
        self.t.doubleClicked.connect(lambda *_: self.edit_sel()); self.reload()

    def refresh(self): self.reload()
    @property
    def ym(self): return self.ys.value(), self.ms.currentIndex() + 1
    @property
    def mo(self): y, m = self.ym; return f"{pt.MONTHS[m]} {y}"

    def reload(self, *_):
        self.cur = pt.lines(*self.ym); q = self.q.text().strip(); l = [x for x in self.cur if not q or any(q in t for t in (x.code, x.name, x.national_id, x.ins_no))]
        cw.fill(self.t, [dict(id=x.id, x=x) for x in l], [(lambda r, k=k: getattr(r["x"], k), s) for k, s in (("code", "b"), ("name", "r"), ("national_id", ""), ("mobile", ""), ("ins_job", "r"), ("ins_no", ""), ("ins_date", ""), ("base", "m"), ("allowances", "m"), ("gross", "m"), ("increments", "m"), ("emp_share", "m"), ("exemption", "m"), ("year", "m"))]
                + [(lambda r: pt.year_tax(r["x"].year), "m"), (lambda r: r["x"].tax, "m"), (lambda r: r["x"].solid, "m"), (lambda r: "بالإيد" if r["x"].manual else "تلقائي", "")])
        self.iss = pt.issues(self.cur); cw.fill(self.t2, [dict(id=i, c=a, n=b, e=e) for i, (a, b, e) in enumerate(self.iss, 1)], [("c", "b"), ("n", "r"), ("e", "r")]); S = lambda f: sum(f(x) for x in self.cur); tx, so, pr = S(lambda x: x.tax), S(lambda x: x.solid), S(lambda x: x.portal)
        self.k.set([("الموظفين", len(self.cur), "#5B21B6"), ("الأجر التأميني", M2(S(lambda x: x.base)), "#1D4ED8"), ("الأجر الشامل", M2(S(lambda x: x.gross)), "#0F766E"), ("الضريبة", M2(tx), theme.RED), ("المساهمة التكافلية", M2(so), theme.AMBER), ("محتاج مراجعة", len(self.iss), theme.RED if self.iss else theme.GREEN)])
        c = pt.claim(*self.ym); D = lambda a, m: "مظبوط" if abs(a - m) < .005 else f"فرق {a - m:,.2f}"
        self.cl.setText(f"مفيش بيانات لشهر {self.mo} — اجلب من التسكين أو استورد الشيت أو انسخ من شهر قبله." if not self.cur else f"المتوقع على المنظومة: {M2(pr)} (بتنزّل الوعاء السنوي لأقرب 10 جنيه)." if not c["t"] and not c["s"]
                        else f"مطالبة الضريبة {c['tn']}: {M2(c['t'])} — عن المتوقع {M2(pr)}: {D(c['t'], pr)}   |   التكافلية {c['sn']}: {M2(c['s'])} — {D(c['s'], round(so, 2))}")

    def edit(self, x=None):
        y, m = self.ym
        if x is None: x = pt.Ln(manual=True, exemption=pt.DEF_EXEMPT, company=self.cur[0].company if self.cur else sv.get_setting("company_name_ar"))
        if PayTaxDialog(self.user, y, m, x, self).exec(): self.reload()

    def edit_sel(self):
        if not pt.can_edit(self.user): return
        i = cw.current_id(self.t); x = next((x for x in self.cur if x.id == i), None)
        if x: self.edit(x)
        else: theme.info(self, "اختار موظف الأول")

    def _sel(self):
        self.tabs.setCurrentIndex(0); ids = cw.selected_ids(self.t)
        if not ids: theme.info(self, "علّم على موظف أو أكتر الأول")
        return ids

    def drop(self):
        ids = self._sel()
        if ids and theme.ask(self, f"تشيل {len(ids)} موظف من ملف {self.mo}؟"): pt.remove(self.user, ids); self.reload()

    def incr(self):
        ids = self._sel()
        if not ids: return
        d = _Form(f"العلاوات — {len(ids)} موظف — {self.mo}", self, 440); n = d.field("العلاوة الخاصة المعفاة", _num(next((x.increments for x in self.cur if x.id == ids[0]), 0) if len(ids) == 1 else 0), True); d.body.addWidget(theme.hint("لقيم مختلفة لكل موظف: استورد ملف فيه عمودين «الكود» و«العلاوات» بس.")); d.save = lambda: pt.set_increments(self.user, ids, n.value())
        if d.exec(): self.reload()

    def copy(self):
        y, m = self.ym; q = dt.date(y, m, 1) - dt.timedelta(days=1); d = _Form(f"تجهيز {self.mo} من شهر قبله", self, 460, "نسخ"); a = d.field("من سنة", QSpinBox()); a.setRange(2020, 2100); a.setValue(q.year); b = d.field("من شهر", QComboBox()); b.addItems(pt.MONTHS[1:]); b.setCurrentIndex(q.month - 1)
        d.body.addWidget(theme.hint(f"حصة العامل في {self.mo} بنسبة {pt.share_rate(y, m) * 100:g}%. بعد النسخ ضيف الجداد وشيل اللي خرج.")); d.save = lambda: pt.copy_from(self.user, y, m, a.value(), b.currentIndex() + 1)
        if d.exec(): self.reload()

    def claims(self):
        y, m = self.ym; c = pt.claim(y, m); d = _Form(f"مطالبات {self.mo} من المنظومة", self, 560); tn = d.field("رقم مطالبة الضريبة", QLineEdit(c["tn"])); t = d.field("قيمتها", _num(c["t"])); sn = d.field("رقم مطالبة المساهمة التكافلية", QLineEdit(c["sn"])); s = d.field("قيمتها", _num(c["s"]))
        d.body.addWidget(theme.hint("اكتب الأرقام من مطالبة السداد، والبرنامج يوريك الفرق عن حسابه.")); d.save = lambda: pt.set_claim(self.user, y, m, tn.text(), t.value(), sn.text(), s.value())
        if d.exec(): self.reload()

    def fetch(self):
        y, m = self.ym; r = pt.fetch(self.user, y, m); d = _Form(f"جلب {self.mo} من التسكين والمرتب", self, 780, "⬇ نفّذ الجلب", not r["lines"])
        l = QLabel(f"هيتضاف {r['new']:,} — وهيتحدّث {r['updated']:,} — وهيتشال {len(r['gone']):,} — ومش هيدخل {len(r['skip']):,}" if r["lines"] else "مفيش موظفين ليهم مبلغ تأميني في المرتب ولا في إجمالي الدخل."); l.setStyleSheet("font-weight:bold;font-size:12pt"); d.body.addWidget(l)
        d.body.addWidget(theme.hint(f"البيانات من دليل الموظفين، والأجر التأميني من مرتب {self.mo} (ولو مفيش: من إجمالي الدخل). البدلات 30%، وحصة العامل {pt.share_rate(y, m) * 100:g}%. اللي أضفتهم بالإيد والعلاوات اللي كتبتها مابتتلمسش."))
        x = [dict(id=i, c=c, n=n, w=w) for i, (c, n, w) in enumerate([(c, n, "مش هيدخل: " + w) for c, n, w in sorted(r["skip"], key=lambda z: not z[2].startswith("معاش"))] + [(c, n, "هيتشال من الشهر") for c, n in r["gone"]], 1)]
        if x: t = cw.table(["الكود", "الاسم", "السبب"], (100, 300, 280), multi=False); cw.fill(t, x, [("c", "b"), ("n", "r"), ("w", "r")]); t.setMinimumHeight(260); d.body.addWidget(t)
        d.save = lambda: pt.fetch(self.user, y, m, True)
        if d.exec(): self.reload()

    def out(self, kind):
        if not self.cur: theme.info(self, "الشهر فاضي — اجلب من التسكين أو استورد الشيت الأول"); return
        if kind != "sheet" and self.iss and not theme.ask(self, f"فيه {len(self.iss)} ملاحظة في «مراجعة قبل الرفع» (رقم قومي أو موبايل أو رقم تأميني...).\nتطلّع الملف برضه؟"): return
        y, m = self.ym; nm = f"تجميع بيانات الضرائب {self.mo}.xlsx" if kind == "sheet" else f"payroll-private-sector_{y}-{m:02d}" + (".csv" if kind == "csv" else ".xlsx")
        p, _ = QFileDialog.getSaveFileName(self, "حفظ الملف", nm, "CSV (*.csv)" if kind == "csv" else "Excel (*.xlsx)")
        if not p: return
        try: n = {"csv": pt.export_csv, "tpl": pt.export_template, "sheet": pt.export_sheet}[kind](self.user, p, y, m)
        except (ValueError, OSError) as e: theme.warn(self, f"الملف ماتحفظش: {e}"); return
        theme.info(self, f"اتحفظ ✓ — {n:,} موظف" + (".\nماتفتحوش في Excel وتحفظه، عشان الأصفار اللي في الأول ماتروحش." if kind == "csv" else ""), "تم")

    def imp(self):
        from . import import_dialog as imp
        if imp.run(self, self.user, "تجميع بيانات الضرائب", pt.importer(self.user, *self.ym)): self.reload()

    def template(self):
        from . import import_dialog as imp
        imp.save_template(self, "تجميع بيانات الضرائب", pt.HEAD, [["100001", "محمد أحمد محمود علي", "29001011234567", "01012345678", "مشرف", "اسم الشركة", "12345678", "20100101", 6000, 1800, 0, 690, 1666.67]], ["شيت «تجميع بيانات الضرائب» بتاعك بيتقرا زي ما هو.", "البدلات لو فاضية = 30% من الأساسي التأميني. حصة العامل لو فاضية = نسبة التأمينات بتاعة الشهر.",
                          "الشهر بيبقى زي الملف بالظبط: اللي مش في الملف بيتشال من الشهر.", "لو الملف فيه «الكود» و«العلاوات» بس: بيحدّث العلاوات ومابيلمسش الباقي."])


# ================================================================== مخزن الإنتاج: داخلي / أرصدة يومية / بيان بالمتر
class InternalDialog(_Form):
    def __init__(self, user, w, out, parent=None):
        super().__init__(("صرف داخلي — " if out else "إضافة داخلية — ") + w["name"], parent, 880, "💾 حفظ الإذن"); self.user, self.w, self.rows, self.no = user, w, [], ""
        self.kind = self.field("نوع الإذن", QComboBox()); self.kind.addItems([wd.OUT_CH, wd.OUT_IN] if out else [wd.IN_CH, wd.IN_RT]); self.d = self.field("التاريخ", _date()); self.who = self.field("الجهة", QLineEdit()); self.who.setPlaceholderText("الشنفرة / القسم"); self.notes = self.field("البيان", QLineEdit())
        h = _ItemBox(self, self.show_bal); self.item = h.e; self.b, self.q = _num(0, 3), _num(0, 3)
        h2 = QHBoxLayout()                       # صف لوحده: خانة الكود كانت بتصغر لحد ما الكود مايبانش
        for x in (QLabel("الكراتين"), self.b, QLabel("م² (لو سبتها بتتحسب)"), self.q, theme.btn("➕ إضافة الصنف", "green", self.add), theme.btn("شيل السطر المحدد", "", self.drop)): h2.addWidget(x)
        h2.addStretch()
        self.bal = QLabel(""); self.bal.setStyleSheet("color:#0F766E;font-weight:bold"); self.t = cw.table(["الكود", "الصنف", "الكراتين", "م²"], (140, 360, 120, 120), multi=False); self.body.addLayout(h); self.body.addLayout(h2); self.body.addWidget(self.bal); self.body.addWidget(self.t, 1); self.resize(940, 600); self.done_building()

    def show_bal(self):
        i = _find_item(self.item.text())
        if not i: self.bal.setText(""); return
        with db.session() as s: self.bal.setText(f"\u200f{i.name} {i.size or ''} {i.sorting or ''} — الرصيد: {q3(sv._stock_of(s, i.id, self.w['id'])[1])} كرتونة")

    def add(self):
        self.err.setText(""); i = _find_item(self.item.text())
        if not i: self.err.setText("الصنف مش موجود في دليل الأصناف" if self.item.text().strip() else "اختار الصنف الأول"); return False
        if self.b.value() <= 0 and self.q.value() <= 0: self.err.setText("اكتب الكراتين أو الأمتار"); return False
        self.rows = [x for x in self.rows if x["item_id"] != i.id] + [dict(item_id=i.id, code=i.code, name=f"{i.name}  {i.size or ''}  {i.sorting or ''}".strip(), boxes=self.b.value(), qty=self.q.value())]; self.item.clear(); self.b.setValue(0); self.q.setValue(0); self.fill(); self.item.setFocus(); return True

    def drop(self): i = cw.current_id(self.t); self.rows = [x for x in self.rows if x["item_id"] != i]; self.fill()
    def fill(self): cw.fill(self.t, [dict(id=x["item_id"], c=x["code"], n=x["name"], b=q3(x["boxes"]) if x["boxes"] else "بتتحسب", q=q3(x["qty"]) if x["qty"] else "بتتحسب") for x in self.rows], [("c", "b"), ("n", "r"), ("b", ""), ("q", "")])

    def save(self):
        if self.item.text().strip() and not self.add(): raise ValueError(self.err.text())
        self.no = wd.add_internal(self.user, self.w["id"], self.kind.currentText(), self.d.date().toPython(), self.rows, self.who.text(), self.notes.text())


def print_internal(parent, w, no):
    l = sorted((r for r in wd.internal_moves(w["id"], q=no) if r["number"] == no), key=lambda r: r["id"])
    if not l: raise ValueError("الإذن مش موجود")
    h = l[0]; x = cw.document_html("إذن صرف داخلي" if h["out"] else "إذن إضافة داخلي", no, [("المخزن", w["name"]), ("النوع", h["kind"]), ("التاريخ", cw.dmy(h["date"])), ("البيان", h["notes"]), ("المستخدم", h["user"])], ["م", "كود الصنف", "الصنف", "المقاس", "الفرز", "الكراتين", "م²"],
                         [(i, r["code"], r["name"], r["size"], r["sorting"], q3(r["boxes"]), q3(r["qty"])) for i, r in enumerate(l, 1)], [("إجمالي الكراتين", q3(sum(r["boxes"] for r in l))), ("إجمالي م²", q3(sum(r["qty"] for r in l)))], ("أمين المخزن", "المستلم", "مدير الإنتاج"))
    tt.print_html(parent, f"إذن داخلي {no}", x, landscape=False)


class InternalTab(QWidget):
    def __init__(self, user, w):
        super().__init__(); self.user, self.w = user, w; v = QVBoxLayout(self); ed = sv.can(user, "warehouses")
        v.addWidget(cw.banner("صرف وإضافة داخلي (شنفرة / داخل المصنع)", "إذن برقم لوحده IO- بكذا صنف", ([theme.btn("➖ صرف داخلي", "danger", lambda: self.new(True)), theme.btn("➕ إضافة داخلية", "", lambda: self.new(False))] if ed else []) + [theme.btn("🔄 تحديث", "", self.reload)], "#6D28D9")); self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("رقم الإذن / الصنف / البيان…", self.reload); b.addWidget(self.q, 1); self.dr = cw.DateRange(30, on_change=self.reload); b.addWidget(self.dr); self.kd = cw.combo(wd.INTERNAL, "كل الأنواع"); self.kd.currentIndexChanged.connect(self.reload); b.addWidget(self.kd); b.addWidget(theme.btn("🖨 طباعة الإذن", "", self.prt)); v.addLayout(b)
        self.t = cw.table(["رقم الإذن", "التاريخ", "النوع", "كود الصنف", "الصنف", "المقاس", "الفرز", "كرتونة", "م²", "البيان", "المستخدم"], (125, 100, 210, 115, 230, 90, 80, 100, 110, 200, 100), multi=False); v.addWidget(self.t, 1); v.addLayout(cw.view_tools(self, self.t, "الإذون الداخلية — " + w["name"], self.q.clear)); self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); k = self.kd.currentText(); self.rows = l = wd.internal_moves(self.w["id"], "" if k == "كل الأنواع" else k, d1, d2, self.q.text().strip()); S = lambda o: sum(r["qty"] for r in l if r["out"] == o)
        cw.fill(self.t, [dict(r, b=q3(r["boxes"]), q=q3(r["qty"])) for r in l], [("number", "b"), ("date", "d"), ("kind", ""), ("code", "b"), ("name", "r"), ("size", ""), ("sorting", ""), ("b", ""), ("q", ""), ("notes", "r"), ("user", "")])
        self.k.set([("الإذون", len({r["number"] for r in l}), "#6D28D9"), ("صرف داخلي م²", q3(S(True)), theme.RED), ("إضافة داخلية م²", q3(S(False)), theme.GREEN), ("لسه جوّه المصنع م²", q3(S(True) - S(False)), theme.AMBER)])

    def new(self, out):
        d = InternalDialog(self.user, self.w, out, self)
        if not d.exec(): return
        self.reload()
        if theme.ask(self, f"اتسجّل الإذن {d.no} ✓\n\nتطبعه دلوقتي؟", "تم"): print_internal(self, self.w, d.no)

    def _no(self, rid):
        r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: raise ValueError("اختار إذن الأول")
        return r

    def rec_view(self, rid): print_internal(self, self.w, self._no(rid)["number"])

    def rec_edit(self, rid):
        from PySide6.QtWidgets import QInputDialog
        r = self._no(rid); t, ok = QInputDialog.getText(self, f"تعديل بيان الإذن {r['number']}", "الكميات مقفولة — لو فيها غلط امسح الإذن واعمله صح.\n\nالبيان:", text=r["notes"] or "")
        if ok: wd.note_internal(self.user, self.w["id"], r["number"], t); self.reload()

    def rec_remove(self, rid):
        r = self._no(rid); n = sum(x["number"] == r["number"] for x in self.rows); w = ask_reason(self, f"إلغاء الإذن {r['number']} كله ({n} صنف)", "سبب الإلغاء *")
        if w: wd.cancel_internal(self.user, self.w["id"], r["number"], w); self.reload(); theme.info(self, f"اتلغى الإذن {r['number']} والرصيد رجع زي ما كان ✓", "تم")

    def prt(self):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None)
        if r: print_internal(self, self.w, r["number"])
        else: theme.info(self, "اختار إذن الأول")


class DailyTab(QWidget):
    def __init__(self, user, w):
        super().__init__(); self.user, self.w = user, w; v = QVBoxLayout(self); self.fin = w["kind"] in ("finished", "export"); u = w["unit"]
        v.addWidget(cw.banner("الأرصدة اليومية", "احفظ رصيد آخر اليوم، وبعدين قارنه بالحركات: أي فرق = حركة اتسجلت أو اتعدّلت بتاريخ قديم", ([theme.btn("💾 احفظ أرصدة اليوم", "primary", self.save)] if sv.can(user, "warehouses") else []) + [theme.btn("🔄 تحديث", "", self.reload)], "#0F766E")); self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("كود أو اسم الصنف…", self.reload); b.addWidget(self.q, 1); b.addWidget(QLabel("اليوم")); self.d = _date(); self.d.dateChanged.connect(self.reload); b.addWidget(self.d); v.addLayout(b); self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1)
        H = ["كود الصنف", "الصنف", "المقاس", "الفرز", u] + (["م²"] if self.fin else []) + [f"بالحركات دلوقتي ({u})"] + (["بالحركات دلوقتي (م²)"] if self.fin else []) + ["الفرق"]; self.t = cw.table(H, (120, 260, 90, 80, 110) + ((110, 160, 160, 100) if self.fin else (160, 100))); self.t2 = cw.table(["اليوم", "عدد الأصناف", u, "م² / الكمية", "حفظها", "وقت الحفظ"], (130, 110, 140, 140, 130, 160), multi=False)
        for t, n in ((self.t, "أرصدة اليوم"), (self.t2, "الأيام المحفوظة")): x = QWidget(); l = QVBoxLayout(x); l.addWidget(t); l.addLayout(cw.view_tools(self, t, f"{n} — {w['name']}")); self.tabs.addTab(x, n)
        def go(*_):
            r = next((z for z in self.dd if z["id"] == cw.current_id(self.t2)), None)
            if r: self.d.setDate(QDate(r["date"].year, r["date"].month, r["date"].day)); self.tabs.setCurrentIndex(0)
        self.t2.doubleClicked.connect(go); self.reload()

    def reload(self, *_):
        l = wd.day(self.w["id"], self.d.date().toPython(), self.q.text().strip()); self.dd = wd.days(self.w["id"]); f = lambda k: (lambda r: q3(r[k]), "")
        cw.fill(self.t, l, [("code", "b"), ("name", "r"), ("size", ""), ("sorting", ""), f("boxes")] + ([f("qty")] if self.fin else []) + [f("nboxes")] + ([f("nqty")] if self.fin else []) + [f("diff")]); cw.fill(self.t2, self.dd, [("date", "d"), ("n", ""), f("boxes"), f("qty"), ("by", ""), ("at", "t")])
        n = sum(bool(r["diff"]) for r in l); self.k.set([("أصناف اليوم", len(l), "#0F766E"), ("الإجمالي", q3(sum(r["boxes"] for r in l)), "#1D4ED8"), ("أصناف فيها فرق", n, theme.RED if n else theme.GREEN)])

    def save(self):
        d = self.d.date().toPython()
        if any(r["date"] == d for r in self.dd) and not theme.ask(self, f"أرصدة {d:%d/%m/%Y} محفوظة قبل كده. تحفظها من جديد مكان القديمة؟"): return
        try: n = wd.save_day(self.user, self.w["id"], d)
        except ValueError as e: theme.warn(self, str(e)); return
        self.reload(); theme.info(self, f"اتحفظت أرصدة {n:,} صنف ليوم {d:%d/%m/%Y} ✓", "تم")


class StatementTab(QWidget):
    KS = ["open", "prod", "internal_in", "ret", "local", "export", "internal_out", "other", "close"]

    def __init__(self, user, w):
        super().__init__(); self.w = w; v = QVBoxLayout(self); v.addWidget(cw.banner("بيان الإنتاج التام بالمتر المربع", "المقاس × الفرز: أول الفترة + إنتاج + إضافة داخلية + مرتجع − محلي − تصدير − داخلي ± أخرى = آخر الفترة", [theme.btn("🔄 تحديث", "", self.reload)], "#166534")); self.k = cw.Kpis(5); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(0, on_change=self.reload); b.addWidget(self.dr); b.addStretch(); v.addLayout(b); self.t = cw.table(["المقاس", "الفرز", "رصيد أول", "إنتاج", "إضافة داخلية", "مرتجعات", "محلي ونقدي", "تصدير", "صرف داخلي", "تحويل وتسويات", "رصيد آخر"], (150, 95, 120, 110, 130, 110, 125, 110, 125, 145, 125)); v.addWidget(self.t, 1); v.addLayout(cw.view_tools(self, self.t, "بيان الإنتاج بالمتر — " + w["name"])); self.reload()

    def reload(self, *_):
        a, b = self.dr.range(); l = wd.statement(self.w["id"], a or dt.date(2000, 1, 1), b or dt.date.today()); o = []; T = lambda z, x: dict(size=z, sorting="الإجمالي", **{k: sum(r[k] for r in x) for k in self.KS})
        for z in dict.fromkeys(r["size"] for r in l):
            g = [r for r in l if r["size"] == z]; o += g
            if len(g) > 1: o.append(T(z, g))
        if l: o.append(T("كل المقاسات", l))
        cw.fill(self.t, [dict(r, id=i) for i, r in enumerate(o, 1)], [("size", "b"), ("sorting", "")] + [(lambda r, k=k: q3(r[k]), "") for k in self.KS]); S = lambda k: q3(sum(r[k] for r in l))
        self.k.set([("رصيد أول م²", S("open"), "#1D4ED8"), ("إنتاج م²", S("prod"), theme.GREEN), ("محلي ونقدي م²", S("local"), theme.AMBER), ("تصدير م²", S("export"), "#6D28D9"), ("رصيد آخر م²", S("close"), "#0F766E")])


# ================================================================== شهادة مسحوبات عميل
def cert_html(cid, a, b, to="", val=True):
    from ..tafqeet import tafqeet
    x = wd.customer_cert(cid, a, b); usd = x["currency"] == "USD"; cur = " $" if usd else " ج.م"; co = sv.get_setting("company_name_ar"); E = html.escape
    body = cw.document_html("شهادة مسحوبات", "", [("التاريخ", f"{dt.date.today():%d/%m/%Y}"), ("الفترة", f"{a:%d/%m/%Y} إلى {b:%d/%m/%Y}")], ["م", "المقاس", "الفرز", "الكراتين", "م²"] + (["القيمة قبل الضريبة"] if val else []),
                            [[i, r["size"] or "—", r["sorting"] or "—", q3(r["boxes"]), q3(r["qty"])] + ([M2(r["net"])] if val else []) for i, r in enumerate(x["rows"], 1)],
                            [("إجمالي م²", q3(x["meters"]))] + ([("قبل الضريبة", M2(x["net"]) + cur), ("ضريبة القيمة المضافة", M2(x["vat"]) + cur), ("الإجمالي", M2(x["total"]) + cur)] if val else []), ("إدارة المبيعات", "الحسابات", "المدير المالي", "ختم الشركة"))
    intro = (f"<div style='font-size:12pt;line-height:200%'><b>السادة / {E(to or 'من يهمه الأمر')}</b><br>تحية طيبة وبعد،<br>تشهد شركة {E(co)} بأن السادة / <b>{E(x['name'])}</b>{' — رقم ضريبي ' + E(x['tax_id']) if x['tax_id'] else ''} قد سحبوا من منتجات الشركة خلال الفترة من <b>{a:%d/%m/%Y}</b> إلى <b>{b:%d/%m/%Y}</b> "
             f"كمية <b>{q3(x['meters'])} م²</b> بعدد {x['invoices']} فاتورة بعد خصم المرتجعات" + (f"، بقيمة إجمالية شاملة الضريبة <b>{M2(x['total'])}{cur}</b> ({E(tafqeet(x['total'], x['currency']))})" if val else "") + "، وبيانها كالآتي:</div>")
    end = "<p style='font-size:11pt'>وقد أُعطيت هذه الشهادة بناءً على طلب العميل، ودون أدنى مسؤولية على الشركة تجاه الغير.</p>"; i = body.index("<hr>") + 4; j = body.rindex('<br><table width="100%">'); return x["name"], body[:i] + intro + body[i:j] + end + body[j:]


class CertDialog(_Form):
    def __init__(self, user, cid=None, parent=None):
        super().__init__("📜 شهادة مسحوبات عميل", parent, 640, "عرض الشهادة"); self.user = user; self.c = self.field("العميل *", QComboBox(), True); self.c.setEditable(True)
        with db.session() as s:
            for i, n, k in s.execute(select(Customer.id, Customer.name, Customer.old_code).order_by(Customer.name)): self.c.addItem(n + (f" — {k}" if k else ""), i)
        self.c.setCurrentIndex(self.c.findData(cid) if cid else -1); t = dt.date.today(); self.to = self.field("موجهة إلى", QLineEdit("من يهمه الأمر"), True); self.a = self.field("من", _date(t - dt.timedelta(days=364))); self.b = self.field("إلى", _date()); self.val = QCheckBox("اكتب القيمة بالفلوس كمان"); self.val.setChecked(True); self.body.addWidget(self.val); self.body.addWidget(theme.hint("بتتحسب من الفواتير النهائية ناقص المرتجعات في الفترة.")); self.done_building()

    def save(self):
        i = self.c.findText(self.c.currentText()); a, b = self.a.date().toPython(), self.b.date().toPython()
        if i < 0: raise ValueError("اختار العميل من القايمة")
        if a > b: raise ValueError("تاريخ البداية بعد النهاية")
        n, h = cert_html(self.c.itemData(i), a, b, self.to.text().strip(), self.val.isChecked()); from .. import audit
        audit.log(self.user.username, "شهادة مسحوبات عميل", n, details=f"{a:%d/%m/%Y} → {b:%d/%m/%Y}"); tt.print_html(self, f"شهادة مسحوبات {n}", h, landscape=False)
