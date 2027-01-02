"""أرصدة إجازات الموظفين (أرصدة / مطابقة السنين / توزيع أول السنة) وصحيفة الإجازات — المنطق في leaves.py (نفس MainWindow.Hr2.cs)."""
import datetime as dt

from PySide6.QtCore import Qt
from PySide6.QtGui import QBrush, QColor
from PySide6.QtWidgets import QCheckBox, QComboBox, QFileDialog, QHBoxLayout, QLabel, QLineEdit, QTabWidget, QVBoxLayout, QWidget

from .. import hr, leaves as L
from .. import services as sv
from . import cycle_widgets as cw, table_tools as tt, theme
from .new41 import _Form, _num
from .payrun_ui import hint

F, HT = L.F, "#0E7490"
G = lambda v: ("\u200e" if v < 0 else "") + F(v)          # السالب جوه جملة عربي: العلامة ماتتقلبش
_f = lambda k: (lambda r: "—" if r.get(k) is None else F(r[k]))
YC = [("السنة", "year", "b", 110), ("إجمالي رصيد السنة", _f("ot"), "", 130), ("منهم سنوي", _f("oa"), "", 105), ("منهم عارضة", _f("oc"), "", 105), ("إجمالي الباقي", _f("lt"), "", 115), ("مرحّل سنوي", _f("ka"), "", 105), ("إجمالي سنوي", _f("at"), "", 110), ("استنفذ سنوي", _f("au"), "", 110), ("باقي سنوي", _f("al"), "", 105), ("رحّل للي بعدها", _f("na"), "", 120),
      ("مرحّل عارضة", _f("kc"), "", 115), ("إجمالي عارضة", _f("ct"), "", 120), ("استنفذ عارضة", _f("cu"), "", 120), ("باقي عارضة", _f("cl"), "", 115), ("رحّل عارضة للي بعدها", _f("nc"), "", 155), ("حالة السنة", "st", "", 160)]
EMP = [("الكود", "code", "b", 120), ("اسم الموظف", "name", "r", 220), ("القسم", "dept", "", 150)]
ed = lambda u: sv.has_perm(u, "settings") or sv.has_perm(u, "hr")


def days(v=0.0): n = _num(v); n.setRange(0, 365); return n


def years_box(v): b = QComboBox(); b.addItems([str(y) for y in L.years()]); b.setCurrentText(str(v)); return b


def paint(t, rows, style):
    c = {r["id"]: style(r) for r in rows}
    for i in range(t.rowCount()):
        s = c.get(t.item(i, 0).data(Qt.UserRole))
        for j in range(t.columnCount() if s else 0): t.item(i, j).setForeground(QBrush(QColor(s[0]))); t.item(i, j).setBackground(QBrush(QColor(s[1])))


def mk(cols): return cw.table([c[0] for c in cols], tuple(c[3] for c in cols))
def put(t, rows, cols): cw.fill(t, rows, [(c[1], c[2]) for c in cols])


def chosen(t, rows, msg="علّم على موظف أو أكتر الأول"):
    ids = set(cw.selected_ids(t)); l = [r for r in rows if r["id"] in ids]
    if not l: raise ValueError(msg)
    return l


