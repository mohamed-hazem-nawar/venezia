"""الأسماء اللي دخلت من الجهاز ده (الاسم بس — كلمة المرور عمرها ما بتتحفظ). نفس الملف بيقراه برنامج السي شارب على نفس الجهاز."""
import os
from . import db

MAX = 15


def _path(): return os.path.join(db.app_dir(), "logins.txt")


def names() -> list[str]:
    """آخر اسم دخل هو الأول"""
    try:
        with open(_path(), encoding="utf-8-sig") as f: return list(dict.fromkeys(x.strip() for x in f if x.strip()))[:MAX]
    except (OSError, UnicodeDecodeError): return []


def _save(l):
    try:
        with open(_path(), "w", encoding="utf-8") as f: f.write("\n".join(l[:MAX]))
    except OSError: pass          # الحفظ رفاهية — ماينفعش يمنع الدخول


def remember(name):
    n = (name or "").strip()
    if n: _save([n] + [x for x in names() if x.lower() != n.lower()])


def forget(name): _save([x for x in names() if x.lower() != (name or "").strip().lower()])
