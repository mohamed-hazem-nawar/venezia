# -*- coding: utf-8 -*-
"""قسم التكاليف الصناعية — طبقة تقييم وتسعير فوق المخازن (مش مخزن منفصل).
الأصناف وأرصدتها بتيجي من المخزن المناظر مباشرة؛ قسم التكاليف بيحط الأسعار (التسعير والمتوسط المرجح).
دليل الأصناف + كارتة الصنف + تسعير الأذونات (Costing Bridge) + حاسبة تكلفة المتر (BOM)."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QLabel, QLineEdit, QDoubleSpinBox,
                               QDialog, QFormLayout, QFileDialog)
from . import cycle_widgets as cw, theme, table_tools as tt
from .. import costing as cst, services as sv

COLOR = "#2563EB"


class CostSoonPage(QWidget):
    """شاشة مؤقتة لبنود التكاليف اللي لسه هتتبني."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("قسم التكاليف", "البند ده لسه هيتبني — الأصناف بتيجي من المخازن، والتكاليف بتحط الأسعار", [], COLOR))
        lbl = QLabel("🚧 قيد الإنشاء\n\nجاهز: دليل الأصناف (من المخزن) + كارتة الصنف + تسعير الأذونات + حاسبة المتر.\nالبند ده جاي في المرحلة الجاية.")
        lbl.setAlignment(Qt.AlignCenter); lbl.setStyleSheet("font-size:16px; color:#475569; padding:45px; line-height:1.9")
        v.addWidget(lbl, 1)

    def refresh(self): pass


# ============================================================ تعديل بيانات الصنف (قسم التكاليف)
class CostItemDialog(QDialog):
    """تعديل بيانات صنف من المخزن (الكود/الاسم/المجموعة). الرصيد والسعر من حركات المخزن."""
    def __init__(self, user, item, parent=None):
        super().__init__(parent); self.user = user; self.item = item
        self.setWindowTitle("تعديل بيانات الصنف"); self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(490)
        v = QVBoxLayout(self); v.addWidget(theme.h2(f"تعديل الصنف — {item['code']}"))
        v.addWidget(theme.hint("الرصيد والسعر بيتحسبوا من حركات المخزن — هنا بتعدّل بيانات الصنف نفسه (المشتركة مع المخزن)."))
        f = QFormLayout()
        self.code = QLineEdit(item["code"]); f.addRow("كود الصنف", self.code)
        self.name = QLineEdit(item["name"]); f.addRow("اسم الصنف ومواصفاته", self.name)
        self.grp = QLineEdit(item.get("grp", "")); f.addRow("المجموعة", self.grp)
        v.addLayout(f)
        bb = QHBoxLayout(); bb.addStretch(); bb.addWidget(theme.btn("💾 حفظ التعديل", "primary", self._save))
        bb.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(bb)

    def _save(self):
        try: cst.update_item(self.item["id"], code=self.code.text(), name=self.name.text(), grp=self.grp.text())
        except ValueError as e: theme.warn(self, str(e)); return
        self.accept()


# ============================================================ كارتة الصنف المالية (من المخزن)
class CostItemCardDialog(QDialog):
    def __init__(self, item_id, section, parent=None):
        super().__init__(parent); self.setLayoutDirection(Qt.RightToLeft); self.resize(980, 600)
        head, rows = cst.item_card(item_id, section)
        self.setWindowTitle(f"كارتة الصنف — {head.get('name', '')}")
        v = QVBoxLayout(self); v.addWidget(theme.h2(f"كارتة الصنف المالية: {head.get('code','')} — {head.get('name','')}"))
        k = cw.Kpis(3); v.addWidget(k)
        k.set([("الرصيد الحالي", f"{head.get('balance',0):,.2f} {head.get('unit','')}", COLOR),
               ("المتوسط المرجح", f"{head.get('avg',0):,.4f}", theme.GREEN),
               ("قيمة الرصيد", f"{head.get('value',0):,.2f} ج.م", "#0F766E")])
        t = cw.table(["التاريخ", "الحركة", "رقم الإذن", "المورد / الجهة", "الكمية", "سعر الوحدة", "القيمة", "الرصيد التراكمي", "المتوسط المرجح"],
                     (95, 90, 110, 200, 100, 100, 110, 120, 120))
        cw.fill(t, [dict(_i=i, **r) for i, r in enumerate(rows)],
                [("date", "d"), ("kind", "s"), ("permit", ""), ("party", "r"), ("qty", "n"),
                 (lambda r: f"{r['price']:,.4f}" if r['priced'] else "— غير مسعّر", ""),
                 (lambda r: f"{r['value']:,.2f}" if r['value'] else "", ""), ("bal", "n"), (lambda r: f"{r['avg']:,.4f}", "")],
                id_key="_i")
        v.addWidget(t, 1)
        bb = QHBoxLayout(); bb.addStretch()
        bb.addWidget(theme.btn("⬇ تصدير Excel", "excel", lambda: tt.export_view(self, t, f"كارتة {head.get('code','')}")))
        bb.addWidget(theme.btn("إغلاق", "primary", self.accept)); v.addLayout(bb)


