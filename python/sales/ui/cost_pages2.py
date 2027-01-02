# -*- coding: utf-8 -*-
"""بنود التكاليف الصناعية الباقية — كلها طبقة فوق المخزن والإنتاج:
بيان المنصرف · سجل التوريدات · مجمّع تكاليف الأقسام · بطاقات التصاميم والأحبار (Gr/Mq) ·
حصر الإنتاج التام بالفرز · مطابقة CPS · كارتة تكلفة المتر للمنتج · الخلطات · رقابة التكاليف."""
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QLabel, QLineEdit, QDoubleSpinBox, QComboBox,
                               QDialog, QFormLayout, QDateEdit, QFileDialog, QGridLayout)
from . import cycle_widgets as cw, theme, table_tools as tt
from .. import costing as cst, services as sv

BLUE = "#2563EB"


def _can(user): return sv.can(user, "cost_edit")


def _per(p):
    """فترة الشاشة تحت عنوان المطبوع."""
    if not hasattr(p, "dr"): return ""
    a, b = p.dr.range(); return f"من {a:%d/%m/%Y} إلى {b:%d/%m/%Y}" if a and b else "كل التواريخ"


# ============================================================ بيان تكلفة المنصرف
class CostIssuesPage(QWidget):
    SECTION = "قطع غيار"; TITLE = "بيان تكلفة منصرف قطع الغيار"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "تكلفة المنصرف للإنتاج والأقسام بالمتوسط المرجح لحظة الصرف",
                              [theme.btn("↻ تحديث", "", self.reload)], "#B91C1C"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(30, on_change=self.reload); b.addWidget(self.dr); self.q = cw.search_box("بحث برقم الإذن / الكود / الاسم / القسم…", self.reload); b.addWidget(self.q, 1)
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "منصرف_" + self.SECTION))); b.addWidget(theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE, _per(self)))); v.addLayout(b)
        self.t = cw.table(["التاريخ", "رقم الإذن", "كود الصنف", "اسم الصنف", "القسم المنصرف له", "الكمية", "تكلفة الوحدة", "القيمة"],
                          (95, 110, 100, 240, 180, 100, 110, 120))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = [r for r in cst.issues_list(self.SECTION, d1, d2) if cst._fold(self.q.text()) in cst._fold(f"{r['permit']} {r['code']} {r['name']} {r['notes']}")]
        cw.fill(self.t, self.rows,
                [("date", "d"), ("permit", ""), ("code", "b"), ("name", "r"), ("dept", "r"), ("qty", "n"),
                 (lambda r: f"{r['unit_cost']:,.4f}", ""), ("value", "m")])
        tot = sum(r["value"] for r in self.rows)
        self.k.set([("عدد الحركات", f"{len(self.rows):,}", "#B91C1C"),
                    ("إجمالي تكلفة المنصرف", f"{tot:,.2f} ج.م", theme.GREEN),
                    ("إجمالي الكميات المنصرفة", f"{sum(r['qty'] for r in self.rows):,.0f}", BLUE)])


class CartonIssuesPage(CostIssuesPage): SECTION = "كرتون"; TITLE = "تسعير منصرف الكرتون والمهمات"
class OilIssuesPage(CostIssuesPage): SECTION = "زيوت"; TITLE = "منصرف الزيوت والمحروقات"


