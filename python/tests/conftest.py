# -*- coding: utf-8 -*-
"""TEST_MSSQL=mssql+pyodbc://sa:...@localhost/{db}?driver=... → كل الاختبارات بتشتغل على SQL Server حقيقي بدل SQLite:
كل ملف sqlite بيطلبه اختبار بيبقى قاعدة لوحدها اسمها ci_…"""
import hashlib, os
if os.environ.get("TEST_MSSQL"):
    from sqlalchemy import create_engine
    from sales import db
    _init, _made = db.init, set()

    def init(url=None):
        if url and url.startswith("sqlite"):
            name = "ci_" + hashlib.md5(url.encode()).hexdigest()[:16]
            if name not in _made:
                e = create_engine(os.environ["TEST_MSSQL"].replace("{db}", "master"), isolation_level="AUTOCOMMIT")
                with e.connect() as c: c.exec_driver_sql(f"IF DB_ID('{name}') IS NOT NULL DROP DATABASE [{name}]"); c.exec_driver_sql(f"CREATE DATABASE [{name}]")
                e.dispose(); _made.add(name)
            url = os.environ["TEST_MSSQL"].replace("{db}", name)
        return _init(url)
    db.init = init


_rc = [0]


def pytest_sessionfinish(session, exitstatus): _rc[0] = int(exitstatus)


def pytest_unconfigure(config):
    """نقفل فورًا بعد النتيجة: تفكيك نوافذ Qt الوهمية وقت الخروج بيقع أحيانًا، وكان ممكن يوقّف البيلد والاختبارات كلها ناجحة."""
    import os, sys
    sys.stdout.flush(); sys.stderr.flush(); os._exit(_rc[0])