class BalForm(_Form):
    """رصيد سنة لموظف: «الإجمالي» شامل العارضة (21 منهم 7)، والمستنفذ، والترحيل. eid=0 → بيختار الموظف من هنا."""
    def __init__(self, page, eid, y, user):
        super().__init__("رصيد لموظف", page, 660); self.user, self.eid = user, eid
        if not eid:
            from .hr_pages import EmployeePicker
            self.p = EmployeePicker(on_pick=self.pick); self.field("الموظف *", self.p, True)
        self.y = self.field("رصيد سنة", years_box(y), True); self.t = self.field("إجمالي رصيد السنة (سنوي + عارضة)", days()); self.c = self.field("منهم عارضة", days()); self.ua = self.field("استنفذ سنوي (من غير العارضة)", days()); self.uc = self.field("استنفذ عارضة", days())
        self.k = QCheckBox("رحّل باقي السنة اللي قبلها فوق رصيد السنة"); self.body.addWidget(self.k); self.h, self.i = QLabel(""), hint(""); self.h.setStyleSheet(f"color:{HT};font-weight:bold"); self.body.addWidget(self.h); self.body.addWidget(self.i); self.t.valueChanged.connect(self.sum_); self.c.valueChanged.connect(self.sum_); self.y.currentIndexChanged.connect(self.load); self.load(); self.done_building()

    def pick(self, e): self.eid = e; self.load()
    def sum_(self, *_): a = self.t.value() - self.c.value(); self.h.setText("⚠ العارضة أكبر من الإجمالي" if a < 0 else f"يعني: {F(a)} سنوي + {F(self.c.value())} عارضة = {F(self.t.value())} يوم")

    def load(self, *_):
        y = int(self.y.currentText())
        if not self.eid: self.i.setText("دوّر على الموظف بالكود أو الاسم الأول"); self.t.setValue(21); self.c.setValue(7); self.k.setChecked(True); self.sum_(); return
        v = L.year_of(self.eid, y); x = L.year_balances([self.eid], y - 1)[0]; self.who = f"{x['code']} — {x['name']}"; self.setWindowTitle(f"رصيد إجازات سنة {y} — {self.who}"); self.t.setValue(v.oa + v.oc if v.row else x["sug"] + 7); self.c.setValue(v.oc if v.row else 7); self.ua.setValue(v.au); self.uc.setValue(v.cu); self.k.setChecked(not v.row or v.carry); self.sum_()
        self.i.setText(f"{self.who} · خدمة {x['years']:.1f} سنة · رصيد {y}: {'متسجّل — هتعدّله' if v.row else 'لسه منزلش'} · باقي {y - 1}: سنوي {G(x['al'])} وعارضة {G(x['cl'])}")

    def save(self):
        if not self.eid: raise ValueError("اختار الموظف الأول")
        y, a = int(self.y.currentText()), self.t.value() - self.c.value()
        if a < 0: raise ValueError("العارضة أكبر من إجمالي الرصيد — الإجمالي شامل العارضة (21 منهم 7)")
        L.set_balance(self.eid, a, self.c.value(), year=y, carry=self.k.isChecked(), ua=self.ua.value(), uc=self.uc.value()); hr.log_action("تعديل رصيد إجازات", self.who, f"سنة {y}: إجمالي {F(self.t.value())} — سنوي {F(a)} استنفذ {F(self.ua.value())} — عارضة {F(self.c.value())} استنفذ {F(self.uc.value())}", user=self.user)
        v, n = L.year_of(self.eid, y), L.year_of(self.eid, y + 1); self.msg = f"اتسجّل رصيد {y} لـ {self.who} ✓ الباقي: سنوي {G(v.al)} وعارضة {G(v.cl)}" + (f"\n⚠ سنة {y + 1} متسجّلة «من غير ترحيل» — افتحها وعلّم «رحّل باقي السنة اللي قبلها» لو عايز الباقي ينزل عليها" if n.row and not n.carry else "")


