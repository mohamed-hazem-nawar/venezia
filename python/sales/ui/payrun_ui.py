"""الاستحقاقات ← الإضافي الشهري / التكليف / الحافز / صرف التميز / حساب حافز الإنتاج (سرّي — للمدير). المنطق في payrun.py (نفس MainWindow.PayRun.cs)."""
import calendar
import datetime as dt

from PySide6.QtCore import QDate, Qt
from PySide6.QtWidgets import (QCheckBox, QComboBox, QDateEdit, QFileDialog, QGridLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QScrollArea, QSpinBox, QTabWidget, QVBoxLayout, QWidget)

from .. import hr, paylink as L, payrun as P
from . import cycle_widgets as cw, table_tools as tt, theme
from .new41 import M2, _date, _Form, _num

CLR = dict(ot="#9A3412", duty="#1D4ED8", bonus="#15803D", tz="#6D28D9")
SUB = dict(ot="القيمة = (ساعات النهار × 1.35 + ساعات الليل × 1.7) × الأجر ÷ 210 — الثالثات بتتحسب نهار", duty="القيمة = ساعات الورديات × الشامل ÷ 210", bonus="القيمة = الشهري × نسبة الحافز — واللي مجموع أيامه عدّى 6 يتحرم", tz="مبلغ كل موظف ناقص الضريبة اللي إنت بتحددها")
WD = ["السبت", "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة"]
_TAX = ["النسبة العادية", "نسبة تانية %", "مبلغ بإيدي", "معادلة", "صفّر الضريبة الشهر ده"]
_MODE = ["", "pct", "man", "f", "zero"]
H = lambda v: f"{v:g}" if v else ""


def hint(t): l = theme.hint(t); l.setWordWrap(True); return l


def hours(v=0.0, top=24): n = _num(v); n.setRange(0, top); return n