# ============================================================ سجل أذونات التوريدات (الوارد)
class CostReceiptsPage(QWidget):
    SECTION = "كرتون"; TITLE = "سجل أذونات وتوريدات المخزن"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "كل أذونات الوارد والتوريدات للمخزن مع قيمتها وحالة التسعير",
                              [theme.btn("↻ تحديث", "", self.reload)], theme.GREEN))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(60, on_change=self.reload); b.addWidget(self.dr); self.q = cw.search_box("بحث برقم الإذن / الكود / الاسم / المورد…", self.reload); b.addWidget(self.q, 1)
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "توريدات_" + self.SECTION))); b.addWidget(theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE, _per(self)))); v.addLayout(b)
        self.t = cw.table(["التاريخ", "رقم الإذن", "المورد", "كود الصنف", "اسم الصنف", "الكمية", "سعر الوحدة", "القيمة", "الحالة"],
                          (95, 110, 180, 100, 230, 95, 100, 110, 100))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = [r for r in cst.receipts_log(self.SECTION, d1, d2) if cst._fold(self.q.text()) in cst._fold(f"{r['permit']} {r['code']} {r['name']} {r['supplier']}")]
        cw.fill(self.t, self.rows,
                [("date", "d"), ("permit", ""), ("supplier", "r"), ("code", "b"), ("name", "r"), ("qty", "n"),
                 (lambda r: f"{r['unit_cost']:,.4f}" if r['priced'] else "—", ""),
                 (lambda r: f"{r['value']:,.2f}" if r['priced'] else "", ""),
                 (lambda r: "مسعّر" if r['priced'] else "بانتظار التسعير", "s")])
        priced = sum(1 for r in self.rows if r["priced"])
        self.k.set([("عدد الأذونات", f"{len(self.rows):,}", theme.GREEN),
                    ("مسعّرة", f"{priced:,}", BLUE),
                    ("بانتظار التسعير", f"{len(self.rows) - priced:,}", "#B45309")])


class SpareReceiptsPage(CostReceiptsPage): SECTION = "قطع غيار"; TITLE = "سجل توريدات قطع الغيار"
class OilReceiptsPage(CostReceiptsPage): SECTION = "زيوت"; TITLE = "سجل أذون الإضافة والصرف (زيوت)"


# ============================================================ مجمّع تكاليف الأقسام
class DeptCostPoolPage(QWidget):
    SECTION = "زيوت"; TITLE = "مجمّع تكاليف الأقسام"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "إجمالي تكلفة المنصرف مجمّعة حسب القسم المنصرف له — لتوزيع التكاليف على الأقسام",
                              [theme.btn("↻ تحديث", "", self.reload)], "#0F766E"))
        self.k = cw.Kpis(2); v.addWidget(self.k)
        b = QHBoxLayout(); b.addWidget(QLabel("القسم المصدر:"))
        self.sec = QComboBox(); [self.sec.addItem(s, s) for s in cst.SECTIONS]; self.sec.setCurrentText(self.SECTION)
        self.sec.currentIndexChanged.connect(self.reload); b.addWidget(self.sec)
        self.dr = cw.DateRange(30, on_change=self.reload); b.addWidget(self.dr); b.addStretch()
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "مجمع_الأقسام"))); b.addWidget(theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE, _per(self)))); v.addLayout(b)
        self.t = cw.table(["القسم / مركز التكلفة", "عدد الحركات", "إجمالي الكميات", "إجمالي القيمة", "النسبة %"], (300, 130, 150, 160, 110))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = cst.dept_costs(self.sec.currentData(), d1, d2)
        grand = sum(r["value"] for r in self.rows) or 1
        cw.fill(self.t, [dict(_i=i, **r) for i, r in enumerate(self.rows)],
                [("dept", "b"), ("count", "n"), ("qty", "n"), ("value", "m"),
                 (lambda r: f"{r['value']/grand*100:,.1f}%", "")], id_key="_i")
        self.k.set([("عدد الأقسام", f"{len(self.rows):,}", "#0F766E"),
                    ("إجمالي تكلفة المنصرف", f"{sum(r['value'] for r in self.rows):,.2f} ج.م", theme.GREEN)])


# ============================================================ بطاقات التصاميم والأحبار (Gr/Mq)
INK_COLORS = ["أزرق", "بيج", "أسود", "وردي", "أصفر", "برتقالي"]