class AdjForm(_Form):
    """زوّد أو اخصم أيام لموظف أو أكتر، بسبب متسجّل في سجل التدقيق."""
    def __init__(self, page, l, y, user):
        self.ids = list(dict.fromkeys(r["eid"] for r in l)); self.user, one = user, f"{l[0]['code']} — {l[0]['name']}"; super().__init__(f"زيادة / خصم رصيد — {one}" if len(self.ids) == 1 else f"زيادة / خصم رصيد لـ {len(self.ids)} موظف", page, 620)
        self.op = self.field("العملية", QComboBox()); self.op.addItems(["زوّد على الرصيد", "اخصم من الرصيد"]); self.kd = self.field("من أنهي رصيد", QComboBox()); self.kd.addItems(["سنوي", "عارضة"]); self.n = self.field("عدد الأيام", days(1)); self.y = self.field("سنة", years_box(y)); self.r = self.field("السبب", QLineEdit(), True); self.r.setPlaceholderText("مثلاً: بدل راحة / تسوية رصيد"); self.i = QLabel(""); self.body.addWidget(self.i)
        for s in (self.op.currentIndexChanged, self.kd.currentIndexChanged, self.n.valueChanged, self.y.currentIndexChanged): s.connect(self.show_)
        self.show_(); self.done_building()

    @property
    def d(self): return self.n.value() * (-1 if self.op.currentIndex() else 1)

    def show_(self, *_):
        if len(self.ids) > 1: self.i.setText(f"هيتطبق على {len(self.ids)} موظف"); return
        v = L.year_of(self.ids[0], int(self.y.currentText())); x = v.cl if self.kd.currentIndex() else v.al; self.i.setText(f"الباقي {F(x)} ← هيبقى \u200e{F(x + self.d)}"); self.i.setStyleSheet(f"color:{theme.RED if x + self.d < 0 else HT};font-weight:bold")

    def save(self): c = L.adjust(self.ids, self.kd.currentIndex() == 1, self.d, int(self.y.currentText()), self.r.text(), self.user); self.msg = f"{'اتخصم' if self.d < 0 else 'اتزوّد'} {F(self.n.value())} يوم {self.kd.currentText()} لـ {c} موظف ✓"


class RecForm(_Form):
    """إقرار المطابقة: بيعرض السنين بأرقامها قبل التأكيد، وبيطبع ورقة التوقيع. مابيغيّرش أي رصيد."""
    def __init__(self, page, eid, y1, y2, user):
        x = L.sheet(eid, y1, y2); self.ys = [r for r in x["years"] if r["any"]]; self.a = (eid, y1, y2); self.user = user
        if not self.ys: raise ValueError("مفيش رصيد ولا إجازات مسجّلة للموظف في السنين دي — نزّل الرصيد الأول من «✏️ تعديل الرصيد».")
        super().__init__(f"إقرار مطابقة رصيد الإجازات — {x['code']} — {x['name']}", page, 820, "✔ تأكيد الإقرار"); self.body.addWidget(hint("راجع الأرقام: لو صح دوس «تأكيد الإقرار». الإقرار إثبات إن الموظف راجع رصيده — مابيغيّرش أي رصيد."))
        for r in self.ys:
            l = QLabel(f"سنة {r['year']}:  الرصيد {F(r['ot'])}     |     سنوي {F(r['oa'])} + مرحّل {F(r['ka'])} − استنفذ {F(r['au'])} = باقي {G(r['al'])}     |     عارضة {F(r['oc'])} + مرحّل {F(r['kc'])} − استنفذ {F(r['cu'])} = باقي {G(r['cl'])}"); l.setStyleSheet(f"font-weight:bold;color:{theme.RED if r['al'] < 0 or r['cl'] < 0 else '#0F172A'}"); self.body.addWidget(l)
        self.n = QLineEdit(); self.n.setPlaceholderText("ملاحظة (اختياري)"); self.body.addWidget(self.n); self.pr = QCheckBox("اطبع ورقة الإقرار للتوقيع"); self.pr.setChecked(True); self.body.addWidget(self.pr); self.done_building()

    def save(self): c = L.reconcile(*self.a, self.n.text(), self.user); self.msg = f"اتسجّل إقرار المطابقة عن {c} سنة ✓"