# ============================================================ دليل أصناف التكاليف (من المخزن)
class CostItemsPage(QWidget):
    SECTION = "خامات"; TITLE = "دليل وتسعير الخامات"
    SUB = "أصناف المخزن المناظر بأرصدتها ومتوسطها المرجح وقيمتها — جاية من حركات المخزن مباشرة"

    def __init__(self, user):
        super().__init__(); self.user = user; self.can_edit = sv.can(user, "cost_edit"); v = cw.page_layout(self)
        head = []
        if self.can_edit:
            head += [theme.btn("⬆ استيراد أسعار Excel", "excel", self._import),
                     theme.btn("📄 نموذج أسعار", "", self._template)]
        head.append(theme.btn("↻ تحديث", "", self.reload))
        v.addWidget(cw.banner(self.TITLE, self.SUB, head, COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("بحث بالكود / الاسم…", self.reload); b.addWidget(self.q, 1)
        if self.can_edit: b.addWidget(theme.btn("✏️ تعديل الصنف المحدّد", "primary", self._edit_cur))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, f"تكاليف_{self.SECTION}"))); v.addLayout(b)
        self.t = cw.table(["كود الصنف", "اسم الصنف ومواصفاته", "المجموعة", "الوحدة", "الرصيد المخزني", "المتوسط المرجح", "قيمة الرصيد", "كارتة الصنف"],
                          (110, 300, 140, 100, 130, 130, 140, 110), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "دليل التكاليف", export=False)); v.addWidget(self.t, 1)
        if self.can_edit:
            v.addWidget(theme.hint("الأصناف دي جاية من المخزن مباشرة. «تعديل الصنف» يعدّل الكود/الاسم/المجموعة. الأسعار بتتحط من «تسعير الأذونات» أو «استيراد أسعار Excel»."))
        self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        self.rows = cst.items_valued(self.SECTION, self.q.text())
        cw.fill(self.t, self.rows, [("code", "b"), ("name", "r"), ("grp", ""), ("unit", ""),
                                    ("balance", "n"), (lambda r: f"{r['avg']:,.4f}", ""), ("value", "m")])
        cw.add_actions(self.t, self.rows, lambda r: [("view", lambda r=r: CostItemCardDialog(r["id"], self.SECTION, self).exec())])
        st = cst.item_stats(self.SECTION)
        self.k.set([("عدد الأصناف", f"{st['count']:,}", COLOR),
                    ("قيمة المخزون بالمتوسط", f"{st['value']:,.2f} ج.م", theme.GREEN),
                    ("أذونات بانتظار التسعير", f"{st['unpriced']:,}", "#B45309")])

    def _edit_cur(self):
        if not self.can_edit: return
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر صنف من القائمة (علّم عليه أو دابل-كليك)."); return
        if CostItemDialog(self.user, r, self).exec(): self.reload()

    def _import(self):
        path, _ = QFileDialog.getOpenFileName(self, "ملف أسعار Excel", "", "Excel (*.xlsx *.xlsm)")
        if not path: return
        try: items, moves = cst.import_prices(path, self.SECTION)
        except Exception as e: theme.warn(self, f"خطأ في الاستيراد: {e}"); return
        theme.info(self, f"تم تسعير {items} صنف ({moves} حركة وارد) ✓", "تم"); self.reload()

    def _template(self):
        path, _ = QFileDialog.getSaveFileName(self, "حفظ نموذج أسعار", f"نموذج_أسعار_{self.SECTION}.xlsx", "Excel (*.xlsx)")
        if not path: return
        if not path.lower().endswith(".xlsx"): path += ".xlsx"
        try: cst.prices_template(path, self.SECTION)
        except Exception as e: theme.warn(self, f"تعذّر: {e}"); return
        theme.info(self, "اتحفظ النموذج ✓ — فيه الأصناف وأسعارها الحالية. عدّل السعر وارجع استورده.", "تم")


