"""نوافذ الجرس: تغييرات الأصناف، وتعديلات العملاء، وطلبات التحويل، وتعديلات الكميات."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QDialog, QHBoxLayout, QVBoxLayout

from .. import news
from . import cycle_widgets as cw, table_tools as tt, theme


class ChangesDialog(QDialog):
    def __init__(self, title, rows, cols, widths, hint="", seen=None, seen_text="✓ اطّلعت", parent=None):
        super().__init__(parent); self.seen = seen; self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle(title); self.resize(1120, 560); v = QVBoxLayout(self)
        self.t = cw.table([c[0] for c in cols], widths, multi=False); cw.fill(self.t, rows, [(c[1], c[2]) for c in cols]); v.addWidget(self.t, 1)
        if hint: v.addWidget(theme.hint(hint))
        h = QHBoxLayout(); h.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, title))); h.addStretch()
        h.addWidget(theme.btn("سيبها لبعدين" if seen else "إغلاق", "", self.reject))
        if seen: h.addWidget(theme.btn(seen_text, "primary", lambda: (seen(), self.accept())))
        v.addLayout(h)


AT = ("الوقت", lambda r: f"{r['at']:%d/%m/%Y %H:%M}", "")
TAIL = [("المستخدم", "user", ""), ("العملية", "action", ""), ("الخانة", "field", ""), ("كان", "old_value", "r"), ("بقى", "new_value", "r")]


def items(parent, u):
    l = news.item_news(u)
    if not l: theme.info(parent, "مفيش تغييرات جديدة"); return
    ChangesDialog(f"تغييرات الأصناف ({len({r['item_id'] for r in l})} صنف)", l, [AT, ("الكود", "code", "b"), ("الصنف", "name", "r"), ("من", lambda r: news.side_name(r["side"]), "")] + TAIL,
                  (135, 130, 200, 85, 105, 80, 115, 130, 130), "الأصناف دي صفوفها متلوّنة أصفر في دليل الأصناف لحد ما تدوس «اطّلعت».",
                  lambda: news.item_seen(u, l[0]["id"]), "✓ اطّلعت — شيل التلوين", parent).exec()


def customers(parent, u, only_news=True, cid=0):
    """الجديد للمدير، أو السجل كله / سجل عميل واحد."""
    l = news.cust_news(u) if only_news else news.cust_log(cid)
    if not l: theme.info(parent, "العميل ده مفيش تعديلات متسجلة عليه" if cid else "مفيش تعديلات متسجلة على العملاء"); return
    ti = f"تعديلات بيانات العملاء ({len({r['customer_id'] for r in l})} عميل)" if only_news else f"سجل تعديلات: {l[0]['name']}" if cid else "سجل تعديلات العملاء"
    ChangesDialog(ti, l, [AT, ("العميل", "name", "r")] + TAIL, (135, 230, 110, 80, 150, 165, 165), "", (lambda: news.cust_seen(u, l[0]["id"])) if only_news else None, parent=parent).exec()


def open_(parent, u, key):
    if key == "tr":
        from .transfer_ui import RequestsDialog
        RequestsDialog(u, True, parent).exec()
    elif key == "qty":
        from .qty_ui import QtyDialog
        QtyDialog(u, True, parent).exec()
    elif key == "cust": customers(parent, u)
    else: items(parent, u)
