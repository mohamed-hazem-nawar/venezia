"""حساب المبيعات — الطرف الدائن من قيد الفاتورة (ترحيل تلقائي لحظة ما الفاتورة تبقى نهائية).
مصطلحات محاسبية رسمية فقط."""
import datetime as dt
from PySide6.QtWidgets import QWidget, QHBoxLayout
from .. import services as sv, finance as fin
from . import theme, cycle_widgets as cw, table_tools as tt

COLOR = "#1D4ED8"


class SalesAccountPage(QWidget):
    TITLE = "حساب المبيعات"

    def __init__(self, user):
        super().__init__(); self.user = user
        v = cw.page_layout(self)
        v.addWidget(cw.banner("حساب المبيعات",
                              "كل فاتورة نهائية بتترحّل تلقائيًا لحساب المبيعات (الطرف الدائن من القيد) — صافي المبيعات دائن، وضريبة القيمة المضافة حساب منفصل",
                              [theme.btn("↻ تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("بحث برقم الفاتورة / العميل…", self.reload); b.addWidget(self.q, 1)
        self.dr = cw.DateRange(0, all_dates=False, on_change=self.reload); b.addWidget(self.dr)
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "حساب المبيعات"))); v.addLayout(b)
        self.t = cw.table(["رقم الفاتورة", "التاريخ", "العميل", "صافي المبيعات (دائن)", "ض.ق.م", "إجمالي الفاتورة", "نوع البيع"],
                          (110, 95, 260, 160, 110, 130, 90), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "حساب المبيعات", export=False))
        v.addWidget(self.t, 1); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); self.rows, k = fin.sales_account_ledger(d1, d2, self.q.text())
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), ("customer", "r"), ("before_tax", "m"),
                                    ("vat", "m"), ("credit", "m"), ("payment", "")])
        self.k.set([("صافي المبيعات (دائن)", f"{k['sales']:,.2f}", COLOR), ("ضريبة القيمة المضافة", f"{k['vat']:,.2f}", theme.AMBER),
                    ("إجمالي الفواتير", f"{k['credit']:,.2f}", "#0F172A"), ("عدد الفواتير", k["count"], theme.PRIMARY)])
