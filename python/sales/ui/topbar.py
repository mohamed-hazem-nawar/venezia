"""الشريط العلوي: اليوم + التاريخ الميلادي والهجري + الساعة + باقي على رمضان + الصلاة الجاية + مواعيد الصلوات."""
import datetime as dt
from PySide6.QtCore import Qt, QTimer
from PySide6.QtWidgets import QFrame, QHBoxLayout, QVBoxLayout, QLabel, QWidget, QPushButton
from .. import islamic as isl
from . import theme

G_MONTHS = ["", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]


def _chip(icon, title, value, tint, color):
    f = QFrame(); f.setObjectName("tbchip")
    f.setStyleSheet(f"QFrame#tbchip{{background:{tint};border:1px solid {color}33;border-radius:12px}} QFrame#tbchip QLabel{{background:transparent}}")
    lay = QHBoxLayout(f); lay.setContentsMargins(10, 3, 10, 3); lay.setSpacing(7)
    ic = QLabel(icon); ic.setStyleSheet(f"font-size:12pt;color:{color}"); lay.addWidget(ic)
    col = QVBoxLayout(); col.setSpacing(0)
    t = QLabel(title); t.setStyleSheet("color:#6B7280;font-size:8pt")
    v = QLabel(value); v.setStyleSheet(f"color:{color};font-weight:bold;font-size:10pt")
    col.addWidget(t); col.addWidget(v); lay.addLayout(col)
    f._value = v
    return f


class TopBar(QFrame):
    def __init__(self):
        super().__init__(); self.setObjectName("topbar")
        self.setStyleSheet("QFrame#topbar{background:white;border-bottom:1px solid %s}" % theme.BORDER)
        self.setFixedHeight(92)
        outer = QVBoxLayout(self); outer.setContentsMargins(14, 6, 14, 6); outer.setSpacing(5)

        row = QHBoxLayout(); row.setSpacing(10)
        self.clock = _chip("🕐", "الساعة الآن", "--:--:--", "#FDF2F4", theme.PRIMARY)
        self.date = _chip("📅", "التاريخ", "—", "#EEF2FF", "#4338CA")
        self.hijri = _chip("🌙", "التقويم الهجري", "—", "#ECFDF5", "#047857")
        self.ram = _chip("🕌", "باقي على رمضان", "—", "#FFFBEB", "#B45309")
        self.nextp = _chip("🤲", "الصلاة الجاية", "—", "#FAF5FF", "#7C3AED")
        for c in (self.clock, self.date, self.hijri, self.ram, self.nextp):
            row.addWidget(c)
        row.addStretch()
        self.menu = QPushButton("☰"); self.menu.setToolTip("إخفاء / إظهار القايمة الجانبية"); self.menu.setCursor(Qt.PointingHandCursor); self.menu.setFixedSize(38, 34)
        self.menu.setStyleSheet(f"QPushButton{{background:#FDF2F4;color:{theme.PRIMARY};border:1px solid {theme.PRIMARY}33;border-radius:9px;font-size:14pt;padding:0}} QPushButton:hover{{background:#FCE7EC}}")
        row.insertWidget(0, self.menu)
        outer.addLayout(row)

        # صف مواعيد الصلوات الخمس
        self.prow = QWidget(); self.prow.setStyleSheet("background:transparent"); pr = QHBoxLayout(self.prow); pr.setContentsMargins(0, 0, 0, 0); pr.setSpacing(8)
        lbl = QLabel("مواعيد الصلاة:"); lbl.setStyleSheet("color:#6B7280;font-weight:bold;font-size:9pt;background:transparent"); pr.addWidget(lbl)
        self.pchips = []
        for ar, _ in isl.PRAYERS:
            c = QLabel(f"{ar} —"); c.setStyleSheet(f"background:#F8FAFC;border:1px solid {theme.BORDER};border-radius:9px;padding:3px 10px;color:#334155;font-weight:600;font-size:9pt")
            pr.addWidget(c); self.pchips.append(c)
        pr.addStretch()
        outer.addWidget(self.prow)

        self._day = None
        self.tick(); self.timer = QTimer(self); self.timer.timeout.connect(self.tick); self.timer.start(1000)
        # تبديل "باقي على رمضان" و"الصلاة الجاية" في نفس المكان كل 5 ثواني (زي الويب)
        self._rot = 0; self.ram.setVisible(True); self.nextp.setVisible(False)
        self.rot_timer = QTimer(self); self.rot_timer.timeout.connect(self._rotate); self.rot_timer.start(5000)

    def compact(self, on):
        """الشاشة الصغيرة: صف واحد بس (الصلاة الجاية بتفضل بتظهر بالتبادل)، والمساحة تروح للبيانات."""
        self.prow.setVisible(not on); self.setFixedHeight(50 if on else 92)

    def _rotate(self):
        self._rot ^= 1
        self.ram.setVisible(self._rot == 0)
        self.nextp.setVisible(self._rot == 1)

    def tick(self):
        now = dt.datetime.now()
        ap = "ص" if now.hour < 12 else "م"; h12 = now.hour % 12 or 12
        self.clock._value.setText(f"{h12}:{now.minute:02d}:{now.second:02d} {ap}")
        # الحاجات اللي بتتغير بالساعة/اليوم — نحدّثها لما اليوم يتغيّر بس
        if self._day != now.date():
            self._day = now.date()
            self.date._value.setText(f"{isl.AR_DAYS[now.weekday()]} {now.day} {G_MONTHS[now.month]} {now.year}")
            self.hijri._value.setText(isl.hijri_str(now.date()) or "غير متاح")
            dr = isl.days_to_ramadan(now.date())
            self.ram._value.setText("نحن في رمضان 🌙" if isl.in_ramadan(now.date()) else (f"{dr} يوم" if dr is not None else "—"))
            for chip, (ar, val) in zip(self.pchips, isl.today_prayers_ar(now.date())):
                chip.setText(f"{ar}  {val}")
        # الصلاة الجاية والوقت الباقي — كل ثانية
        try:
            name, when, rem = isl.next_prayer(now)
            total = int(rem.total_seconds()); hh = total // 3600; mm = (total % 3600) // 60; ss = total % 60
            self.nextp._value.setText(f"{name} بعد {hh:02d}:{mm:02d}:{ss:02d}")
        except Exception:
            pass