class SkipCalendar(QWidget):
    """نتيجة الشهر: دوسة على اليوم تشيله من الثالثات ودوسة ترجّعه، والتكليف متعلّم لوحده."""
    def __init__(self, y, m, old, fri):
        super().__init__(); self.y, self.m, self.fri = y, m, fri; self.duty = {d.day: t for d, t in P.duty_days().items() if (d.year, d.month) == (y, m)}; self.on = {d.day for d in P.skip_days(old, y, m, False)} - set(self.duty)
        v = QVBoxLayout(self); v.setContentsMargins(0, 0, 0, 0); g = QGridLayout(); g.setSpacing(4); v.addLayout(g); self.b = {}; off = (dt.date(y, m, 1).weekday() + 2) % 7
        for i, t in enumerate(WD): l = QLabel(t); l.setAlignment(Qt.AlignCenter); l.setStyleSheet("font-weight:bold"); g.addWidget(l, 0, i)
        for d in range(1, calendar.monthrange(y, m)[1] + 1):
            b = QPushButton(str(d)); b.setAutoDefault(False); b.setMinimumHeight(30); b.clicked.connect(lambda _=False, x=d: self.toggle(x)); self.b[d] = b; g.addWidget(b, 1 + (off + d - 1) // 7, (off + d - 1) % 7)
            if d in self.duty: b.setToolTip(f"{self.duty[d]} — بيتشال لوحده")
        self.sum = QLabel(""); self.sum.setStyleSheet("font-weight:bold;color:#334155"); self.sum.setWordWrap(True); v.addWidget(self.sum); fri.toggled.connect(self.paint); self.paint()

    def isfri(self, d): return dt.date(self.y, self.m, d).weekday() == 4

    def toggle(self, d):
        if d not in self.duty: self.on ^= {d}; self.paint()

    def paint(self, *_):
        for d, b in self.b.items():
            bg, fg = ("#EDE9FE", "#6D28D9") if d in self.duty else ("#DC2626", "#FFFFFF") if d in self.on or self.fri.isChecked() and self.isfri(d) else ("#FEF3C7", "#92400E") if self.isfri(d) else ("#FFFFFF", "#1C2635")
            b.setStyleSheet(f"QPushButton{{background:{bg};color:{fg};border:1px solid #CBD5E1;border-radius:6px;font-weight:bold;padding:4px}}")
        l = [str(d) for d in sorted(self.on)] + (["كل الجُمَع"] if self.fri.isChecked() else []) + ([f"{'، '.join(map(str, sorted(self.duty)))} (تكليف)"] if self.duty else [])
        self.sum.setText("هيتشال: " + "، ".join(l) if l else "مفيش أيام هتتشال — كل الليالي هتتحسب")

    def text(self): return " ".join(map(str, sorted(self.on)))


class EditDialog(_Form):
    """تعديل سطر موظف، والصافي بيتحسب قدامك."""
    def __init__(self, page, x, r):
        super().__init__(f"{x['code']} — {x['name']}", page, 1000 if r["kind"] == "ot" else 680, "💾 حفظ وحساب"); self.x, self.r = x, r; k = self.k = r["kind"]; self.w = {}; self.day = {}
        self.pm = self.field("الصرف", QComboBox()); self.pm.addItems(["بنك", "مصنع"]); self.pm.setCurrentText(x["pay_method"]); F = lambda c, l, top=1e9: self.w.__setitem__(c, self.field(l, hours(x[c], top)))
        if k[0] == "t": F("amount", "المبلغ")
        else: F("base", dict(ot="الأجر", bonus="الشهري").get(k, "الشامل"))
        if k == "ot": F("h3", "الثالثات", 744)
        if k == "duty":
            for c, l in (("h1", "وردية أولى (ساعات)"), ("h2", "وردية تانية (ساعات)"), ("h3", "وردية تالتة (ساعات)")): F(c, l, 24)
        if k == "bonus":
            for c, l in P.DAYS: F(c, l, 31)
        self.note = self.field("ملاحظات", QLineEdit(x["note"] or ""), True)
        if k == "ot":
            m = P.day_map(x["days"]); self.n = max([calendar.monthrange(r["year"], r["month"])[1]] + [d for d, (a, b) in m.items() if a + b]); h = QHBoxLayout(); self.qd = QComboBox(); self.qd.addItems([str(d) for d in range(1, self.n + 1)]); self.qs = QComboBox(); self.qs.addItems(P.SHIFTS)
            for a in (QLabel("اليوم"), self.qd, QLabel("وردية"), self.qs, theme.btn("⬇ حط", "blue", self.put), hint("أو اكتب النهار والليل بإيدك تحت")): h.addWidget(a)
            self.body.addLayout(h); box = QWidget(); g = QGridLayout(box); g.setSpacing(4)
            for d in range(1, self.n + 1):
                a, b = (hours(z) for z in m.get(d, (0, 0))); self.day[d] = (a, b); i, j = divmod(d - 1, 4); l = QLabel(f"{d}"); l.setStyleSheet("font-weight:bold"); g.addWidget(l, i, j * 3); g.addWidget(a, i, j * 3 + 1); g.addWidget(b, i, j * 3 + 2); a.setPrefix("ن "); b.setPrefix("ل ")
            sc = QScrollArea(); sc.setWidgetResizable(True); sc.setWidget(box); sc.setMinimumHeight(300); self.body.addWidget(sc)
        self.live = QLabel(""); self.live.setWordWrap(True); self.live.setStyleSheet("color:#166534;font-weight:bold"); self.body.addWidget(self.live)
        for w in [*self.w.values(), *(z for p in self.day.values() for z in p)]: w.valueChanged.connect(self.show_)
        self.show_(); self.done_building()

    def put(self):
        i = self.qd.currentIndex(); a, b = P.shift_hours(self.r, self.qs.currentText()); self.day[i + 1][0].setValue(a); self.day[i + 1][1].setValue(b)
        if i < self.n - 1: self.qd.setCurrentIndex(i + 1)

    def days(self): return {d: (a.value(), b.value()) for d, (a, b) in self.day.items()}
    def vals(self): return {c: self.x[c] if abs(w.value() - (self.x[c] or 0)) < .005 else w.value() for c, w in self.w.items()}         # القيمة بكسورها لو ما اتلمستش

    def show_(self, *_):
        v = self.vals(); k = self.k
        if k == "ot": v["days"] = P.day_json(self.days())
        z = P.preview(self.x, self.r, v); self.live.setText((f"الساعات: {z['hours']:g}   •   " if k in ("ot", "duty") else f"مجموع الأيام: {z['total_days']:g}   •   " if k == "bonus" else "") + f"القيمة: {M2(z['gross'])}   •   الضريبة ({z['tax_l']}): {M2(z['tax'])}" + (f"   •   التأمين: {M2(z['ins'])}" if z["ins"] else "")
                                                       + (f"   •   خصم الغياب: {M2(z['ded'])}" if k == "bonus" else "") + f"   •   الصافي: {M2(z['net'])}" + (" — يتحرم" if z["deprived"] else ""))

    def save(self):
        v = self.vals(); i = self.x["id"]
        if self.k == "ot": P.set_days(i, self.days())
        if self.k == "bonus" and any(v[c] != (self.x[c] or 0) for c, _ in P.DAYS): v["days"] = P.HAND
        P.set_values([i], dict(v, pay_method=self.pm.currentText(), note=self.note.text()))


class TaxDialog(_Form):
    def __init__(self, page, l, r):
        x = l[0]; super().__init__(f"ضريبة {x['code']} — {x['name']}" if len(l) == 1 else f"ضريبة {len(l)} موظف", page, 640); self.l, self.r, self.user = l, r, page.user.username
        self.m = self.field("طريقة الضريبة", QComboBox()); self.m.addItems(_TAX); self.m.setCurrentIndex(_MODE.index(x["tax_mode"] or "")); self.val = self.field("النسبة أو المبلغ", _num(x["tax_val"])); self.f = self.field("المعادلة", QLineEdit(x["tax_f"] or ""), True); self.f.setPlaceholderText("مثلاً: (القيمة - 300) × 10%")
        self.live = QLabel(""); self.live.setStyleSheet("color:#166534;font-weight:bold"); self.live.setWordWrap(True); self.body.addWidget(self.live); self.body.addWidget(hint("بتتطبق على الكشف ده بس — الشهور التانية مابتتغيرش.\nالكلمات المتاحة في المعادلة: " + "، ".join(P.VARS) + "، وكمان أكبر( ، ) وأقل( ، )"))
        for s in (self.m.currentIndexChanged, self.val.valueChanged, self.f.textChanged): s.connect(self.show_)
        self.show_(); self.done_building()

    def show_(self, *_):
        md = _MODE[self.m.currentIndex()]; self.val.setEnabled(md in ("pct", "man")); self.f.setEnabled(md == "f"); z = P.preview(self.l[0], self.r, dict(tax_mode=md, tax_val=self.val.value(), tax_f=self.f.text()))
        self.live.setText("⚠ " + z["tax_err"] if z["tax_err"] else f"{z['code']} — {z['name']}: القيمة {M2(z['gross'])}   •   الضريبة {M2(z['tax'])}   •   الصافي {M2(z['net'])}")

    def save(self): P.set_tax(self.r["id"], [x["id"] for x in self.l], _MODE[self.m.currentIndex()], self.val.value(), self.f.text(), self.user)


class DayDialog(_Form):
    """إدخال باليوم: يوم واحد لكل الموظفين المحدَّدين — بالإيد أو بالوردية."""
    def __init__(self, page, l, r):
        y, m = r["year"], r["month"]; super().__init__(f"ساعات يوم — {P.MONTHS[m]} {y} — {len(l)} موظف", page, 660); self.l, self.r, self.user = l, r, page.user.username; self.big = len(l) > 150; self.bx = []; t = dt.date.today()
        self.d = self.field("اليوم", QComboBox()); self.d.addItems([str(i) for i in range(1, calendar.monthrange(y, m)[1] + 1)]); self.d.setCurrentIndex(t.day - 1 if (t.year, t.month) == (y, m) else 0); self.s = self.field("وردية (بتملا النهار والليل)", QComboBox()); self.s.addItems(["بإيدي"] + P.SHIFTS)
        self.a, self.b = self.field("نهار للكل", hours()), self.field("ليل للكل", hours()); self.s.currentIndexChanged.connect(self.pick)
        if not self.big:
            self.body.addWidget(theme.btn(f"⬇ حط الرقمين دول لكل الـ {len(l)}", "blue", lambda: [(a.setValue(self.a.value()), b.setValue(self.b.value())) for _, a, b in self.bx])); box = QWidget(); g = QGridLayout(box); g.setColumnStretch(0, 1)
            for j, h in enumerate(("الموظف", "نهار", "ليل")): z = QLabel(h); z.setStyleSheet("font-weight:bold"); g.addWidget(z, 0, j)
            for i, x in enumerate(l, 1): a, b = hours(), hours(); g.addWidget(QLabel(f"{x['code']} — {x['name']}"), i, 0); g.addWidget(a, i, 1); g.addWidget(b, i, 2); self.bx.append((x, a, b)); a.valueChanged.connect(self.sum_); b.valueChanged.connect(self.sum_)
            sc = QScrollArea(); sc.setWidgetResizable(True); sc.setWidget(box); sc.setMinimumHeight(300); self.body.addWidget(sc)
        self.t = QLabel(""); self.t.setStyleSheet("color:#166534;font-weight:bold"); self.body.addWidget(self.t); self.a.valueChanged.connect(self.sum_); self.b.valueChanged.connect(self.sum_); self.d.currentIndexChanged.connect(self.load); self.load(); self.done_building()

    def pick(self, i):
        if i > 0: a, b = P.shift_hours(self.r, self.s.currentText()); self.a.setValue(a); self.b.setValue(b)

    def load(self, *_):
        for x, a, b in self.bx: u, v = P.day_map(x["days"]).get(self.d.currentIndex() + 1, (0, 0)); a.setValue(u); b.setValue(v)
        self.sum_()

    def sum_(self, *_): self.t.setText(f"هيتكتب لـ {len(self.l)} موظف: {self.a.value():g} نهار و {self.b.value():g} ليل" if self.big else f"{sum(a.value() + b.value() > 0 for _, a, b in self.bx)} موظف — نهار {sum(a.value() for _, a, _b in self.bx):g} وليل {sum(b.value() for *_, b in self.bx):g}")

    def save(self): P.set_day(self.r["id"], self.d.currentIndex() + 1, [(x["id"], self.a.value(), self.b.value()) for x in self.l] if self.big else [(x["id"], a.value(), b.value()) for x, a, b in self.bx], self.user)


class RunPage(QWidget):
    """tab: ot الإضافي / duty التكليف / bonus الحافز / tz صرف التميز."""
    def __init__(self, user, tab):
        super().__init__(); self.user, self.tab = user, tab; self.quiet = True; v = QVBoxLayout(self); self.title = "صرف التميز" if tab == "tz" else P.NAMES[tab]; t = dt.date.today()
        top = [theme.btn("➕ تكليف جديد", "green", self.new_duty), theme.btn("📅 تاريخ التكليف", "", self.duty_date)] if tab == "duty" else []
        top += [theme.btn("⤒ استيراد ملف " + dict(ot="الإضافي", duty="التكليف", bonus="الحافز", tz="التميز")[tab], "excel", self.imp), theme.btn("🗓 تجهيز الكشف", "", self.prepare), theme.btn("⚙ معاملات الحساب", "", self.cfg), theme.btn("🔄 تحديث", "", self.reload)]
        v.addWidget(cw.banner(self.title + " (سرّي)", SUB[tab], top, CLR[tab])); self.k = cw.Kpis(9 if tab == "bonus" else 8); v.addWidget(self.k); b = QHBoxLayout(); self.q = cw.search_box("كود أو اسم…", self.reload); b.addWidget(self.q, 1)
        self.kd = QComboBox(); self.kd.addItems([n for k, n in P.KINDS if k[0] == "t"]); self.ys = QSpinBox(); self.ys.setRange(2020, 2100); self.ys.setValue(t.year); self.ms = QComboBox(); self.ms.addItems(P.MONTHS[1:]); self.ms.setCurrentIndex(t.month - 1); self.du = QComboBox(); self.du.setMinimumWidth(230)
        self.fac = QComboBox(); self.fac.addItems(["كل المصانع"] + hr.factories()); self.vw = QComboBox(); self.vw.addItems(["النشطين", "المحذوفين"])
        for on, l, w in ((tab == "tz", "الصرفية", self.kd), (1, "السنة", self.ys), (1, "الشهر", self.ms), (tab == "duty", "المناسبة", self.du), (1, "المصنع", self.fac), (1, "العرض", self.vw)):
            if on: b.addWidget(QLabel(l)); b.addWidget(w)
        v.addLayout(b); self.ys.valueChanged.connect(self.period); self.ms.currentIndexChanged.connect(self.period)
        for w in (self.kd, self.du, self.fac, self.vw): w.currentIndexChanged.connect(self.reload)
        if tab == "bonus": b = QHBoxLayout(); b.addWidget(theme.btn("✏️ اكتب نسبة الحافز", "green", self.set_pct)); self.pc = QLabel(""); self.pc.setStyleSheet("color:#15803D;font-weight:bold;font-size:12pt"); b.addWidget(self.pc); b.addStretch(); v.addLayout(b)
        self.bars(v); self.info = QLabel(""); self.info.setWordWrap(True); self.info.setStyleSheet("color:#475569;font-weight:600"); v.addWidget(self.info); self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1); self.T = []
        C = [c for c in P.cols("t2" if tab == "tz" else tab) if c[0] != "st"]; num = {"day", "night", "h1", "h2", "h3", "hours", "total_days"} | {c for c, _ in P.DAYS}; fx = lambda c: (lambda x: H(round(x[c] or 0, 2)) if c in num else M2(x[c]) if x[c] else "", "") if c in num or c == "ins" else (c, "" if c == "cat" else "m")
        base = [("الكود", "code", "b", 135), ("الاسم", "name", "r", 220)]; self.full = base + [("القسم", "dept", "", 150)] + [(l, *fx(c), 165 if len(l) > 14 else 110) for c, l in C] + [("طريقة الضريبة", "tax_l", "", 125), ("الصرف", "pay_method", "", 80), ("الموقف", "st", "s", 95)]
        def dcell(d):
            def f(x): a, b = P.day_map(x["days"]).get(d, (0, 0)); return " ".join(z for z in (f"{a:g}ن" if a else "", f"{b:g}ل" if b else "") if z)
            return f
        self.tb("النسخة الكاملة", self.full)
        if tab == "ot": self.tb("ساعات الأيام", base + [(str(d), dcell(d), "", 66) for d in range(1, 32)])
        if tab == "bonus": self.tb("المحرومين", self.full)
        sh = [("كود", "code", "b", 135), ("الصافى", "net", "m", 140), ("الاسم", "name", "r", 280)]
        for n, c in (("نسخة صرف كاملة", self.full), ("البنك", self.full), ("شير البنك", sh), ("خزينة المصنع", self.full), ("كشف خزينة المصنع", [("العدد", "i", "", 70), ("كود", "code", "b", 135), ("الاسم", "name", "r", 260), ("القسم", "dept", "", 180), ("المبلغ", "net", "m", 130), ("التوقيع", lambda x: "", "", 140)])): self.tb(n, c)
        self.quiet = False; self.duties(); self.reload()

    # ---------------------------------------------------------------- بناء
    def tb(self, name, cols):
        t = cw.table([c[0] for c in cols], tuple(c[3] for c in cols)); w = QWidget(); l = QVBoxLayout(w); l.addWidget(t, 1); l.addLayout(cw.view_tools(self, t, f"{self.title} — {name}", self.q.clear)); self.tabs.addTab(w, name); self.T.append((name, t, [(c[1], c[2]) for c in cols]))
        if name not in ("شير البنك", "كشف خزينة المصنع"): t.doubleClicked.connect(lambda *_: self.edit())

    def bars(self, v):
        tab = self.tab; a = [("✏️ اكتب ساعات الأيام" if tab == "ot" else "✏️ تعديل", "primary", self.edit)] + ([("📅 إدخال باليوم (للمحدَّدين)", "blue", self.day)] if tab == "ot" else []) + [("％ الضريبة (المحدَّدين)", "gold", self.tax), ("0 صفّر الضريبة", "", self.zero), ("💳 طريقة الصرف", "", self.method), ("➕ إضافة موظف", "green", self.add)]
        if tab == "tz": a.append(("⬇ جلب الضريبة من حساب الضرائب", "blue", self.link_tax))
        if tab == "ot": a.append(("⬇ جلب الثالثات من الورديات", "blue", self.thirds))
        if tab == "bonus": a.append(("⬇ جلب المؤثرات", "blue", self.effects))
        if tab == "duty": a.append(("⬇ وردية للمحدَّدين", "", self.duty_hours))
        c = [("🗑 نقل المحدَّد للمحذوفين", "danger", lambda: self.move(True)), ("↩ رجّع المحدَّد للنشطين", "green", lambda: self.move(False)), ("⤓ النسخة الكاملة (كل الشيتات)", "excel", lambda: self.out("full", "كامل")), ("🏦 شير البنك", "", lambda: self.out("bank", "شير_البنك")), ("🏭 كشف خزينة المصنع", "", lambda: self.out("tre", "كشف_خزينة")), ("✖ امسح الكشف كله", "danger", self.wipe), ("🖨 طباعة", "", self.prt)]
        for l in (a, c):
            b = QHBoxLayout()
            for s, k, f in l: b.addWidget(theme.btn(s, k, lambda _=False, g=f: self.go(g)))
            b.addStretch(); v.addLayout(b)

    def go(self, f):
        try: f()
        except ValueError as e: theme.warn(self, str(e))

    # ---------------------------------------------------------------- الكشف الحالي
    @property
    def ym(self): return self.ys.value(), self.ms.currentIndex() + 1
    @property
    def mo(self): y, m = self.ym; return f"{P.MONTHS[m]} {y}"
    @property
    def kind(self): return next(k for k, n in P.KINDS if n == self.kd.currentText()) if self.tab == "tz" else self.tab

    def rid(self):
        if self.tab == "duty": return self.du.currentData() or 0
        l = P.runs(self.kind, *self.ym); return l[0]["id"] if l else 0

    def need(self):
        i = self.rid()
        if not i: raise ValueError("اعمل «➕ تكليف جديد» الأول" if self.tab == "duty" else "الشهر ده لسه مفيهوش كشف — استورد ملفه أو دوس «تجهيز الكشف»")
        return i

    def make(self):
        i = self.rid()
        if i or self.tab == "duty": return i or self.need()
        return P.new(self.kind, *self.ym, "", self.user.username)

    def duties(self, pick=0):
        if self.tab != "duty": return
        self.quiet = True; cur = pick or self.du.currentData(); self.du.clear()
        for r in P.runs("duty", *self.ym): self.du.addItem(r["title"], r["id"])
        self.du.setCurrentIndex(max(0, self.du.findData(cur)) if self.du.count() else -1); self.quiet = False

    def period(self, *_): self.duties(); self.reload()
    def refresh(self): self.period()

    def sel(self, msg="علّم على موظف أو أكتر الأول"):
        t = self.T[self.tabs.currentIndex()][1]; ids = set(cw.selected_ids(t)); l = [x for x in self.all if x["id"] in ids]
        if not l: raise ValueError(msg)
        return l

    # ---------------------------------------------------------------- الأزرار
    def new_duty(self):
        y, m = self.ym; d = _Form("تكليف جديد", self, 500); t = d.field("المناسبة *", QLineEdit(), True); t.setPlaceholderText("مثلاً: ذكرى انتصارات أكتوبر"); a, b = d.field("التكليف من يوم *", _date(dt.date(y, m, 1))), d.field("لحد يوم *", _date(dt.date(y, m, 1)))
        d.body.addWidget(hint(f"هيتسجل على شهر {self.mo}. الأيام دي مابتتحسبلهاش ساعة الوردية التالتة في الإضافي.")); d.done_building(); new = []; d.save = lambda: new.append(P.new_duty(y, m, t.text(), a.date().toPython(), b.date().toPython(), self.user.username))
        if d.exec(): self.duties(new[0]); self.reload(); return True
        return False

    def duty_date(self):
        def go():
            r = P.run(self.need()); s = P.span(r) or (dt.date(*self.ym, 1),) * 2; d = _Form(f"تاريخ التكليف — {r['title']}", self, 500); a, b = d.field("من يوم *", _date(s[0])), d.field("لحد يوم *", _date(s[1])); d.body.addWidget(hint("الأيام دي اليوم فيها بيومين، فساعة الوردية التالتة الزيادة مابتتحسبش في الإضافي."))
            d.save = lambda: P.set_span(r["id"], a.date().toPython(), b.date().toPython(), self.user.username)
            if d.exec(): self.reload()
        self.go(go)

    def imp(self):
        from . import import_dialog as I
        if self.tab == "duty" and not self.rid() and not self.new_duty(): return          # التكليف: المناسبة بتتسأل قبل الملف
        had = self.rid()

        def imp(path, apply):
            i = self.make()
            try: return P.importer(i, self.user.username)(path, apply)
            finally:
                if not had and not apply and not P.lines(i, view="all"): P.remove_run(i, self.user.username)            # المعاينة مابتسيبش كشف فاضي
        if I.run(self, self.user, self.title, imp): self.reload()

    def prepare(self):
        def go():
            if self.tab == "duty": self.need()
            if theme.ask(self, f"هيتضاف لكشف «{self.title}» كل موظف على رأس العمل {'ليه مبلغ تميز ' if self.tab == 'tz' else ''}مش موجود فيه، بالأساس من «مرتبات واستحقاقات العاملين». تكمّل؟"): n = P.prepare(self.make()); self.reload(); theme.info(self, f"اتضاف {n} موظف ✓", "تم")
        self.go(go)

    def cfg(self):
        k = self.kind; i = self.rid(); r = P.run(i) if i else None; df = P.defaults(k); C = P.cfg_of(k); d = _Form(f"معاملات الحساب — {P.NAMES[k]}", self, 640); w = {c: d.field(l, _num(P.P(r, c) if r else df[c], 4)) for c, l, _ in C}; s = d.field("يتطبق على", QComboBox(), True); s.addItems(["الكشف ده بس", "الكشف ده وكل الكشوف الجديدة"] if r else ["الكشوف الجديدة"])
        d.body.addWidget(hint("الكشوف القديمة بتفضل بالنسب اللي اتصرفت بيها. الموظف اللي حددت ضريبته بإيدك مابيتغيرش."))
        def save():
            v = {c: x.value() for c, x in w.items()}
            if r: P.set_p(i, v)
            if not r or s.currentIndex(): P.set_defaults(k, v, self.user.username)
        d.save = save; d.done_building()
        if d.exec(): self.reload()

    def set_pct(self):
        i = self.rid(); d = _Form(f"نسبة الحافز — {self.mo}", self, 440); w = d.field("النسبة %", _num(P.pct(P.run(i)) if i else 0), True); w.setRange(0, 100); d.body.addWidget(hint("\n".join(["النسبة اللي طلعت في تاب «حساب حافز الإنتاج»:"] + [f"حساب {c['ml']}: {c['pct']:.2f}%" for c in P.calcs(self.ym[0]) if c["pct"] > 0]))); d.save = lambda: P.set_p(self.make(), dict(pct_manual=w.value())); d.done_building()
        if d.exec(): self.reload()

    def edit(self):
        def go():
            x = self.sel("اختار موظف من الجدول")[0]
            if EditDialog(self, x, P.run(self.need())).exec(): self.reload()
        self.go(go)

    def day(self):
        if DayDialog(self, self.sel("علّم على الموظفين الأول، وبعدها اكتب ساعات اليوم."), P.run(self.need())).exec(): self.reload()

    def tax(self):
        if TaxDialog(self, self.sel(), P.run(self.need())).exec(): self.reload()

    def zero(self):
        l = self.sel()
        if theme.ask(self, f"{len(l)} موظف يتصرفلهم من غير ضريبة في الكشف ده بس. تكمّل؟"): P.set_tax(self.need(), [x["id"] for x in l], "zero", 0, "", self.user.username); self.reload()

    def method(self):
        l = self.sel(); d = _Form(f"طريقة صرف {len(l)} موظف", self, 420); m = d.field("طريقة الصرف", QComboBox(), True); m.addItems(["بنك", "مصنع"]); d.save = lambda: P.set_values([x["id"] for x in l], dict(pay_method=m.currentText()))
        if d.exec(): self.reload()

    def add(self):
        from .hr_pages import EmployeePicker
        d = _Form(f"إضافة موظف لكشف {self.title}", self, 520, "➕ إضافة"); p = EmployeePicker(); d.field("الموظف *", p, True); d.body.addWidget(hint("بعد الإضافة دوبل كليك عليه تكمّل بياناته.")); d.done_building()
        def save():
            if not p.emp_id: raise ValueError("اختار الموظف الأول")
            P.add(self.make(), p.emp_id)
        d.save = save
        if d.exec(): self.reload()

    def link_tax(self):
        i = self.need(); ids = [x for x in cw.checked_ids(self.T[self.tabs.currentIndex()][1])]
        if not theme.ask(self, f"الضريبة بتتحسب مرة واحدة بالشرايح على كل اللي الموظف بيقبضه في «إجمالي الدخل»، وهنا بينزل نصيب الكشف ده منها.\nجلبها لـ {f'{len(ids)} محدَّد' if ids else 'كل الكشف'}؟"): return
        n, t, ms = P.link_tax(i, self.user.username, ids or None); self.reload(); theme.info(self, f"اتجابت الضريبة: {M2(t)} لـ {n} موظف ✓" + (f" — {ms} موظف مالهمش أرقام في إجمالي الدخل، ضريبتهم زي ما هي" if ms else ""), "تم")

    def thirds(self):
        y, m = self.ym; i = self.rid(); d = _Form("ساعة الوردية التالتة ← الإضافي", self, 560, "⬇ جلب"); f = QCheckBox("استبعد ليالي الجُمَع"); cal = SkipCalendar(y, m, P.skip_text(P.run(i)) if i else "", f); D = [f"{k.day} ({t})" for k, t in sorted(P.duty_days().items()) if (k.year, k.month) == (y, m)]; no = [r["title"] for r in P.runs("duty", y, m) if not P.span(r)]
        for w in (f, QLabel("دوس على اليوم اللي عايز تشيله (دوسة تانية ترجّعه)"), cal, hint(f"ساعة لكل ليلة حضور في الوردية التالتة في {self.mo}. بتتكتب فوق عمود «ثالثات» لكل الكشف، وبتتحسب بمعامل النهار. وبتفضل ثابتة لحد ما تجيبها تاني.\n" + ("أيام التكليف اللي مش هتتحسب: " + "، ".join(D) if D else "مفيش أيام تكليف متسجلة بتاريخ في الشهر ده.") + (f"\n⚠ تكليف من غير تاريخ: {'، '.join(no)} — حدّده من تاب التكليف «📅 تاريخ التكليف»." if no else ""))): d.body.addWidget(w)
        res = []

        def save():
            j = self.make()
            try: res.append(P.thirds(j, f.isChecked(), self.user.username, cal.text()))
            except ValueError:
                if not i and not P.lines(j, view="all"): P.remove_run(j, self.user.username)
                raise
        d.save = save; d.done_building()
        if d.exec(): n, h, a, off = res[0]; self.reload(); theme.info(self, (f"اتشالت أيام {'، '.join(str(x.day) for x in off)} (تكليف/عطلات) — " if off else "") + f"اتسحبت {h:g} ساعة ثالثات لـ {n} موظف ✓" + (f" — واتضاف للكشف {a} موظف" if a else ""), "تم")

    def effects(self):
        i = self.need(); a, b = hr.cycle_bounds(*self.ym)[:2]; ids = cw.checked_ids(self.T[self.tabs.currentIndex()][1]); at, by = P.fx_info(P.run(i)); d = _Form("جلب المؤثرات", self, 540, "⬇ جلب"); k = QCheckBox("سيب الأيام المكتوبة بالإيد زي ما هي"); k.setChecked(True); d.body.addWidget(k); n = []
        d.body.addWidget(hint(f"هيتجاب آخر اللي على السيستم من {a:%d/%m/%Y} لـ {b:%d/%m/%Y} لـ {f'{len(ids)} موظف محدَّد' if ids else 'كل الموظفين'}، وبيفضل ثابت لحد ما تدوس «جلب المؤثرات» تاني.\n" + (f"آخر جلب: {_at(at)} — {by}" if at else "لسه ماتجابتش قبل كده في الشهر ده."))); d.save = lambda: n.append(P.effects(i, self.user.username, ids or None, k.isChecked())[0]); d.done_building()
        if d.exec(): self.reload(); theme.info(self, f"اتجابت المؤثرات ✓ — اتغيّر {n[0]} موظف", "تم")

    def duty_hours(self):
        l = self.sel(); d = _Form(f"ساعات {len(l)} موظف", self, 560); w = {c: d.field(t, hours(v)) for c, t, v in (("h1", "وردية أولى", 14), ("h2", "وردية تانية", 0), ("h3", "وردية تالتة", 0))}; d.body.addWidget(hint("الأولى والتانية 14 ساعة، والتالتة 16")); d.save = lambda: P.set_values([x["id"] for x in l], {c: x.value() for c, x in w.items()}); d.done_building()
        if d.exec(): self.reload()

    def move(self, on):
        if not on and self.vw.currentIndex() == 0: raise ValueError("اختار «المحذوفين» من العرض الأول.")
        l = self.sel()
        if on and not theme.ask(self, f"نقل {len(l)} موظف للمحذوفين؟ تقدر ترجّعهم في أي وقت."): return
        P.set_removed([x["id"] for x in l], on); self.reload()

    def out(self, what, name):
        r = P.run(self.need()); p, _ = QFileDialog.getSaveFileName(self, "حفظ الملف", f"{name}_{P.NAMES[r['kind']].replace(' ', '_')}_{r['month']}-{r['year']}.xlsx", "Excel (*.xlsx)")
        if not p: return
        try: m = P.export(r["id"], what, self.fac.currentText(), p)
        except OSError as e: raise ValueError(f"الملف ماتحفظش (يمكن مفتوح في إكسل): {e}")
        from .. import audit
        audit.log(self.user.username, "تصدير كشف صرف", P.title_of(r), details=m); theme.info(self, "اتحفظ ✓\n" + m, "تم")

    def wipe(self):
        r = P.run(self.need())
        if theme.ask(self, f"مسح كشف «{P.title_of(r)}» بكل اللي فيه؟ مش هيرجع."): P.remove_run(r["id"], self.user.username); self.duties(); self.reload()

    def prt(self): n, t, _ = self.T[self.tabs.currentIndex()]; i = self.rid(); tt.print_view(self, t, P.title_of(P.run(i)) if i else self.title, n)

    # ---------------------------------------------------------------- العرض
    def reload(self, *_):
        if self.quiet: return
        i = self.rid(); r = P.run(i) if i else None; q, f = self.q.text().strip(), self.fac.currentText(); act = P.lines(i, q, f, r=r) if i else []; rem = self.vw.currentIndex() == 1; l = (P.lines(i, q, f, "removed", r) if i else []) if rem else act; self.all = l + ([] if l is act else act)
        pay, bk, tr = P.split(act); dep = [x for x in act if x["deprived"]]; S = lambda z, c: sum(x[c] for x in z)
        for n, x in enumerate(tr, 1): x["i"] = n
        data = {"النسخة الكاملة": l, "ساعات الأيام": [x for x in l if x["days"]], "المحرومين": dep, "نسخة صرف كاملة": pay, "البنك": bk, "شير البنك": bk, "خزينة المصنع": tr, "كشف خزينة المصنع": tr}
        from PySide6.QtGui import QBrush, QColor
        for n, t, c in self.T:
            cw.fill(t, data[n], c)
            if n in ("النسخة الكاملة", "نسخة صرف كاملة"):
                bad = {x["id"]: "#FEE2E2" if x["deprived"] or x["tax_err"] else "#FEF3C7" for x in data[n] if x["deprived"] or x["tax_err"] or x["tax_mode"] == "zero"}
                for k in range(t.rowCount() if bad else 0):
                    g = bad.get(t.item(k, 0).data(Qt.UserRole))
                    for j in range(t.columnCount() if g else 0):
                        if t.item(k, j): t.item(k, j).setBackground(QBrush(QColor(g)))
        k = [("الكشف", self.mo if i else "لسه مفيش كشف", "#1F2A37"), ("المحذوفين" if rem else "الموظفين", len(l), "#1D4ED8"), ("هيتصرفلهم", len(pay), "#7A1026"), ("القيمة", M2(S(pay, "gross")), "#0F766E"), ("الضريبة", M2(S(pay, "tax")), theme.RED), ("الصافي", M2(S(pay, "net")), theme.GREEN), ("بنك", M2(S(bk, "net")), "#7A1026"), ("خزينة المصنع", M2(S(tr, "net")), theme.AMBER)]
        if self.tab == "bonus": k.insert(3, ("المحرومين", len(dep), theme.RED)); p = P.pct(r) if r else 0; self.pc.setText(f"نسبة الحافز في الشهر ده: {p:g}%" if p else "لسه ماكتبتش نسبة الحافز للشهر ده")
        self.k.set(k); w = []
        if r:
            w.append(f"الضريبة {P.P(r, 'tax'):g}%" + (f" + تأمين {P.P(r, 'ins'):g}%" if P.P(r, "ins") and self.tab in ("duty", "tz") else "")); at, by = P.fx_info(r)
            if self.tab == "duty": s = P.span(r); w.append("⚠ التكليف من غير تاريخ" if not s else "📅 " + " → ".join(f"{d:%d/%m/%Y}" for d in dict.fromkeys(s)))
            if self.tab == "ot" and at: w.append(f"آخر جلب للثالثات: {_at(at)} — {by}")
            if self.tab == "bonus":
                fl, hn = (sum(x["days"] == z for x in act) for z in (P.FILE, P.HAND)); w.append(f"آخر جلب للمؤثرات: {_at(at)} — {by}" if at else "الأيام من الملف" if fl else "⚠ لسه ماجبتش المؤثرات للشهر ده")
                if hn: w.append(f"{hn} أيامهم مكتوبة بالإيد")
        else: w.append("مفيش تكليف في الشهر ده — دوس «➕ تكليف جديد»." if self.tab == "duty" else "الشهر ده لسه مفيهوش كشف — استورد ملفه أو دوس «🗓 تجهيز الكشف».")
        for n, t in ((sum(bool(x["tax_err"]) for x in act), "⚠ {} موظف معادلة ضريبتهم غلط"), (sum(not x["employee_id"] for x in act), "{} كود مش في التسكين"), (sum(x["tax_mode"] == "zero" for x in act), "{} من غير ضريبة")):
            if n: w.append(t.format(n))
        self.info.setText("  •  ".join(w))