class _P(QWidget):
    """مشترك: تشغيل بالرسايل، وفتح الفورمات."""
    def __init__(self, user): super().__init__(); self.user = user; self.un = getattr(user, "username", "")

    def go(self, f):
        def run(*_):
            try: f()
            except ValueError as e: theme.warn(self, str(e))
        return run

    def form(self, d):
        if d.exec(): self.reload(); theme.info(self, d.msg, "تم"); return True

    def rec(self, eid, y1, y2):
        d = RecForm(self, eid, y1, y2, self.un)
        if self.form(d) and d.pr.isChecked(): tt.print_html(self, "إقرار مطابقة رصيد الإجازات", L.sheet_html(eid, d.ys[0]["year"], d.ys[-1]["year"], False, d.n.text().strip() or "إقرار مطابقة الرصيد"))

    def bar(self, v, l):
        b = QHBoxLayout()
        for t, k, f in l: b.addWidget(theme.btn(t, k, self.go(f)))
        b.addStretch(); v.addLayout(b)

    def load_xlsx(self, year):
        from . import import_dialog as I
        if I.run(self, self.user, "أرصدة إجازات الموظفين", L.importer(year, self.un)): self.reload()

    def save_tpl(self, q, a, b):
        p, _ = QFileDialog.getSaveFileName(self, "حفظ القالب", f"ارصدة_السنين_{a}_{b}.xlsx", "Excel (*.xlsx)")
        if p:
            try: n = L.template(p, q, a, b)
            except OSError as e: raise ValueError(f"الملف ماتحفظش (يمكن مفتوح في إكسل): {e}")
            theme.info(self, f"اتحفظ القالب ✓ — {n} موظف، وفيه المسجّل فعلاً", "تم")

    def refresh(self): self.reload()


class ListTab(_P):
    C = EMP + [("إجمالي الباقي", _f("lt"), "b", 115), ("المستحق سنوي بالمرحّل", _f("at"), "", 165), ("مستخدم سنوي", _f("au"), "", 115), ("باقي سنوي", _f("al"), "", 105), ("المستحق عارضة بالمرحّل", _f("ct"), "", 170), ("مستخدم عارض", _f("cu"), "", 115), ("باقي عارض", _f("cl"), "", 105), ("حالة الرصيد", "st", "", 130)]

    def __init__(self, user):
        super().__init__(user); v = QVBoxLayout(self); self.k = cw.Kpis(4); v.addWidget(self.k); b = QHBoxLayout(); self.q = cw.search_box("كود أو اسم الموظف…", self.reload); self.y = years_box(dt.date.today().year); self.y.currentIndexChanged.connect(self.reload); b.addWidget(self.q, 1); b.addWidget(QLabel("رصيد سنة")); b.addWidget(self.y); v.addLayout(b); Y = lambda: int(self.y.currentText()); one = lambda: chosen(self.t, self.rows, "اختار موظف")[0]; E = lambda: self.form(BalForm(self, one()["id"], Y(), self.un))
        self.bar(v, ([("➕ رصيد لموظف", "primary", lambda: self.form(BalForm(self, 0, Y(), self.un))), ("➕➖ زوّد / اخصم أيام", "blue", lambda: self.form(AdjForm(self, chosen(self.t, self.rows), Y(), self.un))), ("✏️ تعديل الرصيد", "", E), ("⬆ استيراد أرصدة من Excel", "excel", lambda: self.load_xlsx(Y()))] if ed(user) else [])
                 + [("🖨 صحيفة إجازات الموظف", "", lambda: tt.print_html(self, "صحيفة إجازات الموظف", L.sheet_html(one()["id"], Y() - 2, Y())))])
        self.t = mk(self.C); v.addLayout(cw.view_tools(self, self.t, "أرصدة إجازات الموظفين", self.q.clear)); v.addWidget(self.t, 1)
        if ed(user): self.t.doubleClicked.connect(self.go(E))
        self.reload()

    @staticmethod
    def style(r):
        a, c = r["al"], r["cl"]
        if a < -.001 or c < -.001 or r["at"] > .001 >= a or r["ct"] > .001 >= c: return "#B91C1C", "#FEF2F2"            # خلص أو سالب
        if r["at"] > .001 and a <= 3 or r["ct"] > .001 and c <= 1: return "#B45309", "#FEF3C7"                          # قرب يخلص

    def reload(self, *_):
        y = int(self.y.currentText()); l = self.rows = [dict(r, st="لسه منزلش رصيد" if not r["yr"] else "✓ نزل" if r["yr"] == y else f"باقي {r['yr']}") for r in L.balances(self.q.text(), y)]; put(self.t, l, self.C); paint(self.t, l, self.style); one = l[0] if len(l) == 1 else None
        self.k.set([("عدد الموظفين", len(l), HT), ("المستحق سنوي", F(one["at"]) if one else "—", theme.GREEN), ("المستحق عارض", F(one["ct"]) if one else "—", "#7A1026"), ("متجاوزين الرصيد", sum(r["al"] < 0 or r["cl"] < 0 for r in l), theme.RED)])


