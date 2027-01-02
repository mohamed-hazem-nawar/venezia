"""تحويل بين المخازن: فورم بكذا صنف، وطلبات مخزن التصدير بموافقة المحلي والتصدير (نفس MainWindow.TrReq.cs)."""
from PySide6.QtWidgets import (QAbstractItemView, QComboBox, QDialog, QDoubleSpinBox, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QVBoxLayout, QWidget)
from PySide6.QtCore import Qt
from sqlalchemy import select

from .. import db, services as sv, trreq as tr
from ..models import Item, StockMove, Warehouse
from . import cycle_widgets as cw, table_tools as tt, theme

COLOR = "#92400E"


def q3(v): return f"{float(v or 0):,.3f}".rstrip("0").rstrip(".") or "0"


def ask_reason(parent, title, label):
    """نافذة سبب مكتوب. بترجّع النص أو None."""
    d = QDialog(parent); d.setWindowTitle(title); d.setMinimumWidth(480); d.setLayoutDirection(Qt.RightToLeft); v = QVBoxLayout(d); f = QFormLayout()
    e = QLineEdit(); f.addRow(label, e); v.addLayout(f); er = QLabel(""); er.setStyleSheet(f"color:{theme.RED};font-weight:bold"); v.addWidget(er)
    h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("رجوع", "", d.reject))
    def ok(): d.accept() if e.text().strip() else er.setText("اكتب السبب")
    h.addWidget(theme.btn("تأكيد", "primary", ok)); v.addLayout(h)
    return e.text().strip() if d.exec() else None


def print_request(parent, rid):
    r = tr.get(rid); done = r["status"] == tr.DONE
    at = lambda k: f"{r[k]:%d/%m/%Y %H:%M}" if r[k] else ""
    nm = lambda c: f" — {r[c + '_by']}" if r[c] == "ok" else ""
    head = ["م", "الكود", "الصنف", "المقاس", "الفرز", "الكراتين"]
    if done: head += ["الأمتار م2", f"رصيد {r['wf']} قبل", "بعد", f"رصيد {r['wt']} قبل", "بعد"]
    rows = []
    for i, x in enumerate(r["lines"], 1):
        c = [i, x["code"], x["name"], x["size"], x["sorting"], q3(x["boxes"])]
        if done: c += [q3(x["qty"]), q3(x["f0"]), q3(x["f0"] - x["boxes"]), q3(x["t0"]), q3(x["t0"] + x["boxes"])]
        rows.append(c)
    meta = [("من مخزن", r["wf"]), ("إلى مخزن", r["wt"]), ("تاريخ الطلب", at("at")), ("طلبه (المخزن)", r["user"]),
            ("موافقة المبيعات المحلية", f"{tr.side(r, 'loc')}  {at('loc_at')}".strip()), ("موافقة التصدير", f"{tr.side(r, 'exp')}  {at('exp_at')}".strip()),
            ("الحالة", r["status"] + (f"  {at('done_at')}" if done else "")), ("سبب التحويل", r["notes"]), ("سبب الرفض", r["reason"])]
    h = cw.document_html("إذن تحويل بين المخازن" if done else "طلب تحويل بين المخازن", r["number"], meta, head, rows, [("إجمالي الكراتين", q3(r["boxes"]))],
                         (f"مسؤول المخزن — {r['user']}", "المبيعات المحلية" + nm("loc"), "مبيعات التصدير" + nm("exp"), "المستلم"))
    tt.print_html(parent, f"تحويل {r['number']}", h, landscape=done)


def print_plain(parent, rows, wf, wt, before, notes, user):
    h = cw.document_html("إذن تحويل بين المخازن", "", [("من مخزن", wf), ("إلى مخزن", wt), ("المستخدم", user), ("ملاحظات", notes)],
                         ["م", "الكود", "الصنف", "الكمية المحوّلة", f"رصيد {wf} قبل", "بعد", f"رصيد {wt} قبل", "بعد"],
                         [(i, x["code"], x["name"], q3(x["boxes"]), q3(before[x["item_id"]][0]), q3(before[x["item_id"]][0] - x["boxes"]), q3(before[x["item_id"]][1]), q3(before[x["item_id"]][1] + x["boxes"]))
                          for i, x in enumerate(rows, 1)], [("إجمالي الكراتين", q3(sum(x["boxes"] for x in rows)))], ("أمين المخزن المحوِّل", "أمين المخزن المستلم", "المدير"))
    tt.print_html(parent, "إذن تحويل", h, landscape=True)


