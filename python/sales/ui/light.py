# -*- coding: utf-8 -*-
"""ألوان فاتحة ثابتة للبرنامج كله — مهما كان وضع ويندوز (الداكن مابيأثرش على أي شاشة أو نافذة)."""
from PySide6.QtCore import QObject, QEvent, Qt
from PySide6.QtGui import QPalette, QColor
from PySide6.QtWidgets import QDialog, QMainWindow
from . import theme


def palette():
    pal = QPalette(); C = QColor; G = QPalette
    for role, c in ((G.Window, "#F8FAFC"), (G.WindowText, "#0F172A"), (G.Base, "#FFFFFF"), (G.AlternateBase, "#F1F5F9"), (G.ToolTipBase, "#FFFFFF"), (G.ToolTipText, "#0F172A"),
                    (G.Text, "#0F172A"), (G.PlaceholderText, "#94A3B8"), (G.Button, "#F1F5F9"), (G.ButtonText, "#0F172A"), (G.BrightText, "#FFFFFF"), (G.Highlight, "#2563EB"), (G.HighlightedText, "#FFFFFF"),
                    (G.Link, "#2563EB"), (G.Light, "#FFFFFF"), (G.Midlight, "#F1F5F9"), (G.Mid, "#CBD5E1"), (G.Dark, "#94A3B8"), (G.Shadow, "#64748B")):
        pal.setColor(role, C(c))
    for role in (G.Text, G.ButtonText, G.WindowText): pal.setColor(G.Disabled, role, C("#94A3B8"))
    return pal


class _ForceLight(QObject):
    """على بعض الأجهزة الستايل الأساسي مابيوصلش للنوافذ المنبثقة فبتطلع سودا — بنحطه على النافذة نفسها أول ما تتفتح."""
    def __init__(self, pal): super().__init__(); self.pal = pal

    def eventFilter(self, obj, ev):
        try:
            if ev.type() == QEvent.Type.Show and isinstance(obj, (QDialog, QMainWindow)) and not obj.property("_light"):
                obj.setProperty("_light", True)
                obj.setAttribute(Qt.WA_TranslucentBackground, False); obj.setAttribute(Qt.WA_StyledBackground, True)
                obj.setPalette(self.pal); obj.setAutoFillBackground(True)
                own = obj.styleSheet()
                if theme.QSS not in own: obj.setStyleSheet(theme.QSS + "\n" + own)     # نافذة ليها ستايل خاص: بنحط الأساسي تحته
        except Exception:
            pass
        return False


def install(app):
    try: app.styleHints().setColorScheme(Qt.ColorScheme.Light)     # من Qt 6.8 البرنامج بياخد وضع ويندوز الداكن أوتوماتيك
    except Exception: pass
    app.setStyle("Fusion")                                           # عشان خلفيات الأزرار ترسم صح على كل ويندوز
    pal = palette(); app.setPalette(pal); app.setStyleSheet(theme.QSS)
    app._force_light = _ForceLight(pal); app.installEventFilter(app._force_light)