class MatchTab(_P):
    C = EMP + YC

    def __init__(self, user):
        super().__init__(user); v = QVBoxLayout(self); self.k = cw.Kpis(5); v.addWidget(self.k); b = QHBoxLayout(); t = dt.date.today().year; self.q = cw.search_box("كود أو اسم الموظف…", self.reload); self.y1, self.y2 = years_box(t - 2), years_box(t); b.addWidget(self.q, 1)
        for l, w in (("من سنة", self.y1), ("إلى سنة", self.y2)): b.addWidget(QLabel(l)); b.addWidget(w); w.currentIndexChanged.connect(self.reload)
        v.addLayout(b); v.addWidget(hint("رصيد السنة + المرحّل − اللي استنفذه = الباقي، والباقي بيترحّل لوحده للسنة اللي بعدها.   لأكتر من موظف: نزّل «قالب السنين»، املاه، واستورده.")); one = lambda: chosen(self.t, self.rows, "اختار سطر الموظف والسنة")[0]
        E = lambda: (lambda r: self.form(BalForm(self, r["eid"], r["year"], self.un)))(one())
        self.bar(v, ([("➕ رصيد لموظف", "primary", lambda: self.form(BalForm(self, 0, self.yy[1], self.un))), ("➕➖ زوّد / اخصم أيام", "blue", lambda: self.form(AdjForm(self, chosen(self.t, self.rows), self.yy[1], self.un))), ("✏️ تعديل السنة", "", E), ("✔ إقرار مطابقة للموظف", "green", lambda: self.rec(one()["eid"], *self.yy))] if ed(user) else []) + [("⬇ قالب السنين Excel", "excel", lambda: self.save_tpl(self.q.text(), *self.yy))] + ([("⬆ استيراد السنين من Excel", "excel", lambda: self.load_xlsx(dt.date.today().year))] if ed(user) else []))
        self.t = mk(self.C); v.addLayout(cw.view_tools(self, self.t, "مطابقة أرصدة السنين", self.q.clear)); v.addWidget(self.t, 1)
        if ed(user): self.t.doubleClicked.connect(self.go(E))
        self.reload()

    @property
    def yy(self): return tuple(sorted((int(self.y1.currentText()), int(self.y2.currentText()))))

    def reload(self, *_):
        a, b = self.yy; l = self.rows = L.match(self.q.text(), a, b); neg = lambda r: r["al"] < -.001 or r["cl"] < -.001; put(self.t, l, self.C); paint(self.t, l, lambda r: ("#B91C1C", "#FEF2F2") if neg(r) else None)
        self.k.set([("عدد الموظفين", len({r["code"] for r in l}), HT), ("عدد السنين", b - a + 1, "#7A1026"), ("إجمالي المستنفذ سنوي", F(sum(r["au"] for r in l)), theme.AMBER), (f"الباقي سنوي آخر {b}", F(sum(r["al"] for r in l if r["year"] == b)), theme.GREEN), ("سطور متجاوزة الرصيد", sum(map(neg, l)), theme.RED)])