_at = L.when


class FetchBar(QWidget):
    """أزرار «جلب» في المرتب/التميز الشهري: كل جلب صورة ثابتة لحد الجلب اللي بعده، ومكتوب اتجاب إمتى ومين."""
    def __init__(self, page, tz):
        super().__init__(); self.p, self.tz = page, tz; self.user = getattr(page.user, "username", ""); h = QHBoxLayout(self); h.setContentsMargins(0, 0, 0, 0); self.setVisible(bool(getattr(page, "is_admin", False)))          # المدير بس
        for t, f in ([("⬇ جلب جزاء التميز", self.pens)] if tz else [("⬇ جلب المؤثرات", self.fx), ("⬇ جلب الجزاءات", self.pens)]) + [("⬇ جلب الضريبة", self.tax), ("⬇ جلب البنود", self.its)]: h.addWidget(theme.btn(t, "blue", f))
        self.l = QLabel(""); self.l.setStyleSheet("color:#475569;font-weight:600"); self.l.setWordWrap(True); h.addWidget(self.l, 1)

    @property
    def ym(self): return self.p._yr_mo()
    @property
    def fac(self): return self.p.fac.currentText()
    @property
    def name(self): y, m = self.ym; return f"{P.MONTHS[m]} {y}"
    def paint_(self): y, m = self.ym; self.l.setText(L.info_text("tz", "جزاء التميز", y, m) if self.tz else L.info_text("pay", "المؤثرات", y, m) + "  •  " + L.info_text("pen", "الجزاءات", y, m))
    def done_(self, msg): self.p.reload(); theme.info(self.p, msg, "تم")

    def fx(self):
        y, m = self.ym; a, b = hr.cycle_bounds(y, m)[:2]; at, by, _ = L.info("pay", y, m); d = _Form("جلب المؤثرات", self.p, 540, "⬇ جلب"); k = QCheckBox("سيب الأيام المكتوبة بالإيد زي ما هي"); k.setChecked(True); d.body.addWidget(k); r = []
        d.body.addWidget(hint(f"هيتجاب آخر اللي على السيستم من {a:%d/%m/%Y} لـ {b:%d/%m/%Y}: غياب/مرضى/إصابة/بدون أجر/عيادة/تأخيرات، وبيفضل ثابت لحد ما تدوس «جلب المؤثرات» تاني.\n" + (f"آخر جلب: {_at(at)} — {by}" if at else "لسه ماتجابتش قبل كده في الشهر ده."))); d.save = lambda: r.append(L.link_effects(y, m, self.fac, self.user, k.isChecked())); d.done_building()
        if d.exec(): self.done_(f"اتجابت المؤثرات لـ {r[0][0]} موظف (من {a:%d/%m/%Y} لـ {b:%d/%m/%Y}) ✓")

    def pens(self):
        if not theme.ask(self.p, ("جلب آخر أيام جزاء التميز من التسجيل اليومي؟ هتفضل ثابتة" if self.tz else "جلب آخر مجمع للجزاءات والتلفيات من التسجيل اليومي؟ هيفضل ثابت") + " لحد ما تجيبه تاني."): return
        a, t, z, miss = L.link_penalties(*self.ym, self.tz, self.user); self.done_((f"اتجاب جزاء التميز لـ {z} موظف ✓" if self.tz else f"اتجاب {a} جزاء إداري + {t} تلفيات ✓") + (f"\n⚠ {len(miss)} كود مش في الشهر: {'، '.join(map(str, miss[:10]))}" if miss else ""))

    def tax(self):
        t = self.p.t; ids = [self.p._row_ids[r] for r in sorted({i.row() for i in t.selectionModel().selectedRows()}) if r < len(self.p._row_ids)]; ids = ids if len(ids) > 1 else []
        if not theme.ask(self.p, f"جلب ضريبة {'التميز' if self.tz else 'المرتب'} من «حساب الضرائب» بالشرايح لـ {f'{len(ids)} محدَّد' if ids else 'كل موظفين الشهر'}؟\nبتتحسب على أرقام «إجمالي الدخل»، وبتفضل ثابتة لحد ما تجيبها تاني أو تعدّلها بإيدك."): return
        n, s, ms = L.link_tax(self.tz, *self.ym, self.fac, self.user, ids or None); self.done_(f"اتجابت الضريبة: {M2(s)} — اتغيّر {n} موظف ✓" + (f" — {ms} موظف مالهمش أرقام في إجمالي الدخل، ضريبتهم زي ما هي" if ms else ""))

    def its(self):
        it = L.items(self.tz); y, m = self.ym
        if not it: theme.info(self.p, f"مفيش بنود معلّم عليها «يدخل في {'التميز' if self.tz else 'المرتب'}» — اختارها من الاستحقاقات ← «✏ تعديل أسامي البنود»"); return
        at, by, v = L.add_get(self.tz, y, m); d = _Form("جلب البنود", self.p, 540, "⬇ جلب"); r = []; nm = dict(shamel="الشامل", adaa="الأداء", arbah="الأرباح")
        d.body.addWidget(hint("\n".join(f"• {i['label']} ← {'التميز قبل الضريبة (وضريبته من حساب الضرائب)' if self.tz else nm[i['sal']]}" for i in it) + "\nاللي نزل قبل كده في الشهر ده بيتشال الأول، فمابيتحسبش مرتين.\n" + (f"آخر جلب: {_at(at)} — {by} ({len(v)} موظف)" if at else "لسه ماتجابتش في الشهر ده."))); d.save = lambda: r.append(L.link_items(self.tz, y, m, self.fac, self.user)); d.done_building()
        if d.exec(): self.done_(f"اتجابت البنود: {M2(r[0][1])} — اتغيّر {r[0][0]} موظف ✓")


