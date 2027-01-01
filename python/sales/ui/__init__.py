# خانات التاريخ والوقت: شمال-لـ-يمين دايمًا، عشان 02/01/2027 تتعرض يوم/شهر/سنة ومتتقلبش 2027/01/02 جوه الشاشات العربي
from PySide6 import QtWidgets as _W
from PySide6.QtCore import Qt as _Qt


def _ltr(base):
    class X(base):
        def __init__(self, *a, **k):
            super().__init__(*a, **k); self.setLayoutDirection(_Qt.LeftToRight)
    X.__name__ = base.__name__; X.__qualname__ = base.__name__
    return X


for _n in ("QDateEdit", "QTimeEdit", "QDateTimeEdit"):
    if not getattr(getattr(_W, _n), "_ltr", False):
        _c = _ltr(getattr(_W, _n)); _c._ltr = True; setattr(_W, _n, _c)