class DesignDialog(QDialog):
    def __init__(self, user, design=None, parent=None):
        super().__init__(parent); self.user = user; self.design = design
        self.setWindowTitle("تعديل بطاقة تصميم" if design else "بطاقة تصميم جديدة")
        self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(520)
        v = QVBoxLayout(self); v.addWidget(theme.h2("بطاقة التصميم ومعدلات استهلاك الأحبار (Gr/Mq)"))
        f = QFormLayout()
        self.code = QLineEdit(); self.name = QLineEdit(); self.size = QLineEdit(); self.size.setPlaceholderText("60×60")
        self.machine = QComboBox(); self.machine.setEditable(True); self.machine.addItems(["V3", "V2", "V1"])
        self.tot = QLabel(""); self.tot.setStyleSheet("font-weight:bold;color:#0F766E")
        f.addRow("كود التصميم", self.code); f.addRow("اسم التصميم", self.name); f.addRow("المقاس", self.size); f.addRow("المصنع/الماكينة", self.machine)
        self.price = QDoubleSpinBox(); self.price.setRange(0, 1e6); self.price.setDecimals(2); self.price.setValue(1000)
        f.addRow("سعر كيلو الحبر (ج.م)", self.price)
        v.addLayout(f)
        v.addWidget(theme.hint("معدل كل لون بالجرام/المتر (Gr/Mq) — تكلفة الأحبار للمتر = مجموع المعدلات × سعر الكيلو ÷ 1000"))
        g = QGridLayout(); self.colors = {}
        for i, c in enumerate(INK_COLORS):
            g.addWidget(QLabel(c), i // 3, (i % 3) * 2)
            sp = QDoubleSpinBox(); sp.setRange(0, 100); sp.setDecimals(3); sp.setMinimumWidth(90)
            g.addWidget(sp, i // 3, (i % 3) * 2 + 1); self.colors[c] = sp; sp.valueChanged.connect(self._calc)
        v.addLayout(g); v.addWidget(self.tot); self.price.valueChanged.connect(self._calc)
        if design:
            self.price.setValue(design.get("ink_price") or 0)            # كان بيرجع 1000 فالحفظ بيغيّر التكلفة لوحده
            self.code.setText(design["code"]); self.name.setText(design["name"]); self.size.setText(design["size"])
            self.machine.setCurrentText(design["machine"])
            for c, val in design.get("colors", {}).items():
                if c in self.colors: self.colors[c].setValue(float(val or 0))
        self._calc()
        bb = QHBoxLayout(); bb.addStretch(); bb.addWidget(theme.btn("💾 حفظ", "primary", self._save))
        bb.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(bb)

    def _calc(self, *_):
        t = sum(x.value() for x in self.colors.values()); self.tot.setText(f"الإجمالي {t:,.3f} جم/م² — تكلفة الأحبار للمتر {t * self.price.value() / 1000:,.4f} ج.م")

    def _save(self):
        cols = {c: sp.value() for c, sp in self.colors.items() if sp.value() > 0}
        try:
            cst.save_design(self.code.text(), self.name.text(), self.size.text(), self.machine.currentText(),
                            cols, self.price.value(), rid=self.design["id"] if self.design else None, user_name=self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        self.accept()


class DesignCardsPage(QWidget):
    TITLE = "بطاقات التصاميم والمعايرة (Gr/Mq)"

    def __init__(self, user):
        super().__init__(); self.user = user; self.can = _can(user); v = cw.page_layout(self)
        head = [theme.btn("↻ تحديث", "", self.reload)]
        if self.can: head = [theme.btn("➕ بطاقة تصميم", "primary", self._add)] + head
        v.addWidget(cw.banner(self.TITLE, "معدلات استهلاك أحبار الطباعة الديجيتال لكل تصميم وتكلفتها للمتر", head, BLUE))
        self.k = cw.Kpis(2); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("بحث بكود/اسم التصميم…", self.reload); b.addWidget(self.q, 1)
        if self.can: b.addWidget(theme.btn("✏️ تعديل المحدّد", "primary", self._edit))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "بطاقات_التصاميم"))); b.addWidget(theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE, _per(self)))); v.addLayout(b)
        self.t = cw.table(["كود التصميم", "الاسم", "المقاس", "الماكينة", "معدلات الألوان (Gr/Mq)", "إجمالي Gr/Mq", "تكلفة الأحبار/م²"],
                          (120, 180, 80, 90, 320, 120, 140), multi=True)
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        self.rows = cst.design_cards(self.q.text())
        cw.fill(self.t, self.rows, [("code", "b"), ("name", "r"), ("size", ""), ("machine", "s"), ("colors_txt", "r"),
                                    (lambda r: f"{r['total_grmq']:,.3f}", ""), (lambda r: f"{r['ink_cost_m2']:,.4f} ج", "b")])
        self.k.set([("عدد التصاميم", f"{len(self.rows):,}", BLUE),
                    ("متوسط تكلفة الأحبار/م²", f"{(sum(r['ink_cost_m2'] for r in self.rows)/len(self.rows)) if self.rows else 0:,.4f} ج.م", theme.GREEN)])

    def _add(self):
        if DesignDialog(self.user, None, self).exec(): self.reload()

    def _edit(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر تصميم من القائمة."); return
        if DesignDialog(self.user, r, self).exec(): self.reload()


# ============================================================ حصر الإنتاج التام بالفرز
class ProductionDialog(QDialog):
    def __init__(self, user, parent=None):
        super().__init__(parent); self.user = user; self.setWindowTitle("تسجيل حصر إنتاج")
        self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(460)
        v = QVBoxLayout(self); v.addWidget(theme.h2("حصر إنتاج تام (الرقابة الفنية) بالفرز"))
        f = QFormLayout()
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); f.addRow("التاريخ", self.date)
        self.line = QLineEdit(); self.line.setPlaceholderText("خط 1 / 2 / 3"); f.addRow("خط الإنتاج", self.line)
        self.design = QLineEdit(); f.addRow("التصميم", self.design)
        self.size = QLineEdit(); self.size.setPlaceholderText("60×60"); f.addRow("المقاس", self.size)
        self.sorts = {}
        for s in cst.SORTS:
            sp = QDoubleSpinBox(); sp.setRange(0, 1e7); sp.setDecimals(2); self.sorts[s] = sp; f.addRow(f"فرز {s} (م²)", sp)
        v.addLayout(f)
        bb = QHBoxLayout(); bb.addStretch(); bb.addWidget(theme.btn("💾 حفظ", "primary", self._save))
        bb.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(bb)

    def _save(self):
        try:
            cst.add_production(self.date.date().toPython(), self.line.text(), self.design.text(), self.size.text(),
                               self.sorts["أول"].value(), self.sorts["ثاني"].value(),
                               self.sorts["تجاري"].value(), self.sorts["رابع"].value(), user_name=self.user.username)
        except Exception as e: theme.warn(self, str(e)); return
        self.accept()