def _bal(iid, wid):
    with db.session() as s: q, b = sv._stock_of(s, iid, wid)
    return b or (q if sv._counts_only(wid) else 0)


class TransferDialog(QDialog):
    """تحويل بكذا صنف. لو فيه مخزن التصدير بيبقى طلب يستنى موافقتين."""
    def __init__(self, user, rid=0, parent=None):
        super().__init__(parent); self.user = user; self.rid = rid; self.rows = []; self.doc = None; self.item_id = None; self.setLayoutDirection(Qt.RightToLeft)
        old = tr.get(rid) if rid else None
        self.setWindowTitle(f"تعديل طلب التحويل {old['number']}" if old else "تحويل بين المخازن"); self.resize(980, 620); v = QVBoxLayout(self)
        self.frm, self.to = QComboBox(), QComboBox()
        with db.session() as s: whs = [(w.name, w.id) for w in s.scalars(select(Warehouse).where(Warehouse.active == True).order_by(Warehouse.sort, Warehouse.id))]  # noqa
        for c in (self.frm, self.to):
            c.addItem("— اختار —", 0)
            for n, i in whs: c.addItem(n, i)
        h = QHBoxLayout()
        for l, c in (("من مخزن *", self.frm), ("إلى مخزن *", self.to)): h.addWidget(QLabel(l)); h.addWidget(c, 1)
        v.addLayout(h)
        h = QHBoxLayout(); self.item = QLineEdit(); self.item.setPlaceholderText("اكتب كود الصنف أو دوس F2 للبحث"); self.item.returnPressed.connect(self.by_code); h.addWidget(self.item, 1)
        h.addWidget(theme.btn("🔍 اختيار صنف (F2)", "", self.pick)); h.addWidget(QLabel("الكراتين"))
        self.boxes = QDoubleSpinBox(); self.boxes.setRange(0, 1e9); self.boxes.setDecimals(3); h.addWidget(self.boxes)
        h.addWidget(theme.btn("➕ إضافة الصنف", "green", self.add)); h.addWidget(theme.btn("شيل السطر المحدد", "", self.drop)); v.addLayout(h)
        self.bal = QLabel(""); self.bal.setStyleSheet("color:#0F766E;font-weight:bold"); v.addWidget(self.bal)
        self.err = QLabel(""); self.err.setWordWrap(True); self.err.setStyleSheet(f"color:{theme.RED};font-weight:bold"); v.addWidget(self.err)
        self.t = cw.table(["الكود", "الصنف", "الكراتين", "رصيد المصدر", "رصيد الهدف"], (140, 360, 110, 130, 130), multi=False); v.addWidget(self.t, 1)
        self.why = QLineEdit(old["notes"] if old else ""); self.why.setPlaceholderText("سبب التحويل * (باقي تصدير، نقص في المحلي، ...)"); v.addWidget(self.why)
        v.addWidget(theme.hint("التحويل من أو إلى مخزن التصدير بيستنى موافقة المبيعات المحلية والتصدير قبل ما الرصيد يتحرك."))
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("إلغاء", "", self.reject)); self.b_ok = theme.btn("↔ تسجيل التحويل", "primary", self.save); h.addWidget(self.b_ok); v.addLayout(h)
        for b in self.findChildren(QPushButton): b.setAutoDefault(False); b.setDefault(False)
        if old:
            self.frm.setCurrentIndex(max(0, self.frm.findData(old["from_id"]))); self.to.setCurrentIndex(max(0, self.to.findData(old["to_id"])))
            self.rows = [dict(item_id=x["item_id"], code=x["code"], name=x["name"], boxes=x["boxes"]) for x in old["lines"]]
        for c in (self.frm, self.to): c.currentIndexChanged.connect(lambda *_: (self.show_bal(), self.fill()))
        from PySide6.QtGui import QShortcut, QKeySequence
        QShortcut(QKeySequence("F2"), self, activated=self.pick); self.fill()

    def set_item(self, iid):
        with db.session() as s: it = s.get(Item, iid)
        self.item_id = iid; self.code = it.code; self.name = it.name; self.item.setText(it.code); self.show_bal(f"{it.name} {it.size or ''} {it.sorting or ''}".strip()); self.boxes.setFocus(); self.boxes.selectAll()

    def by_code(self):
        t = self.item.text().strip()
        with db.session() as s: iid = s.scalar(select(Item.id).where(Item.code == t)) if t else None
        if iid: self.err.setText(""); self.set_item(iid); return True
        self.item_id = None; self.err.setText(f"الصنف «{t}» مش موجود في دليل الأصناف" if t else "اختار الصنف الأول"); return False

    def pick(self):
        from .items_page import ItemPicker
        d = ItemPicker(self, self.item.text().strip())
        if d.exec() and d.picked: self.set_item(d.picked)

    def show_bal(self, name=None):
        if name is not None: self._nm = name
        if not self.item_id: self.bal.setText(""); return
        self.bal.setText("     ·     ".join([getattr(self, "_nm", "")] + [f"رصيد {c.currentText()}: {q3(_bal(self.item_id, c.currentData()))}" for c in (self.frm, self.to) if c.currentData()]))

    def fill(self):
        a, b = self.frm.currentData(), self.to.currentData()
        cw.fill(self.t, [dict(id=x["item_id"], code=x["code"], name=x["name"], n=q3(x["boxes"]), f=q3(_bal(x["item_id"], a)) if a else "", t=q3(_bal(x["item_id"], b)) if b else "") for x in self.rows],
                [("code", "b"), ("name", "r"), ("n", ""), ("f", ""), ("t", "")])

    def add(self):
        self.err.setText(""); a = self.frm.currentData()
        if (not self.item_id or self.item.text().strip() != self.code) and not self.by_code(): return False
        n = self.boxes.value()
        if n <= 0: self.err.setText("اكتب عدد الكراتين"); return False
        if not a: self.err.setText("اختار المخزن المصدر الأول"); return False
        b = _bal(self.item_id, a)
        if n > b + 1e-4: self.err.setText(f"رصيد الصنف {self.code} في {self.frm.currentText()} {q3(b)} كرتونة بس"); return False
        self.rows = [x for x in self.rows if x["item_id"] != self.item_id] + [dict(item_id=self.item_id, code=self.code, name=self.name, boxes=n)]
        self.item_id = None; self.item.clear(); self.boxes.setValue(0); self.bal.setText(""); self.fill(); self.item.setFocus(); return True

    def drop(self):
        i = cw.current_id(self.t); self.rows = [x for x in self.rows if x["item_id"] != i]; self.fill()

    def save(self):
        if self.item.text().strip() and self.boxes.value() > 0 and not self.add(): return      # آخر صنف مكتوب ومتداسش عليه «إضافة»
        a, b = self.frm.currentData(), self.to.currentData(); why = self.why.text().strip(); u = self.user
        try:
            if not a or not b: raise ValueError("اختار المخزن المصدر والهدف")
            if tr.needs(a, b):
                rid, no = tr.save(u, self.rid, a, b, self.rows, why); self.doc = lambda p: print_request(p, rid)
                self.msg = f"اتسجّل الطلب {no} ✓\nالرصيد هيتحوّل لما المبيعات المحلية والتصدير يوافقوا."
            else:
                if self.rid: raise ValueError("الطلب ده لازم يفضل فيه مخزن التصدير — لو مش محتاجه الغيه واعمل تحويل عادي")
                if not sv.can(u, "warehouses"): raise ValueError("التحويل محتاج صلاحية «المخازن»")
                bf = {x["item_id"]: (_bal(x["item_id"], a), _bal(x["item_id"], b)) for x in self.rows}
                tr.transfer_all(u, self.rows, a, b, why); wf, wt, rows = self.frm.currentText(), self.to.currentText(), list(self.rows)
                self.doc = lambda p: print_plain(p, rows, wf, wt, bf, why, u.username); self.msg = "اتعمل التحويل ✓"
        except ValueError as e: self.err.setText(str(e)); return
        self.accept()


