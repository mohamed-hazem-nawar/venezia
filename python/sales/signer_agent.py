"""وسيط التوقيع: بيلقط الفواتير «في الانتظار» من قاعدة البيانات، يمضيها بالتوكن، يبعتها للمصلحة، ويحدّث حالتها.
بيشتغل على الجهاز اللي عليه التوكن بس (ممكن يكون أي جهاز متوصل بنفس قاعدة البيانات)."""
from __future__ import annotations
import datetime as dt
from sqlalchemy import select, update
from sqlalchemy.orm import selectinload
from . import db
from .models import Invoice, EtaSendLog
from .services import ETA_QUEUED
from . import eta_bridge  # noqa: F401  (بيضيف eta_legacy للمسار)

WORKING = "جاري الإرسال"
_hold = {}          # الفواتير اللي المصلحة قالت «استنى» عليها: بترجع للانتظار وماتتبعتش قبل ميعادها
_KNOWN = (("Issuance date time value is out of the range", "تاريخ الفاتورة أقدم من المدة المسموح فيها بالإرسال — شغّل «إرسال بتاريخ اليوم» وابعتها تاني"),
          ("identical to a previous payload", "المصلحة مابتقبلش نفس الفاتورة مرتين في 10 دقايق"),
          ("TaxpayerProfile", "الرقم الضريبي للعميل مش متسجل عند المصلحة — راجعه في بيانات العميل"))


def ar_err(e):
    """رسايل المصلحة المعروفة: العربي وبعده النص الإنجليزي الأصلي."""
    h = next((a for k, a in _KNOWN if k.lower() in (e or "").lower()), ""); return e if not h or e.startswith(h) else f"{h} — {e}"


def wait_seconds(e):
    """المصلحة رفضت عشان نفس المحتوى اتبعت من شوية (422): كام ثانية نستنى، أو 0."""
    import re
    if "identical to a previous payload" not in (e or "").lower(): return 0
    m = re.search(r"after\s+(\d+)\s+second", e); return min(int(m.group(1)), 3600) if m else 600


def _claim(limit=40):
    """بيحجز الفواتير اللي في الانتظار (عشان لو فيه أكتر من وسيط مايبعتوش نفس الفاتورة مرتين)"""
    with db.session() as s:
        ids = list(s.scalars(select(Invoice.id).where(Invoice.eta_status == ETA_QUEUED).order_by(Invoice.id).limit(limit * 10)))
        now = dt.datetime.now(); ids = [i for i in ids if _hold.get(i, now) <= now][:limit]
        got = []
        for i in ids:
            r = s.execute(update(Invoice).where(Invoice.id == i, Invoice.eta_status == ETA_QUEUED).values(eta_status=WORKING))
            if r.rowcount: got.append(i)
        s.commit()
        if not got: return []
        return list(s.scalars(select(Invoice).where(Invoice.id.in_(got)).options(
            selectinload(Invoice.lines), selectinload(Invoice.customer), selectinload(Invoice.ref_invoice))))


def _save(results, env, today=False):
    """results: {invoice_id: dict(status, uuid, sub, err)}"""
    for iid, r in results.items():
        w = wait_seconds(r.get("err"))
        if w and r["status"] in ("Error", "Rejected"): _hold[iid] = dt.datetime.now() + dt.timedelta(seconds=w); r["status"] = ETA_QUEUED; r["err"] = f"هتتبعت لوحدها بعد {max(1, round(w / 60))} دقيقة — {r['err']}"
        r["err"] = ar_err(r.get("err") or "")
    with db.session() as s:
        for iid, r in results.items():
            inv = s.get(Invoice, iid)
            inv.eta_status = r["status"]; inv.eta_error = (r.get("err") or "")[:3900]
            if r.get("uuid"): inv.eta_uuid = r["uuid"]
            if r.get("sub"): inv.eta_submission = r["sub"]
            if r["status"] in ("Submitted", "Valid", "Invalid"): inv.eta_env = env; inv.eta_sent_at = inv.eta_sent_at or dt.datetime.now()
            if r["status"] not in (ETA_QUEUED, WORKING):              # Invalid كمان، عشان السجل مايفضلش Submitted
                _log_sent(s, inv, env, r["status"])
        s.commit()