class SparePartsItemsPage(CostItemsPage): SECTION = "قطع غيار"; TITLE = "دليل وأرصدة قطع الغيار"
class CartonItemsPage(CostItemsPage): SECTION = "كرتون"; TITLE = "دليل وأرصدة أصناف الكرتون"
class PackagingItemsPage(CostItemsPage): SECTION = "تعبئة"; TITLE = "دليل وأرصدة مهمات التعبئة"
class OilItemsPage(CostItemsPage): SECTION = "زيوت"; TITLE = "دليل وتقييم أصناف الزيوت"


# ============================================================ تسعير أذونات المخزن (Costing Bridge)
class CostPricingPage(QWidget):
    SECTION = "خامات"; TITLE = "تسعير أذونات الخامات"

    def __init__(self, user):
        super().__init__(); self.user = user; self.can_price = sv.can(user, "cost_edit"); v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE,
                              "قسم التكاليف هو اللي بيسعّر — حركات الوارد اللي داخلة المخزن من غير سعر، تحط لها سعر الوحدة فيتحدّث المتوسط المرجح",
                              [theme.btn("↻ تحديث", "", self.reload)], "#B45309"))
        self.k = cw.Kpis(2); v.addWidget(self.k)
        b = QHBoxLayout(); b.addWidget(QLabel("سعر الوحدة للإذن المحدّد:"))
        self.price = QDoubleSpinBox(); self.price.setRange(0, 1e9); self.price.setDecimals(4); self.price.setMinimumWidth(150); b.addWidget(self.price)
        if self.can_price: b.addWidget(theme.btn("💾 اعتماد وتسعير الإذن المحدّد", "primary", self._price))
        b.addStretch(); b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "أذونات غير مسعرة"))); v.addLayout(b)
        self.t = cw.table(["رقم الإذن", "التاريخ", "المورد / الجهة", "كود الصنف", "اسم الصنف", "الكمية", "الوحدة"],
                          (110, 95, 220, 110, 260, 100, 80), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "أذونات غير مسعّرة", export=False)); v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        self.rows = cst.unpriced_receipts(self.SECTION)
        cw.fill(self.t, [dict(id=r["move_id"], **r) for r in self.rows],
                [("permit_no", "b"), ("date", "d"), ("party", "r"), ("code", ""), ("name", "r"), ("qty", "n"), ("unit", "")],
                id_key="id")
        tot = sum(r["qty"] for r in self.rows)
        self.k.set([("أذونات بانتظار التسعير", f"{len(self.rows):,}", "#B45309"),
                    ("إجمالي الكميات غير المسعّرة", f"{tot:,.2f}", theme.PRIMARY)])

    def _price(self):
        if not self.can_price: theme.info(self, "التسعير لقسم التكاليف بس."); return
        mid = cw.current_id(self.t); r = next((x for x in self.rows if x["move_id"] == mid), None)
        if not r: theme.info(self, "اختر إذن من القائمة."); return
        if self.price.value() <= 0: theme.warn(self, "اكتب سعر الوحدة."); return
        try: cst.price_receipt(r["move_id"], self.price.value(), self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتسعّر إذن {r['permit_no']} — المتوسط المرجح اتحدّث ✓", "تم")
        self.price.setValue(0); self.reload()


class SparePricingPage(CostPricingPage): SECTION = "قطع غيار"; TITLE = "تسعير أذونات قطع الغيار"
class CartonPricingPage(CostPricingPage): SECTION = "كرتون"; TITLE = "تسعير أذونات الكرتون"
class PackagingPricingPage(CostPricingPage): SECTION = "تعبئة"; TITLE = "تسعير أذونات التعبئة"
class OilPricingPage(CostPricingPage): SECTION = "زيوت"; TITLE = "تسعير أذونات الزيوت"


# ============================================================ حاسبة تكلفة المتر المربع (BOM)
class MeterCostPage(QWidget):
    TITLE = "حاسبة تكلفة المتر المربع"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner(self.TITLE,
                              "تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة · الكرتون/م = (سعر الكرتونة×(1+هالك))÷أمتار الكرتونة",
                              [], "#0F766E"))
        f = QFormLayout()
        self.size = QLineEdit(); self.size.setPlaceholderText("60×60"); f.addRow("المقاس", self.size)
        self.citem = QLineEdit(); self.citem.setPlaceholderText("الكرتونة المخصصة (كود/اسم)"); f.addRow("الكرتونة", self.citem)
        self.cp = QDoubleSpinBox(); self.cp.setRange(0, 1e6); self.cp.setDecimals(4); self.cp.valueChanged.connect(self._calc); f.addRow("سعر الكرتونة", self.cp)
        self.cm = QDoubleSpinBox(); self.cm.setRange(0, 1e4); self.cm.setDecimals(4); self.cm.valueChanged.connect(self._calc); f.addRow("أمتار الكرتونة (م²)", self.cm)
        self.cpp = QDoubleSpinBox(); self.cpp.setRange(0, 1e4); self.cpp.setDecimals(2); self.cpp.valueChanged.connect(self._calc); f.addRow("كراتين / بالتة", self.cpp)
        self.pp = QDoubleSpinBox(); self.pp.setRange(0, 1e6); self.pp.setDecimals(4); self.pp.valueChanged.connect(self._calc); f.addRow("سعر البالتة الخشبية", self.pp)
        self.wp = QDoubleSpinBox(); self.wp.setRange(0, 100); self.wp.setDecimals(2); self.wp.setValue(2); self.wp.valueChanged.connect(self._calc); f.addRow("الهالك المعياري %", self.wp)
        v.addLayout(f)
        self.res = QLabel("—"); self.res.setStyleSheet("font-size:14pt; font-weight:bold; color:#0F766E; padding:10px")
        v.addWidget(self.res)
        bb = QHBoxLayout(); bb.addWidget(theme.btn("💾 حفظ المعيار (BOM)", "primary", self._save)); bb.addStretch(); v.addLayout(bb)
        self.t = cw.table(["المقاس", "الكرتونة", "سعر الكرتونة", "أمتار الكرتونة", "كراتين/بالتة", "سعر البالتة", "هالك %", "كرتون/م", "بالتة/م", "إجمالي تكلفة المتر"],
                          (80, 180, 110, 110, 100, 110, 70, 100, 100, 150))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def _calc(self, *_):
        c = cst.meter_cost_from_bom(self.cp.value(), self.cm.value(), self.cpp.value(), self.pp.value(), self.wp.value())
        self.res.setText(f"تكلفة الكرتون/م: {c['carton_per_m']:,.4f}   +   تكلفة البالتة/م: {c['pallet_per_m']:,.4f}   =   "
                         f"إجمالي تكلفة التعبئة للمتر: {c['total_per_m']:,.4f} ج.م/م²")

    def _save(self):
        if not self.size.text().strip(): theme.warn(self, "اكتب المقاس."); return
        try:
            cst.set_bom(self.size.text(), self.citem.text(), self.cp.value(), self.cm.value(),
                        self.cpp.value(), self.pp.value(), self.wp.value())
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتحفظ معيار المقاس {self.size.text()} ✓", "تم"); self.reload()

    def reload(self, *_):
        rows = cst.bom_list()
        cw.fill(self.t, [dict(_i=i, **r) for i, r in enumerate(rows)],
                [("size", "b"), ("carton_item", "r"), (lambda r: f"{r['carton_price']:,.4f}", ""),
                 (lambda r: f"{r['carton_meters']:,.4f}", ""), (lambda r: f"{r['cartons_per_pallet']:,.2f}", ""),
                 (lambda r: f"{r['pallet_price']:,.4f}", ""), (lambda r: f"{r['waste_pct']:,.1f}", ""),
                 (lambda r: f"{r['carton_per_m']:,.4f}", ""), (lambda r: f"{r['pallet_per_m']:,.4f}", ""),
                 (lambda r: f"{r['total_per_m']:,.4f} ج/م²", "b")], id_key="_i")