class ProductionCensusPage(QWidget):
    TITLE = "حصر الإنتاج التام (الرقابة الفنية)"

    def __init__(self, user):
        super().__init__(); self.user = user; self.can = _can(user); v = cw.page_layout(self)
        head = [theme.btn("↻ تحديث", "", self.reload)]
        if self.can:
            head = [theme.btn("➕ تسجيل حصر", "primary", self._add),
                    theme.btn("⬆ استيراد شيت الإنتاج", "excel", self._import),
                    theme.btn("📄 نموذج", "", self._template)] + head
        v.addWidget(cw.banner(self.TITLE, "حصر الإنتاج التام بالفرز (أول/ثاني/تجاري/رابع) لكل خط وتصميم", head, "#7C3AED"))
        self.k = cw.Kpis(5); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(30, on_change=self.reload); b.addWidget(self.dr); self.q = cw.search_box("بحث بالتصميم / الخط / المقاس…", self.reload); b.addWidget(self.q, 1)
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "حصر_الإنتاج"))); b.addWidget(theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE, _per(self)))); v.addLayout(b)
        self.t = cw.table(["التاريخ", "الخط", "التصميم", "المقاس", "فرز أول", "فرز ثاني", "تجاري", "رابع/كسر", "الإجمالي م²"],
                          (95, 80, 150, 80, 110, 110, 100, 100, 120))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = cst.production_census(d1, d2, q=self.q.text())
        cw.fill(self.t, self.rows,            # الرقم الحقيقي مش ترتيب الصف: التعديل والمسح كانوا ممكن يروحوا لسطر تاني
                [("date", "d"), ("line", "s"), ("design", "b"), ("size", ""), ("first", "n"), ("second", "n"),
                 ("commercial", "n"), ("fourth", "n"), ("total", "n")])
        t = cst.production_totals(self.rows)
        self.k.set([("إجمالي الإنتاج", f"{t['total']:,.0f} م²", "#7C3AED"),
                    ("فرز أول", f"{t['first']:,.0f}", theme.GREEN), ("فرز ثاني", f"{t['second']:,.0f}", BLUE),
                    ("تجاري+رابع", f"{t['commercial']+t['fourth']:,.0f}", theme.AMBER),
                    ("نسبة الأول %", f"{t['first_pct']:,.1f}%", "#0F766E")])

    def _add(self):
        if ProductionDialog(self.user, self).exec(): self.reload()

    def _template(self):
        path, _ = QFileDialog.getSaveFileName(self, "نموذج شيت الإنتاج", "نموذج_حصر_الإنتاج.xlsx", "Excel (*.xlsx)")
        if not path: return
        if not path.lower().endswith(".xlsx"): path += ".xlsx"
        cst.production_template(path); theme.info(self, "اتحفظ النموذج ✓", "تم")

    def _import(self):
        path, _ = QFileDialog.getOpenFileName(self, "شيت الإنتاج", "", "Excel (*.xlsx *.xlsm)")
        if not path: return
        inf = {}
        try: n = cst.import_production(path, self.user.username, inf)
        except ValueError as e: theme.warn(self, str(e)); return
        except Exception as e: theme.warn(self, f"الملف مش مقروء: {e}"); return
        theme.info(self, f"اتسجّل {n} سطر إنتاج ✓" + (f"\n{inf['skipped']} سطر متسجّلين قبل كده بالظبط واتسابوا." if inf["skipped"] else ""), "تم"); self.reload()