def _log_sent(s, inv, env, status):
    """بيسجّل/بيحدّث الفاتورة في سجل الإرسال الموحّد (upsert بالرقم + البيئة)."""
    kind = "return" if inv.kind == "return" else ("export" if (inv.currency or "") == "USD" else "local")
    now = dt.datetime.now()
    row = s.scalar(select(EtaSendLog).where(EtaSendLog.number == inv.number, EtaSendLog.env == env))
    if row:
        row.status = status; row.sent_at = row.sent_at or now; row.day = row.day or now.date(); row.kind = kind; row.total = float(inv.total or 0)
    else:
        s.add(EtaSendLog(number=inv.number, kind=kind, env=env, status=status, total=float(inv.total or 0),
                         source="app", sent_at=now, day=now.date()))


def send_queued(s, pin, log=print) -> int:
    """s: eta.settings.Settings (الحساب)، pin: باسورد التوكن. بيرجّع عدد الفواتير اللي اتعاملت"""
    from eta.engine import check_env, _prep, sign_doc, _sig_error
    from eta.api import EtaApi
    from eta.token import TokenSigner, PinError
    check_env(s)                              # قبل الحجز: لو الحساب ناقص، الفواتير تفضل «في الانتظار» وماتتعلّقش
    invs = _claim()
    if not invs: return 0
    mode = eta_bridge.apply_date_mode()
    log("التاريخ: " + ("بتاريخ اليوم (وقت الإرسال)" if mode == "today" else "بتاريخ الفاتورة"))
    log(f"لقيت {len(invs)} مستند في الانتظار")
    by_num = {i.number: i for i in invs}; results, docs = {}, {}
    for inv in invs:
        doc, probs = eta_bridge.build_doc(inv, s)
        if probs: results[inv.id] = dict(status="Error", err=" | ".join(probs)); log(f"{inv.number}: {results[inv.id]['err']}")
        else: docs[inv.number] = _prep(s, doc)
    api = EtaApi(s)
    try:
        if s.env == "prod" and docs:      # حماية من التكرار: لو الرقم اتبعت قبل كده
            known = {d.get("internalId"): d for d in api.recent(100)}
            for num in list(docs):
                k = known.get(num)
                if k and k.get("status") in ("Valid", "Submitted"):
                    results[by_num[num].id] = dict(status=k["status"], uuid=k.get("uuid", ""), err="كانت متبعتة قبل كده")
                    docs.pop(num); log(f"{num}: موجودة عند المصلحة ({k['status']}) — متبعتتش تاني")
        if docs:
            try:
                with TokenSigner(s.pkcs11_dll, pin, s.cert_thumbprint) as sg:
                    signed = {n: sign_doc(d, sg, s.sig_profile) for n, d in docs.items()}
                    out = api.submit(list(signed.values()))
                    for r in out:                 # نثبّت الرد الأول قبل أي إعادة — لو النت قطع، اللي اتقبل مايتبعتش تاني
                        if by_num.get(r["id"]): results[by_num[r["id"]].id] = r
                    bad = [r for r in out if r["status"] == "Rejected" and _sig_error(r["err"])]
                    if bad and getattr(s, "sig_fallback", True):
                        alt = "G" if s.sig_profile != "G" else "F"
                        log(f"المصلحة رفضت التوقيع لـ {len(bad)} — بجرّب الشكل {alt}")
                        retry = {r["id"]: r for r in api.submit([sign_doc(docs[r["id"]], sg, alt) for r in bad])}
                        out = [retry.get(r["id"], r) if r in bad else r for r in out]
            except PinError:
                raise
            for r in out:
                inv = by_num.get(r["id"])
                if inv: results[inv.id] = r; log(f"{r['id']}: {r['status']} {r.get('err') or ''}".strip())
    except Exception as e:
        for inv in invs:
            results.setdefault(inv.id, dict(status=ETA_QUEUED, err=f"اتأجل: {e}"))
        _save(results, s.env); raise
    for inv in invs: results.setdefault(inv.id, dict(status="Error", err="المصلحة مارجّعتش رد للمستند ده"))
    _save(results, s.env, today=(mode == "today"))
    return len(invs)


def refresh_submitted(s, log=print, limit=50) -> int:
    """الفواتير اللي حالتها Submitted: بيسأل المصلحة عن الحالة النهائية (Valid / Invalid)"""
    from eta.api import EtaApi
    with db.session() as ss:
        rows = list(ss.execute(select(Invoice.id, Invoice.number, Invoice.eta_uuid)
                               .where(Invoice.eta_status == "Submitted", Invoice.eta_env == s.env).limit(limit)))
    if not rows: return 0
    api, res = EtaApi(s), {}
    for iid, num, uuid in rows:
        if not uuid: continue
        st, err = api.status(uuid)
        if st in ("Valid", "Invalid", "Cancelled", "Rejected"):
            res[iid] = dict(status=st, err=err); log(f"{num}: {st} {err}".strip())
    if res: _save(res, s.env)
    return len(res)