class BulkTab(_P):
    """توزيع أول السنة — التعليم بيفضل لو دوّرت على غيره."""
    SC = [("كل الموظفين", "all"), ("مصنع", "factory"), ("قسم", "dept"), ("قسم فرعي", "sub"), ("كود", "code")]
    C = EMP + [("سنين الخدمة", lambda r: f"{r['years']:.1f}", "", 105), ("السن", lambda r: r["age"] or "—", "", 70), ("رصيد السنة المختارة", lambda r: f"سنوي {F(r['annual'])} · عارضة {F(r['casual'])}", "", 190), ("الباقي (للترحيل)", lambda r: f"سنوي {G(r['al'])} · عارضة {G(r['cl'])}", "", 190), ("المقترح سنوي", _f("sug"), "", 115), ("مستحق 30؟", lambda r: f"✅ مستحق 30 ({r['reason']})" if r["reason"] else "—", "", 220)]

    def __init__(self, user):
        super().__init__(user); v = QVBoxLayout(self); t = dt.date.today(); self.k = cw.Kpis(3); v.addWidget(self.k); b = QHBoxLayout(); self.q = cw.search_box("كود أو اسم الموظف — في كل الموظفين…", self.reload); self.y = years_box(t.year + (t.month >= 11)); self.sc = QComboBox(); self.keep = {}
        for n, k in self.SC: self.sc.addItem(n, k)
        self.val = QComboBox(); self.val.setEditable(True); self.val.setMinimumWidth(220); self.val.addItems([""] + hr.factories() + hr.departments()); b.addWidget(self.q, 1)
        for l, w in (("توزيع لسنة", self.y), ("النطاق", self.sc), ("المصنع / القسم / الكود", self.val)): b.addWidget(QLabel(l)); b.addWidget(w); w.currentTextChanged.connect(self.reload)
        v.addLayout(b); v.addWidget(hint("1) دوّر بالكود على موظف، أو اختار مصنع/قسم.   2) علّم عليه (التعليم بيفضل لو دوّرت على غيره).   3) «تطبيق على المحدَّد» واكتب الإجمالي ومنهم كام عارضة (21 منهم 7).   «الباقي» = اللي فاضل له من السنة اللي قبلها.   كل سنة رصيدها لوحده."))
        self.bar(v, [("✔ تطبيق على المحدَّد", "green", self.apply), ("⬇ قالب Excel", "excel", lambda: self.save_tpl(self.q.text(), int(self.y.currentText()), int(self.y.currentText()))), ("⬆ استيراد أرصدة من Excel", "excel", lambda: self.load_xlsx(int(self.y.currentText())))]); self.t = mk(self.C); v.addLayout(cw.view_tools(self, self.t, "توزيع أرصدة الإجازات", self.q.clear)); v.addWidget(self.t, 1); self.rows = []; self.reload()

    def marks(self):
        on = set(cw.checked_ids(self.t))
        for r in self.rows: self.keep.pop(r["id"], None); r["id"] in on and self.keep.__setitem__(r["id"], r)

    def reload(self, *_):
        self.marks(); y = int(self.y.currentText()); q, k, x = self.q.text().strip(), self.sc.currentData(), self.val.currentText().strip(); ids = [] if not q and k != "all" and not x else hr.employees_in_scope("search" if q else k, q or x, only_active=True); self.rows = L.year_balances(ids, y - 1); self.t.blockSignals(True); put(self.t, self.rows, self.C)
        for i in range(self.t.rowCount()):
            if self.t.item(i, 0).data(Qt.UserRole) in self.keep: self.t.item(i, 0).setCheckState(Qt.Checked)
        self.t.blockSignals(False); paint(self.t, self.rows, lambda r: ("#166534", "#F0FDF4") if r["reason"] else None); self.k.set([("الموظفين في النطاق", len(self.rows), HT), ("مستحقين ترقية (خدمة 10+ أو سن 50+)", sum(bool(r["reason"]) for r in self.rows), theme.GREEN), ("متعلّم عليهم من بحث تاني", len(set(self.keep) - {r["id"] for r in self.rows}), "#7A1026")])

    def apply(self):
        self.marks(); l = list(self.keep.values()) or chosen(self.t, self.rows); y = int(self.y.currentText()); M = [("تعيين رصيد السنة", "set"), ("زيادة على الموجود", "add"), ("خصم من الموجود", "deduct")]
        d = _Form(f"رصيد سنة {y} لـ {len(l)} موظف", self, 620, "✔ تطبيق"); m = d.field("الطريقة", QComboBox(), True); m.addItems([x[0] for x in M]); t, c = d.field("إجمالي الأيام (سنوي + عارضة)", days(21)), d.field("منهم عارضة", days(7)); au, ca = QCheckBox("السنوي تلقائي حسب الخدمة والسن (8 / 14 / 23) + 7 عارضة"), QCheckBox("رحّل باقي السنة اللي قبلها فوق رصيد السنة"); ca.setChecked(True); d.body.addWidget(au); d.body.addWidget(ca); s = QLabel(""); s.setStyleSheet(f"color:{HT};font-weight:bold"); d.body.addWidget(s)

        def show(*_):
            a = t.value() - c.value(); st = m.currentIndex() == 0; au.setEnabled(st); ca.setEnabled(st); on = not (st and au.isChecked()); t.setEnabled(on); c.setEnabled(on); s.setText("كل موظف حسب خدمته وسنه" if not on else "⚠ العارضة أكبر من الإجمالي" if a < 0 else f"يعني: {F(a)} سنوي + {F(c.value())} عارضة")
        for z in (m.currentIndexChanged, t.valueChanged, c.valueChanged, au.toggled): z.connect(show)
        show(); d.done_building()

        def save():
            k = M[m.currentIndex()][1]; auto = k == "set" and au.isChecked(); a = t.value() - c.value()
            if not auto and a < 0: raise ValueError("العارضة أكبر من إجمالي الأيام")
            n = L.apply([(r["id"], r["sug"] if auto else a, 7 if auto else c.value()) for r in l], k, self.un, y, ca.isChecked() if k == "set" else None); self.keep = {}; cw.check_all(self.t, False); d.msg = f"اتطبّق الرصيد على {n} موظف ✓ — تلاقيه في تاب «أرصدة الموظفين»"
        d.save = save; self.form(d)