# ============================================================ مطابقة إضافات المخزن (CPS)
class CpsReconcilePage(QWidget):
    TITLE = "مطابقة إضافات المخزن (CPS)"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "مطابقة حصر المصنع (الإنتاج التام بالفرز) مع أذونات إضافة مخزن الإنتاج التام",
                              [theme.btn("↻ تحديث", "", self.reload)], "#B45309"))
        self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(30, on_change=self.reload); b.addWidget(self.dr); b.addStretch(); v.addLayout(b)
        self.msg = QLabel(""); self.msg.setAlignment(Qt.AlignCenter); self.msg.setStyleSheet("font-size:14pt; font-weight:bold; padding:30px")
        v.addWidget(self.msg); v.addStretch(); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        r = cst.cps_reconcile(d1, d2)
        self.k.set([("حصر المصنع (م²)", f"{r['census_total']:,.0f}", "#7C3AED"),
                    ("إضافات المخزن (م²)", f"{r['warehouse_added']:,.0f}", BLUE),
                    ("الفرق", f"{r['diff']:,.0f}", theme.RED if abs(r['diff']) >= 0.5 else theme.GREEN),
                    ("الموقف", "مطابق ✓" if r['matched'] else "فرق ⚠", theme.GREEN if r['matched'] else theme.RED)])
        if r["matched"]:
            self.msg.setText("✅ مطابقة تامة — حصر المصنع = إضافات مخزن الإنتاج التام"); self.msg.setStyleSheet("font-size:15pt;font-weight:bold;color:#059669;padding:30px")
        else:
            self.msg.setText(f"⚠ يوجد فرق {r['diff']:,.0f} م² بين حصر المصنع وإضافات المخزن — محتاج مراجعة")
            self.msg.setStyleSheet("font-size:15pt;font-weight:bold;color:#DC2626;padding:30px")


