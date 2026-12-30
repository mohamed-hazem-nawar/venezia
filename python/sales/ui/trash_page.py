# -*- coding: utf-8 -*-
"""شاشة «المحذوفات» — سلة واحدة لكل البرنامج: معاينة واسترجاع."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QWidget, QHBoxLayout, QVBoxLayout, QComboBox, QCheckBox, QDialog, QTextBrowser
from html import escape as E
from .. import services as sv, trash
from . import theme, cycle_widgets as cw, table_tools as tt

COLOR = "#475569"


class TrashPage(QWidget):
    TITLE = "المحذوفات"

    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self); can = sv.has_perm(user, "trash_restore")
        v.addWidget(cw.banner("المحذوفات", "أي حاجة اتمسحت أو اتلغت أو اتوقفت من أي قسم — مين وإمتى وليه — وترجع من هنا", [theme.btn("↻ تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("بحث بالاسم / الرقم / النوع / الموظف / السبب…", self.reload); b.addWidget(self.q, 1)
        self.sec = QComboBox(); self.sec.addItem("كل الأقسام", ""); [self.sec.addItem(x, x) for x in trash.sections()]; self.sec.currentIndexChanged.connect(self.reload); b.addWidget(self.sec)
        self.mode = QComboBox(); self.mode.addItem("مسح وإلغاء وإيقاف", ""); [self.mode.addItem(x, x) for x in trash.KINDS]; self.mode.currentIndexChanged.connect(self.reload); b.addWidget(self.mode)
        v.addLayout(b); self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload)
        b = QHBoxLayout(); b.addWidget(theme.btn("👁 معاينة", "", self.preview)); self.back = theme.btn("♻ استرجاع", "primary", self.restore); self.back.setEnabled(can)
        self.back.setToolTip("" if can else "محتاج صلاحية «المحذوفات: استرجاع»"); b.addWidget(self.back)
        self.done = QCheckBox("وريني اللي رجع"); self.done.toggled.connect(self.reload); b.addWidget(self.done); b.addStretch(); b.addWidget(self.dr); v.addLayout(b)
        self.t = cw.table(["النوع", "السجل", "القسم", "العملية", "السبب", "الموظف", "التاريخ والوقت", "ملاحظات"], (120, 330, 170, 80, 190, 110, 135, 250), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "المحذوفات")); v.addWidget(self.t, 1); self.t.doubleClicked.connect(self.preview); self.reload()

    def refresh(self): self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); done = self.done.isChecked()
        self.rows = trash.rows(self.sec.currentData(), self.mode.currentData(), self.q.text(), d1, d2, restored=done)
        for r in self.rows: r["info"] = f"رجع {r['back']}" if done else r["note"]
        cw.fill(self.t, self.rows, [("kind", "b"), ("title", "r"), ("section", ""), ("mode", ""), ("reason", "r"), ("user", ""), ("at_s", ""), ("info", "r")])
        s = trash.stats(); self.k.set([("في المحذوفات دلوقتي", s["total"], COLOR), ("اتمسح", s["مسح"], theme.RED), ("اتلغى / اتوقف", s["إلغاء"] + s["إيقاف"], "#D97706"), ("رجع قبل كده", s["back"], theme.GREEN)])

    def _pick(self):
        ids = cw.selected_ids(self.t)
        if not ids: theme.info(self, "اختار سجل من الجدول الأول.")
        return ids

    def preview(self, *_):
        ids = self._pick()
        if not ids: return
        title, fields, lines = trash.preview(ids[0]); cell = "<td style='padding:6px;border:1px solid #CBD5E1'>"
        h = "<table width='100%' style='border-collapse:collapse'>" + "".join(f"<tr>{cell}<b>{E(k)}</b></td>{cell}{E(str(x))}</td></tr>" for k, x in fields) + "</table>"
        if lines:
            heads = list(dict.fromkeys(k for l in lines for k, _ in l)); h += f"<h3>السطور ({len(lines)})</h3><table width='100%' style='border-collapse:collapse'><tr>" + "".join(f"{cell}<b>{E(x)}</b></td>" for x in heads) + "</tr>"
            h += "".join("<tr>" + "".join(f"{cell}{E(str(dict(l).get(x, '')))}</td>" for x in heads) + "</tr>" for l in lines) + "</table>"
        d = QDialog(self); d.setWindowTitle("معاينة"); d.setLayoutDirection(Qt.RightToLeft); d.resize(720, 520); v = QVBoxLayout(d); v.addWidget(theme.h2(title)); t = QTextBrowser(); t.setHtml(f"<div dir='rtl'>{h}</div>"); v.addWidget(t, 1); v.addWidget(theme.btn("إغلاق", "", d.accept)); d.exec()

    def restore(self):
        if not sv.has_perm(self.user, "trash_restore"): theme.info(self, "مالكش صلاحية الاسترجاع — كلّم المدير."); return
        if self.done.isChecked(): theme.info(self, "السجلات دي رجعت خلاص."); return
        ids = self._pick()
        if not ids: return
        name = next((r["title"] for r in self.rows if r["id"] == ids[0]), "")
        if not theme.ask(self, f"استرجاع «{name}»؟" if len(ids) == 1 else f"استرجاع {len(ids)} سجل؟"): return
        ok, bad = trash.restore_many(ids, self.user.username)
        self.reload(); theme.info(self, "\n".join(([ok[0]] if len(ok) == 1 else [f"رجع {len(ok)} سجل ✓"] if ok else []) + bad[:10]))
