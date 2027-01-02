"""شاشات الرقابة على المالية:
- AuditPage: الرقابة والتدقيق (سجل حركات الخزنة — عرض فقط).
- RoutingReviewPage: توجيهات صادر الصندوق (عرض التوجيه المحاسبي لكل سند)."""
import datetime as dt
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QWidget, QHBoxLayout, QComboBox, QDialog, QVBoxLayout, QLabel, QCheckBox
from .. import services as sv, finance as fin
from . import theme, cycle_widgets as cw, table_tools as tt

AUDIT_COLOR = "#7C3AED"
ROUTE_COLOR = "#B45309"


class AuditPage(QWidget):
    TITLE = "الرقابة والتدقيق"

    def __init__(self, user):
        super().__init__(); self.user = user
        v = cw.page_layout(self)
        v.addWidget(cw.banner("الرقابة والتدقيق",
                              "سجل كامل لكل حركات الخزنة — مين عمل إيه وإمتى ومن أي جهاز. عرض فقط، مفيش تعديل ولا مسح.",
                              [theme.btn("↻ تحديث", "", self.reload)], AUDIT_COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        self.q = cw.search_box("بحث برقم المستند / الموظف / التفاصيل…", self.reload); b.addWidget(self.q, 1)
        self.act = QComboBox(); self.act.setMinimumHeight(34); self.act.addItem("كل أنواع الحركات", "")
        for a in fin.audit_actions(): self.act.addItem(a, a)
        self.act.currentIndexChanged.connect(self.reload); b.addWidget(self.act)
        self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload); b.addWidget(self.dr)
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "الرقابة والتدقيق"))); v.addLayout(b)
        self.t = cw.table(["نوع الحركة", "رقم المستند", "الموظف المسؤول", "التفاصيل", "التاريخ والوقت", "الجهاز"],
                          (160, 120, 150, 320, 150, 120), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "الرقابة والتدقيق", export=False))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); self.rows = fin.audit_rows(d1, d2, self.act.currentData() or "", self.q.text())
        cw.fill(self.t, self.rows, [("action", "b"), ("target", ""), ("user", "r"), ("details", "r"),
                                    (lambda r: f"{r['at']:%d/%m/%Y %H:%M}" if r["at"] else "", ""), ("computer", "")])
        k = fin.audit_stats(d1, d2)
        self.k.set([("إجمالي الحركات", k["total"], AUDIT_COLOR), ("إنشاء سندات", k["create"], theme.GREEN), ("إلغاء/حذف", k["cancel"], theme.RED)])


class RoutingReviewPage(QWidget):
    TITLE = "توجيهات صادر الصندوق"

    def __init__(self, user):
        super().__init__(); self.user = user
        v = cw.page_layout(self)
        v.addWidget(cw.banner("توجيهات صادر الصندوق",
                              "التوجيه المحاسبي لكل سند صرف — الحساب الرئيسي والفرعي وبنود التوجيه. (التوجيه اختياري؛ السند اللي من غير توجيه بيبان «بانتظار التوجيه»)",
                              [theme.btn("↻ تحديث", "", self.reload)], ROUTE_COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        self.q = cw.search_box("بحث برقم السند / المستفيد…", self.reload); b.addWidget(self.q, 1)
        self.dr = cw.DateRange(0, all_dates=False, on_change=self.reload); b.addWidget(self.dr)
        b.addWidget(theme.btn("✏️ توجيه السند", "", self._view))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "توجيهات صادر الصندوق"))); v.addLayout(b)
        self.t = cw.table(["رقم السند", "التاريخ", "اسم المستفيد", "صافي السند", "التوجيه المحاسبي", "حالة التوجيه"],
                          (110, 95, 260, 130, 260, 130), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "توجيهات صادر الصندوق", export=False))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = [e for e in fin.expenses_list(d1, d2, self.q.text()) if e["status"] == "مسجل"]
        for r in self.rows:
            rt = fin.routing_for("expense", r["id"])
            r["_rt"] = rt
            if rt:
                first = rt[0]["main"] + (f" ← {rt[0]['sub']}" if rt[0]["sub"] else "")
                r["toj"] = first + (f"  (+{len(rt) - 1} بند)" if len(rt) > 1 else "")
                r["toj_state"] = "موجّه ✓" if all(x["main"] for x in rt) else "بانتظار التوجيه"          # سطر من غير حساب مش توجيه
            else:
                r["toj"] = "—"; r["toj_state"] = "بانتظار التوجيه"
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), (lambda r: r.get("notes") or r["category"], "r"),
                                    ("amount", "m"), ("toj", ""), ("toj_state", "s")])
        routed = sum(1 for r in self.rows if r["toj_state"] == "موجّه ✓"); pend = len(self.rows) - routed
        self.k.set([("إجمالي السندات", len(self.rows), ROUTE_COLOR), ("موجّهة", routed, theme.GREEN), ("بانتظار التوجيه", pend, theme.AMBER)])

    def _cur(self):
        rid = cw.current_id(self.t); return next((r for r in self.rows if r["id"] == rid), None)

    def _view(self):
        r = self._cur()
        if not r: theme.info(self, "اختر سند من القائمة."); return
        from .finance_pages import RoutingGrid
        can_edit = bool(getattr(self.user, "is_admin", False) or sv.has_perm(self.user, "expenses"))
        rt = fin.routing_for("expense", r["id"])
        d = QDialog(self); d.setWindowTitle(f"توجيه السند {r['number']}"); d.setLayoutDirection(Qt.RightToLeft); d.setMinimumWidth(700)
        lv = QVBoxLayout(d); lv.addWidget(theme.h2(f"التوجيه المحاسبي — سند {r['number']}"))
        lv.addWidget(QLabel(f"المستفيد: {r.get('notes') or r['category']}   |   صافي السند: {r['amount']:,.2f}"))
        lv.addWidget(theme.hint("اكتب الحساب الرئيسي والفرعي بإيدك أو اختار من القايمة — تقدر تضيف أكتر من سطر توجيه."
                                if can_edit else "عرض فقط — مفيش عندك صلاحية تعديل التوجيه."))
        grid = RoutingGrid(d); grid.set_lines(rt)
        if not rt and can_edit:
            grid.add_row("", "", float(r["amount"] or 0), 0.0)
        grid.setEnabled(can_edit); lv.addWidget(grid)
        h = QHBoxLayout(); h.addStretch()
        if can_edit:
            def _save():
                try:
                    fin.save_routing("expense", r["id"], grid.lines())
                except Exception as e:
                    theme.warn(d, f"تعذّر حفظ التوجيه: {e}"); return
                theme.info(d, f"اتحفظ توجيه السند {r['number']} ✓", "تم"); d.accept(); self.reload()
            h.addWidget(theme.btn("💾 حفظ التوجيه", "green", _save))
        h.addWidget(theme.btn("إغلاق", "", d.accept)); lv.addLayout(h)
        d.exec()