class LeaveBalancesPage(QWidget):
    LOADED = True                                              # البيانات بتتحمّل مع بناء الشاشة
    TITLE = "أرصدة إجازات الموظفين"

    def __init__(self, user, start=0):
        super().__init__(); self.user = user; v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(10); v.addWidget(cw.banner(self.TITLE, "رصيد كل سنة لوحدها: السنوي والعارض، واللي استنفذه، والباقي المرحّل", color=HT)); self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1)
        for n, K in [("📋 أرصدة الموظفين", ListTab), ("🔁 مطابقة السنين", MatchTab)] + ([("📅 توزيع أرصدة أول السنة", BulkTab)] if ed(user) else []): self.tabs.addTab(K(user), n)
        self.tabs.setCurrentIndex(start); self.tabs.currentChanged.connect(lambda *_: self.refresh())

    def refresh(self): self.tabs.currentWidget().reload()


class LeaveSheetPage(_P):
    TITLE = "صحيفة الإجازات ومطابقة الرصيد"
    DC = [("م", "i", "", 60), ("التاريخ", "date", "d", 120), ("اليوم", "day", "", 100), ("نوع الإجازة", "type", "b", 160), ("الوردية", "shift", "", 140), ("المسجّل", "by", "", 140)]
    RC = EMP + [("عن سنة", "year", "b", 90), ("باقي سنوي", _f("annual"), "", 110), ("باقي عارضة", _f("casual"), "", 110), ("البيان / ملاحظات", "note", "r", 220), ("سجّل بواسطة", "by", "", 120), ("التاريخ", "at", "t", 150)]

    def __init__(self, user):
        super().__init__(user); self.emp = None; self.sh = None; v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(10); t = dt.date.today().year
        from .hr_pages import EmployeePicker, ImportDialog
        v.addWidget(cw.banner("صحيفة الإجازات ومطابقة الأرصدة", "كل سنة: كان معاه كام واستنفذ كام ورحّل كام — وإقرار المطابقة وطباعة الصحيفة", color=HT)); b = QHBoxLayout(); self.picker = EmployeePicker(on_pick=self.load, placeholder="كود أو اسم الموظف لعرض صحيفة إجازاته…"); b.addWidget(self.picker, 1); self.y1, self.y2 = years_box(t - 2), years_box(t); self.scope = QComboBox(); self.scope.addItem("السنوي والعارضة فقط", False); self.scope.addItem("جميع الإجازات", True)
        for l, w in (("من سنة", self.y1), ("إلى سنة", self.y2), ("نطاق الإجازات", self.scope)): b.addWidget(QLabel(l)); b.addWidget(w); w.currentIndexChanged.connect(self.reload)
        v.addLayout(b); self.who = QLabel(""); self.who.setWordWrap(True); self.who.setStyleSheet(f"color:{HT};font-weight:bold;font-size:12pt"); v.addWidget(self.who); self.k = cw.Kpis(6); v.addWidget(self.k)
        self.bar(v, [("🖨 طباعة صحيفة الإجازات", "primary", lambda: tt.print_html(self, "صحيفة إجازات الموظف", L.sheet_html(self.need(), *self.yy, self.scope.currentData())))] + ([("✔ إقرار مطابقة وترحيل الرصيد", "green", lambda: self.rec(self.need(), *self.yy)), ("🚫 استنفاد الرصيد (إيقاف + إقرار)", "danger", self.block), ("✏️ تعديل الرصيد", "", lambda: self.form(BalForm(self, self.need(), self.yy[1], self.un))), ("📄 قالب فاضي", "excel", lambda: ImportDialog(self, "leaves", user).template()), ("📥 استيراد إجازات Excel", "excel", lambda: ImportDialog(self, "leaves", user, on_done=self.reload).exec())] if ed(user) else []))
        self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs, 1)
        for a, n, C in (("yt", "مطابقة السنين", YC), ("t", "أيام الإجازات", self.DC), ("rt", "سجل إقرار مطابقة الرصيد", self.RC)): x = mk(C); setattr(self, a, x); w = QWidget(); l = QVBoxLayout(w); l.addLayout(cw.view_tools(self, x, n)); l.addWidget(x, 1); self.tabs.addTab(w, n)
        if ed(user): self.yt.doubleClicked.connect(self.go(lambda: self.form(BalForm(self, self.need(), cw.current_id(self.yt), self.un))))
        self.reload()

    @property
    def yy(self): return tuple(sorted((int(self.y1.currentText()), int(self.y2.currentText()))))
    def load(self, e): self.emp = e; self.reload()

    def need(self):
        if not self.emp: raise ValueError("اختار الموظف الأول من خانة البحث فوق")
        return self.emp

    def block(self):
        e = self.need(); on = hr.is_leave_blocked(e)
        if not theme.ask(self, "الموظف ده موقوف صرف إجازات. تسمح بصرف إجازات ليه تاني؟" if on else "إيقاف صرف الإجازات للموظف ده (استنفد رصيده)؟\nهيتمنع تسجيل أي إجازة ليه لحد ما تعيد تفعيله، وهيتطبع إقرار يمضيه."): return
        hr.set_leave_block(e, not on, self.un)
        if not on: tt.print_html(self, "إقرار استنفاد الرصيد", hr.leave_exhausted_ack_html(e), landscape=False)
        self.reload()

    def reload(self, *_):
        a, b = self.yy; put(self.rt, L.reconciles(a, b, self.emp or 0), self.RC); x = self.sh = L.sheet(self.emp, a, b, self.scope.currentData()) if self.emp else None; ys = x["years"] if x else []; put(self.yt, ys, YC); paint(self.yt, ys, lambda r: ("#B91C1C", "#FEF2F2") if r["al"] < -.001 or r["cl"] < -.001 else None); put(self.t, x["rows"] if x else [], self.DC)
        self.who.setText(f"{x['name']} ({x['code']}) — {x['dept'] or ''} — {x['sub'] or ''}" + ("   🚫 موقوف صرف إجازات (استنفد رصيده)" if x["blocked"] else "") if x else "اكتب كود الموظف فوق — هتظهر كل سنة: كان معاه كام واستنفذ كام ورحّل كام.")
        S = lambda k: F(sum(r[k] for r in ys)); self.k.set([(f"باقي سنوي ({b})", F(x["al"]) if x else "—", theme.GREEN), (f"باقي عارضة ({b})", F(x["cl"]) if x else "—", HT), ("استنفذ سنوي في الفترة", S("au"), "#D4A017"), ("استنفذ عارضة في الفترة", S("cu"), "#CA8A04"), ("نصف سنوي", x["half"] if x else 0, HT), ("سنين نزل رصيدها", f"{sum(r['has'] for r in ys)} من {b - a + 1}", "#1F2A37")])