def new_transfer(parent, user, rid=0) -> bool:
    d = TransferDialog(user, rid, parent)
    if not d.exec(): return False
    if theme.ask(parent, d.msg + "\n\nتطبع ورقة التحويل دلوقتي؟", "تم"): d.doc(parent)
    return True


class RequestsDialog(QDialog):
    """قايمة الطلبات: news=True الجديد اللي يخص المستخدم (من الجرس)، وإلا آخر 60 يوم."""
    def __init__(self, user, news=False, parent=None):
        super().__init__(parent); self.user = user; self.news = news; self.changed = False; self.setLayoutDirection(Qt.RightToLeft)
        self.setWindowTitle("طلبات تحويل بين المخازن" if news else "طلبات التحويل (آخر 60 يوم)"); self.resize(1280, 560); v = QVBoxLayout(self)
        self.t = cw.table(["الطلب", "الحالة", "المبيعات المحلية", "التصدير", "من ← إلى", "الأصناف (كرتونة)", "الإجمالي", "السبب", "الوقت", "طلبه"], (90, 140, 120, 120, 170, 130, 80, 120, 130, 80), multi=False); v.addWidget(self.t, 1)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED};font-weight:bold"); h, h2 = QHBoxLayout(), QHBoxLayout()
        B = lambda s, k, f, g=None: (h if g is None else g).addWidget(theme.btn(s, k, lambda: self.run(f)))
        B("🖨 ورقة التحويل", "", lambda r: print_request(self, r["id"]), h2)
        if tr.can_loc(user): B("✓ المبيعات المحلية: موافق", "green", lambda r: self.ok(r, True)); B("✗ المحلية: رفض", "danger", lambda r: self.no(r, True))
        if tr.can_exp(user): B("✓ التصدير: موافق", "green", lambda r: self.ok(r, False)); B("✗ التصدير: رفض", "danger", lambda r: self.no(r, False))
        if tr.is_store(user): B("✎ تعديل وإعادة إرسال", "", self.edit, h2); B("إلغاء الطلب", "", self.cancel, h2)
        h.addStretch(); h2.addStretch(); v.addLayout(h); v.addLayout(h2); v.addWidget(self.err)
        v.addWidget(theme.hint("الرصيد بيتحوّل لما المبيعات المحلية والتصدير يوافقوا الاتنين — بأي ترتيب. لو اترفض بيرجع للمخزن بالسبب."))
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("بعدين" if news else "إغلاق", "", self.reject))
        if news: h.addWidget(theme.btn("✓ اطّلعت", "primary", self.seen))
        v.addLayout(h); self.load()

    def load(self):
        self.rows = tr.news(self.user) if self.news else tr.log()
        cw.fill(self.t, [dict(id=r["id"], no=r["number"], st=r["status"] + (f": {r['reason']}" if r["reason"] else ""), w=f"{r['wf'].replace('مخزن ', '')} ← {r['wt'].replace('مخزن ', '')}",
                              at=f"{r['at']:%d/%m/%Y %H:%M}", it=r["items"], b=q3(r["boxes"]), why=r["notes"], u=r["user"], l=tr.side(r, "loc"), e=tr.side(r, "exp")) for r in self.rows],
                [("no", "b"), ("st", ""), ("l", ""), ("e", ""), ("w", ""), ("it", "r"), ("b", ""), ("why", "r"), ("at", ""), ("u", "")])

    def run(self, f):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None) or (self.rows[0] if len(self.rows) == 1 else None)
        if not r: self.err.setText("دوس على الطلب من الجدول الأول"); return
        self.err.setText("")
        try: f(r)
        except ValueError as e: self.err.setText(str(e))

    def done_(self): self.changed = True; self.load()

    def ok(self, r, local):
        if tr.approve(self.user, r["id"], local): theme.info(self, f"الطلب {r['number']} اتوافق عليه من القسمين والرصيد اتحوّل ✓", "تم")
        self.done_()

    def no(self, r, local):
        w = ask_reason(self, f"رفض التحويل {r['number']} — {'المبيعات المحلية' if local else 'التصدير'}", "سبب الرفض *")
        if w: tr.reject(self.user, r["id"], local, w); self.done_()

    def edit(self, r):
        if r["status"] not in (tr.WAIT, tr.NO): raise ValueError(f"الطلب حالته «{r['status']}» — ماينفعش يتعدّل")
        if new_transfer(self, self.user, r["id"]): self.done_()

    def cancel(self, r):
        if theme.ask(self, f"تلغي طلب التحويل {r['number']}؟", "إلغاء طلب"): tr.cancel(self.user, r["id"]); self.done_()

    def seen(self): tr.seen(self.user, self.rows); self.changed = True; self.accept()