class ExpenseApprovalPage(QWidget):
    TITLE = "الموافقة على تصاريح الصرف"

    def __init__(self, user):
        super().__init__(); self.user = user
        self.can = sv.has_perm(user, "expense_approve") or user.is_admin
        v = cw.page_layout(self)
        v.addWidget(cw.banner("الموافقة على تصاريح الصرف",
                              "مراجعة واعتماد سندات الصرف قبل الصرف الفعلي — اعتماد المالية على السند",
                              [theme.btn("↻ تحديث", "", self.reload)], "#047857"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        self.q = cw.search_box("بحث برقم السند / المستفيد…", self.reload); b.addWidget(self.q, 1)
        self.dr = cw.DateRange(0, all_dates=False, on_change=self.reload); b.addWidget(self.dr)
        self.only_pending = QCheckBox("بانتظار الاعتماد فقط"); self.only_pending.toggled.connect(self.reload); b.addWidget(self.only_pending)
        v.addLayout(b)
        b2 = QHBoxLayout()
        if self.can:
            b2.addWidget(theme.btn("✅ اعتماد السند", "green", self.approve))
            b2.addWidget(theme.btn("↩ إلغاء الاعتماد", "", self.unapprove))
        b2.addStretch()
        b2.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "الموافقة على الصرف"))); v.addLayout(b2)
        self.t = cw.table(["رقم السند", "التاريخ", "اسم المستفيد", "صافي السند", "حالة الاعتماد", "اعتمده"],
                          (110, 95, 290, 130, 130, 140), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "الموافقة على تصاريح الصرف", export=False))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        allrows = [e for e in fin.expenses_list(d1, d2) if e["status"] == "مسجل"]
        rows = [e for e in fin.expenses_list(d1, d2, self.q.text()) if e["status"] == "مسجل"]
        if self.only_pending.isChecked(): rows = [r for r in rows if not r["approved"]]
        self.rows = rows
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), (lambda r: r.get("notes") or r["category"], "r"), ("amount", "m"),
                                    (lambda r: "معتمد ✓" if r["approved"] else "بانتظار الاعتماد", "s"), ("approved_by", "")])
        appr = sum(1 for r in allrows if r["approved"]); pend = len(allrows) - appr
        self.k.set([("بانتظار الاعتماد", pend, theme.AMBER), ("معتمد", appr, theme.GREEN), ("إجمالي السندات", len(allrows), "#047857")])

    def _cur(self):
        rid = cw.current_id(self.t); return next((r for r in self.rows if r["id"] == rid), None)

    def approve(self):
        r = self._cur()
        if not r: theme.info(self, "اختر سند من القائمة."); return
        if r["approved"]: theme.info(self, "السند معتمد بالفعل."); return
        w = fin.cash_short(r["amount"]) if r.get("method", "نقدي") == "نقدي" else ""
        if not theme.ask(self, f"اعتماد سند الصرف {r['number']} بصافي {r['amount']:,.2f}؟" + (f"\n\n{w}\nتكمّل؟" if w else "")): return
        try: fin.approve_expense(r["id"], self.user.username, True)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتعتمد السند {r['number']} ✓", "تم"); self.reload()

    def unapprove(self):
        r = self._cur()
        if not r or not r["approved"]: theme.info(self, "اختر سند معتمد."); return
        fin.approve_expense(r["id"], self.user.username, False); theme.info(self, "اتلغى الاعتماد.", "تم"); self.reload()