# ============================================================ كارتة تكلفة المتر المربع للمنتج
class ProductMeterCostPage(QWidget):
    TITLE = "كارتة تكلفة المتر المربع"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "تكلفة المتر للمنتج التام = تكلفة الأحبار (بطاقة التصميم) + تكلفة التعبئة (BOM المقاس)",
                              [], "#0F766E"))
        f = QFormLayout()
        self.design = QComboBox(); self.design.setEditable(True); self.design.currentTextChanged.connect(self._calc)
        f.addRow("التصميم", self.design)
        self.size = QLineEdit(); self.size.setPlaceholderText("60×60 (أو يتاخد من التصميم)"); self.size.textChanged.connect(self._calc)
        f.addRow("المقاس", self.size)
        v.addLayout(f)
        self.res = QLabel("—"); self.res.setStyleSheet("font-size:13pt; font-weight:bold; color:#0F766E; padding:14px; line-height:1.9")
        v.addWidget(self.res); v.addStretch()
        self._fill(); self.refresh = self.reload

    def _fill(self):
        self.design.clear(); self.design.addItem("")
        for d in cst.design_cards(): self.design.addItem(d["code"])

    def reload(self, *_): self._fill(); self._calc()

    def _calc(self, *_):
        c = cst.product_meter_cost(self.design.currentText().strip(), self.size.text().strip())
        if not c["design"] and not c["size"]:
            self.res.setText("اختر تصميم أو اكتب مقاس عشان تحسب تكلفة المتر."); return
        self.res.setText(
            f"التصميم: {c['design'] or '—'}   ·   المقاس: {c['size'] or '—'}\n\n" +
            (f"تكلفة الأحبار للمتر: {c['ink']:,.4f} ج.م/م²\n" if c["has_ink"] else "⚠ تكلفة الأحبار: مفيش بطاقة تصميم بالكود ده\n")
            + (f"تكلفة التعبئة للمتر: {c['packaging']:,.4f} ج.م/م²\n" if c["has_bom"] else "⚠ تكلفة التعبئة: المقاس ده مالوش معيار تعبئة (BOM) — سجّله من «حاسبة تكلفة المتر المربع»\n") +
            f"━━━━━━━━━━━━━━━━━━\n"
            f"إجمالي تكلفة المتر (أحبار + تعبئة): {c['total']:,.4f} ج.م/م²")


