# -*- coding: utf-8 -*-
"""البرنامج بيتفتح مرة واحدة بس على الجهاز (طلب المستخدم 1-1-2027): اللي يدوس على الأيقونة تاني بيظهر له نفس الشباك.
محطة الكارت ووسيط التوقيع ليهم قفل لوحدهم."""
import getpass, hashlib, os
from PySide6.QtCore import QLockFile, QDir, Qt
from PySide6.QtNetwork import QLocalServer, QLocalSocket

_lock = _server = None


def _name(argv):
    k = "Agent" if "--agent" in argv else "Main"
    if "--kiosk" in argv: k = "Kiosk" + next((a[10:] for a in argv if a.startswith("--station=")), "")
    return f"VeneziaSales_{hashlib.md5((k + getpass.getuser() + os.environ.get('SESSIONNAME', '')).encode()).hexdigest()[:16]}"


def first(argv) -> bool:
    """True = أنا أول نسخة. False = فيه نسخة شغالة واتقال لها تظهر."""
    global _lock, _server
    name = _name(argv); _lock = QLockFile(QDir.temp().filePath(name + ".lock")); _lock.setStaleLockTime(0)
    if not _lock.tryLock(100):
        s = QLocalSocket(); s.connectToServer(name)
        if s.waitForConnected(1500):
            s.write(b"show"); s.waitForBytesWritten(1000); s.disconnectFromServer(); return False
        if not _lock.tryLock(8000): return True      # القديمة معلّقة أو بتقفل: مانمنعش الشغل
    QLocalServer.removeServer(name); _server = QLocalServer(); _server.setSocketOptions(QLocalServer.UserAccessOption); _server.listen(name)
    return True


def listen(window):
    """window() = الشباك الحالي (أو None)."""
    if _server is None: return

    def show():
        c = _server.nextPendingConnection()
        if c is not None: c.disconnected.connect(c.deleteLater)
        w = window()
        if w is None: return
        if w.windowState() & Qt.WindowMinimized: w.setWindowState(w.windowState() & ~Qt.WindowMinimized)
        w.show(); w.raise_(); w.activateWindow()
    _server.newConnection.connect(show)