class CalcPage(QWidget):
    """حساب حافز الإنتاج (ملف «حافز جديد»)."""
    K = [("qty", "كمية الإنتاج التام (م²)"), ("sort", "فرز أول %"), ("glaze", "الوفر أو العجز في الجليز"), ("disc", "خصم الفرز الرابع"), ("salaries", "إجمالي المرتبات")]

    def __init__(self, user):
        super().__init__(); self.user = user; v = QVBoxLayout(self); t = dt.date.today(); self.load_ = False
        v.addWidget(cw.banner("حساب حافز الإنتاج (سرّي)", "النسبة = (حافز الإنتاج + زيادة الفرز + الجليز) ÷ إجمالي المرتبات — بعد ما تطلع، اكتبها بنفسك في «الحافز الشهري»", [theme.btn("⤒ استيراد «حافز جديد»", "excel", self.imp), theme.btn("⚙ معاملات الحساب", "", self.table), theme.btn("🔄 تحديث", "", self.reload)], "#0F766E"))
        b = QHBoxLayout(); self.ys = QSpinBox(); self.ys.setRange(2020, 2100); self.ys.setValue(t.year); self.ms = QComboBox(); self.ms.addItems(P.MONTHS[1:]); self.ms.setCurrentIndex(t.month - 1)
        for l, w in (("السنة", self.ys), ("شهر الإنتاج", self.ms)): b.addWidget(QLabel(l)); b.addWidget(w)
        b.addStretch(); v.addLayout(b); self.ys.valueChanged.connect(self.reload); self.ms.currentIndexChanged.connect(self.reload); g = QGridLayout(); self.w = {}
        for i, (k, l) in enumerate(self.K): w = self.w[k] = _num(); g.addWidget(QLabel(l), 0, i); g.addWidget(w, 1, i); w.valueChanged.connect(self.show_)
        self.w["glaze"].setRange(-1e9, 1e12); self.w["sort"].setRange(0, 100); self.w["qty"].setRange(0, 1e12); self.w["salaries"].setRange(0, 1e12); v.addLayout(g); self.warn, self.res, self.big = QLabel(""), QLabel(""), QLabel("")
        for l, s in ((self.warn, f"color:{theme.RED};font-weight:bold"), (self.res, "font-weight:600"), (self.big, "color:#15803D;font-weight:bold;font-size:15pt")): l.setStyleSheet(s); l.setWordWrap(True); v.addWidget(l)
        b = QHBoxLayout(); b.addWidget(theme.btn("💾 حفظ الحساب", "primary", self.save)); b.addWidget(theme.btn("🗑 امسح حساب الشهر", "danger", self.wipe)); b.addWidget(theme.btn("✏️ تعديل الجدول", "", self.table)); b.addStretch(); v.addLayout(b); self.cap = QLabel(""); self.cap.setWordWrap(True); self.cap.setStyleSheet("font-weight:bold"); v.addWidget(self.cap); self.tg = QGridLayout(); self.tg.setSpacing(1); v.addLayout(self.tg)
        H_ = ["شهر الإنتاج", "الكمية", "فرز أول", "حافز الكمية", "زيادة الفرز", "الجليز", "إجمالي الحافز", "إجمالي المرتبات", "النسبة"]; self.t = cw.table(H_, (130, 130, 95, 125, 125, 125, 135, 145, 95), multi=False); self.t.setMinimumHeight(180); v.addWidget(self.t, 1); v.addLayout(cw.view_tools(self, self.t, "حساب حافز الإنتاج"))
        def pick(*_):
            r = next((x for x in self.rows if x["id"] == cw.current_id(self.t)), None)
            if r: self.ms.setCurrentIndex(r["month"] - 1)
        self.t.doubleClicked.connect(pick); self.reload()

    def rid(self): l = P.runs("calc", self.ys.value(), self.ms.currentIndex() + 1); return l[0]["id"] if l else 0
    def make(self): return P.new("calc", self.ys.value(), self.ms.currentIndex() + 1, "", self.user.username)
    def refresh(self): self.reload()
    def vals(self): return {k: w.value() for k, w in self.w.items()}

    def reload(self, *_):
        i = self.rid(); self.r = P.run(i) if i else None; self.load_ = True
        for k, w in self.w.items(): w.setValue(P.P(self.r, k) if self.r else 0)
        self.load_ = False; self.show_(); self.rows = P.calcs(self.ys.value())
        cw.fill(self.t, self.rows, [("ml", "b"), ("qty", "m"), (lambda r: f"{r['sort']:g}%", ""), ("prod", "m"), ("grade", "m"), ("glaze", "m"), ("total", "m"), ("salaries", "m"), (lambda r: f"{r['pct']:.2f}%", "")])

    def show_(self, *_):
        if self.load_: return
        v = self.vals(); T = (P.table_of(self.r) if self.r else None) or P.bonus_table(); b = P.bonus(v["qty"], v["sort"], v["glaze"], v["disc"], v["salaries"], T)
        self.res.setText(f"حافز الكمية: {M2(b['prod'])}   •   زيادة الفرز ({b['up']:g}% فوق {b['base_sort']:g}): {M2(b['grade'])}   •   الجليز: {M2(b['glaze'])}   •   إجمالي الحافز: {M2(b['total'])} ج"); self.big.setText(f"نسبة الحافز: {b['pct']:.2f}%   ← اكتبها في تاب «الحافز الشهري»"); self.warn.setText(b["msg"]); self.warn.setVisible(bool(b["msg"]))
        q, so, D = v["qty"], v["sort"], T["Daily"]; row = -1 if q <= 0 else max([i for i, d in enumerate(D) if q >= d * 30] or [0]); col = -1 if q <= 0 or so <= 0 else min(5, max(0, int((so - T["Base"]) // 5))); N = lambda x: f"{x:,.2f}".rstrip("0").rstrip(".")
        self.cap.setText("📊 جدول حافز الإنتاج الشهري (بالجنيه)" + ("" if row < 0 else f" — الكمية أقل من أول سطر ({N(D[0] * 30)})، فبتتحسب بالتناسب منه" if q < D[0] * 30 else " — الملوّن = سطر الكمية وعمود الفرز، وبيتزوّد عليه فرق الكمية لحد السطر اللي بعده"))
        while self.tg.count(): self.tg.takeAt(0).widget().deleteLater()
        for i in range(len(D) + 1):
            for j in range(8):
                k = j - 2; t = (["متوسط يومي", "كمية الإنتاج في الشهر"][j] if j < 2 else f"فرز {T['Base'] + k * 5:g}%") if i == 0 else N(D[i - 1]) if j == 0 else N(D[i - 1] * 30) if j == 1 else N(T["At"][i - 1] + T["Step"] * k); on = i - 1 == row and k == col and k >= 0 and i > 0; hd = i == 0 or j < 2
                l = QLabel(t); l.setAlignment(Qt.AlignCenter); l.setStyleSheet(f"background:{'#0F766E' if on else '#CCFBF1' if hd else '#F0FDFA' if i == row + 1 else '#FFFFFF'};color:{'#FFFFFF' if on else '#1F2A37'};{'font-weight:bold;' if on or hd else ''}border:1px solid #CBD5E1;padding:3px"); self.tg.addWidget(l, i, j)

    def save(self):
        v = self.vals()
        if v["qty"] <= 0: theme.warn(self, "اكتب كمية الإنتاج الأول"); return
        if v["salaries"] <= 0: theme.warn(self, "اكتب إجمالي المرتبات الأول"); return
        P.set_p(self.make(), v); self.reload(); theme.info(self, "اتحفظ الحساب ✓ — النسبة تكتبها بنفسك في «الحافز الشهري»", "تم")

    def wipe(self):
        i = self.rid()
        if not i: theme.info(self, "الشهر ده مفيهوش حساب محفوظ"); return
        if theme.ask(self, f"مسح حساب {self.ms.currentText()} {self.ys.value()}؟"): P.remove_run(i, self.user.username); self.reload()

    def table(self):
        T = P.bonus_table(); d = _Form("معاملات حافز الإنتاج", self, 660); b, s = d.field("أساس الفرز الأول %", _num(T["Base"])), d.field("زيادة الحافز لكل 5% فرز", _num(T["Step"])); w = [(d.field(f"شريحة {i}: متوسط الإنتاج اليومي", _num(a)), d.field(f"شريحة {i}: الحافز عند أساس الفرز", _num(c))) for i, (a, c) in enumerate(zip(T["Daily"], T["At"]), 1)]
        d.body.addWidget(hint("ده جدول ملف «حافز جديد». الشهور المحفوظة بتفضل بجدولها لحد ما تدوس «حفظ الحساب» تاني.")); d.save = lambda: P.set_bonus_table(dict(Base=b.value(), Step=s.value(), Daily=[x.value() for x, _ in w], At=[y.value() for _, y in w]), self.user.username); d.done_building()
        if d.exec(): self.reload()

    def imp(self):
        from . import import_dialog as I
        had = self.rid()

        def imp(path, apply):
            i = self.make()
            try: return P.importer_calc(i)(path, apply)
            finally:
                if not had and not apply: P.remove_run(i, self.user.username)
        if I.run(self, self.user, "حساب حافز الإنتاج", imp): self.reload()