# ============================================================ الخلطات المعيارية (Recipes)
class RecipeDialog(QDialog):
    def __init__(self, user, parent=None, recipe=None):
        super().__init__(parent); self.user = user; self.recipe = recipe; self.setWindowTitle("تعديل خلطة" if recipe else "خلطة معيارية")
        self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(560)
        v = QVBoxLayout(self); v.addWidget(theme.h2("خلطة معيارية ومكوّناتها بالنسب"))
        f = QFormLayout()
        self.code = QLineEdit(); self.code.setPlaceholderText("REC-BODY-STD"); self.name = QLineEdit()
        self.kind = QComboBox(); self.kind.addItems(["جسم", "بطانة", "جليز", "حبر", "أخرى"])
        f.addRow("كود الخلطة", self.code); f.addRow("اسم الخلطة", self.name); f.addRow("النوع", self.kind)
        v.addLayout(f)
        v.addWidget(theme.hint("المكوّنات: اسم الخامة + نسبتها % + سعر الوحدة. تكلفة الخلطة = مجموع (النسبة × السعر)."))
        self.rows_in = []
        g = QGridLayout()
        g.addWidget(QLabel("الخامة"), 0, 0); g.addWidget(QLabel("النسبة %"), 0, 1); g.addWidget(QLabel("سعر الوحدة"), 0, 2)
        comp = (recipe or {}).get("components") or []
        for i in range(max(6, len(comp))):
            nm = QLineEdit(); pc = QDoubleSpinBox(); pc.setRange(0, 100); pc.setDecimals(2)
            pr = QDoubleSpinBox(); pr.setRange(0, 1e6); pr.setDecimals(2)
            g.addWidget(nm, i + 1, 0); g.addWidget(pc, i + 1, 1); g.addWidget(pr, i + 1, 2)
            if i < len(comp): nm.setText(comp[i].get("name", "")); pc.setValue(float(comp[i].get("pct") or 0)); pr.setValue(float(comp[i].get("price") or 0))
            self.rows_in.append((nm, pc, pr))
        if recipe: self.code.setText(recipe["code"]); self.name.setText(recipe["name"] or ""); self.kind.setCurrentText(recipe["kind"] or "جسم")
        v.addLayout(g)
        bb = QHBoxLayout(); bb.addStretch(); bb.addWidget(theme.btn("💾 حفظ", "primary", self._save))
        bb.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(bb)

    def _save(self):
        comp = [dict(name=nm.text().strip(), pct=pc.value(), price=pr.value())
                for nm, pc, pr in self.rows_in if nm.text().strip() and pc.value() > 0]
        try: cst.save_recipe(self.code.text(), self.name.text(), self.kind.currentText(), comp, rid=self.recipe["id"] if self.recipe else None, user_name=self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        self.accept()


class RecipesPage(QWidget):
    TITLE = "بطاقات الخلطات والمعايير"

    def __init__(self, user):
        super().__init__(); self.user = user; self.can = _can(user); v = cw.page_layout(self)
        head = [theme.btn("↻ تحديث", "", self.reload)]
        if self.can: head = [theme.btn("➕ خلطة جديدة", "primary", self._add), theme.btn("✏️ تعديل المكوّنات", "", self._edit)] + head
        head += [theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "الخلطات")), theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE))]
        v.addWidget(cw.banner(self.TITLE, "الخلطات المعيارية (جسم/بطانة/جليز/حبر) ومكوّناتها وتكلفتها للوحدة", head, BLUE))
        self.k = cw.Kpis(1); v.addWidget(self.k)
        self.t = cw.table(["كود الخلطة", "الاسم", "النوع", "المكوّنات (الخامة ونسبتها)", "تكلفة الوحدة"], (140, 180, 90, 420, 130))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        self.rows = cst.recipes_list()
        cw.fill(self.t, self.rows, [("code", "b"), ("name", "r"), ("kind", "s"), ("comp_txt", "r"), ("cost_per_unit", "m")])
        self.k.set([("عدد الخلطات", f"{len(self.rows):,}", BLUE)])

    def _add(self):
        if RecipeDialog(self.user, self).exec(): self.reload()

    def _edit(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر خلطة من القائمة."); return
        if RecipeDialog(self.user, self, r).exec(): self.reload()


# ============================================================ رقابة وتدقيق التكاليف (نظرة شاملة)
class CostAuditPage(QWidget):
    TITLE = "سجل رقابة وتدقيق التكاليف"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE, "نظرة رقابية على كل مخازن التكاليف: الأصناف المسعّرة وغير المسعّرة وقيمة المخزون",
                              [theme.btn("🖨 طباعة", "", lambda: tt.print_view(self, self.t, self.TITLE)), theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "رقابة_التكاليف")), theme.btn("↻ تحديث", "", self.reload)], theme.AMBER))
        self.k = cw.Kpis(2); v.addWidget(self.k)
        self.t = cw.table(["قسم التكاليف", "عدد الأصناف", "قيمة المخزون بالمتوسط", "أذونات بانتظار التسعير", "الموقف"],
                          (200, 130, 180, 180, 130))
        v.addWidget(self.t, 1); v.addStretch(); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        rows = []
        for sec in cst.SECTIONS:
            st = cst.item_stats(sec)
            rows.append(dict(section=sec, count=st["count"], value=st["value"], unpriced=st["unpriced"],
                             state="يحتاج تسعير" if st["unpriced"] else "مكتمل"))
        self.rows = rows
        cw.fill(self.t, [dict(_i=i, **r) for i, r in enumerate(rows)],
                [("section", "b"), ("count", "n"), ("value", "m"), ("unpriced", "n"),
                 (lambda r: r["state"], "s")], id_key="_i")
        self.k.set([("إجمالي قيمة مخزون التكاليف", f"{sum(r['value'] for r in rows):,.2f} ج.م", theme.GREEN),
                    ("إجمالي أذونات بانتظار التسعير", f"{sum(r['unpriced'] for r in rows):,}", "#B45309")])