class WarehouseTransferPage(QWidget):
    """تحويل بين المخازن: حركتين مربوطتين (صادر + وارد)، ومخزن التصدير بطلب وموافقتين."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self); btns = []
        if sv.can(user, "warehouses") or tr.is_store(user): btns.append(theme.btn("↔ تحويل جديد", "primary", self.new))
        self.b_req = theme.btn("📋 طلبات التحويل", "", self.reqs); btns += [self.b_req, theme.btn("🔄 تحديث", "", self.reload)]
        v.addWidget(cw.banner("تحويل بين المخازن", "من مخزن لمخزن بكذا صنف مرة واحدة — ومخزن التصدير لازم موافقة المبيعات المحلية والتصدير", btns, COLOR))
        b = QHBoxLayout(); self.q = cw.search_box("بحث: كود / صنف / مخزن / ملاحظة…", self.reload); b.addWidget(self.q, 1); self.dr = cw.DateRange(90, on_change=self.reload); b.addWidget(self.dr); v.addLayout(b)
        self.t = cw.table(["التاريخ", "الكود", "الصنف", "المخزن", "الاتجاه", "م²", "كراتين", "البيان", "بواسطة"], (100, 130, 250, 190, 110, 100, 100, 280, 110)); v.addWidget(self.t, 1)
        v.addLayout(cw.view_tools(self, self.t, "تحويلات المخازن", self.q.clear)); self.reload()

    def refresh(self): self.reload()

    def new(self):
        if new_transfer(self, self.user): self.reload()

    def reqs(self):
        if not tr.log(): theme.info(self, "مفيش طلبات تحويل"); return
        RequestsDialog(self.user, False, self).exec(); self.reload()

    def reload(self, *_):
        q = self.q.text().strip()
        with db.session() as s:
            sel = select(StockMove, Item, Warehouse.name).join(Item, Item.id == StockMove.item_id).join(Warehouse, Warehouse.id == StockMove.warehouse_id).where(StockMove.kind.in_(["تحويل صادر", "تحويل وارد"]))
            d1, d2 = self.dr.range()
            if d1: sel = sel.where(StockMove.date >= d1, StockMove.date <= d2)
            if q: sel = sel.where(db.hit(q, Item.code) | db.hit(q, Item.name) | db.hit(q, Warehouse.name) | db.hit(q, StockMove.notes))
            rows = [dict(id=m.id, date=m.date, code=i.code, name=i.name, w=w, k=m.kind, q=abs(m.qty or 0), b=abs(m.boxes or 0), nt=m.notes, u=m.created_by) for m, i, w in s.execute(sel.order_by(StockMove.id.desc()).limit(2000))]
        cw.fill(self.t, rows, [("date", "d"), ("code", "b"), ("name", "r"), ("w", ""), ("k", ""), ("q", "n"), ("b", "n"), ("nt", "r"), ("u", "")])
        n = sum(r["status"] == tr.WAIT for r in tr.log()); self.b_req.setText(f"📋 طلبات التحويل ({n})" if n else "📋 طلبات التحويل")
