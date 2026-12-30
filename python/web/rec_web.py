# -*- coding: utf-8 -*-
"""الويب: صلاحية كل شاشة (الفتح + التعديل + المسح) + معاينة/تعديل/مسح أي سجل — نفس قواعد البرنامج (sales/records.py)."""
import re
from flask import request, jsonify, session, render_template
from sales import records as R, screen_perms as SP, services as sv, db, security
from sales.models import Setting, User

TITLE = {}                                   # مفتاح صفحة الويب → اسم الشاشة في الصلاحيات
WH = "المخازن (كل المخازن)"
# صفحات الويب اللي اسمها مختلف عن شاشة البرنامج
_ALIAS = {"stock": WH, "warehouse_transfer": WH, "warehouse_stocktake": WH, "spare_parts": "مخزن قطع الغيار", "deliveries": "إذون تسليم مبيعات محلي", "hr_salary_permits": "الاستحقاقات", "web_conn": "الإعدادات", "data_migrate": "الإعدادات", "cost_profit": "", "chat": None, "profile": None}
_OLD = {"cost_profit": ("see_cost",)}
# العمليات الحساسة: (المسار، صلاحيات العملية القديمة — نفس اللي في البرنامج). الأدمن بيعدّي.
_CHANNEL = {"local_permits": "permit_approve", "approve_local": "permit_approve", "cash_permits": "cash_sales", "export_permits": "export_sales"}
POST_PERMS = [(r"^/p/admin_users/", ("users",)), (r"^/p/(settings|web_conn|data_migrate)(/|$)", ("settings",)), (r"^/cf/", ("settings",)), (r"^/p/approve_local/", ("permit_approve",)), (r"^/p/security_exit/", ("security_gate",)),
              (r"^/p/eta/", ("eta_send_local", "eta_send_export")), (r"^/p/deliveries/", ("warehouse_issue",)), (r"^/issue/", ("permits", "invoice_issue", "cash_sales")), (r"^/review/export", ("delivery_review", "export_sales")),
              (r"^/review/cash", ("delivery_review", "cash_sales", "invoice_issue")), (r"^/review/", ("delivery_review", "invoice_issue")), (r"^/p/export_review/", ("delivery_review",)), (r"^/p/export_invoice/", ("invoice_issue", "export_sales")),
              (r"^/p/invoices_local/cancel", ("inv_cancel",)), (r"^/p/invoices_local/", ("inv_edit", "manual_invoice", "invoice_issue")), (r"^/p/returns/cancel", ("inv_cancel",)), (r"^/p/returns/", ("inv_edit",)),
              (r"^/p/price_edit/", ("price_bulk",)), (r"^/p/items(_gs1)?/", ("items",)), (r"^/p/customers_export/", ("customers", "export_sales")), (r"^/p/customers_local/", ("customers",)), (r"^/customer/quick/", ("customers", "permits", "cash_sales", "export_sales")),
              (r"^/p/fx_rate/", ("exchange_rate",)), (r"^/p/export_prices/", ("exchange_rate", "export_sales")), (r"^/p/(stock|warehouse_transfer|warehouse_stocktake|spare_parts)/", ("warehouses",)), (r"^/p/gate_machine/", ("security_gate", "settings")),
              (r"^/p/hr_salary_permits/approve", ("settings",)), (r"^/p/(hr_kiosk|hr_checkout)/", ("hr", "security_gate", "settings")), (r"^/p/hr_", ("hr", "settings"))]
_KEYED = re.compile(r"^/(?:p|action|new|issue|review|export|customer/quick)/([A-Za-z0-9_]+)")
_user = None


def title(key): return TITLE.get(key, _ALIAS.get(key, ""))


def can_open(u, key):
    if not u: return False
    if u.is_admin: return True
    t = title(key)
    if t is None: return True                                       # الرسايل والملف الشخصي للكل
    old = set((u.perms or "").split(","))
    if key in _OLD: return bool(old & set(_OLD[key]))
    if not t: return False
    if t == WH: return bool(SP.parent_has_visible_tab(u, WH, True))
    return SP.can_see(u, t, t in SP.screens_for_perms(old))


def can_act(u, key, act, table=None):
    t = title(key) or ""
    if t == WH: return any(R.can_act(u, x, act) for x in SP.SCREEN_TABS[WH])
    legacy = {"customers": "customers", "items": "items", "users": "users"}.get(table or R.BY_SCREEN.get(t, ""))
    return R.can_act(u, t, act, True if legacy and sv.has_perm(u, legacy) else None)


def _wh_act(u, rid, act):
    """صلاحية التعديل والمسح لكل مخزن لوحده — مش أي مخزن."""
    from sales.models import StockMove, Warehouse
    from sales.warehouses import KIND_LABELS
    with db.session() as s: mv = s.get(StockMove, rid); w = s.get(Warehouse, mv.warehouse_id) if mv else None; k = (w.kind or "") if w else ""
    return u.is_admin or R.can_act(u, KIND_LABELS.get(k, ""), act)


def may_edit():
    """بدل «edit_records» العام: صلاحية التعديل بقت لكل شاشة."""
    m = _KEYED.match(request.path or ""); u = _user()
    return bool(u) and (can_act(u, m.group(1), R.EDIT) if m else sv.can(u, "edit_records"))


def need_pw(table):
    """نفس البرنامج: تعديل الصنف والعميل ومسحهم بباسورد (المخصص لو متعمل، وإلا باسورد المستخدم)."""
    return {"items": "item_edit_pw_hash", "customers": "import_pw_hash"}.get(table)


def pw_ok(u, table, pw):
    k = need_pw(table)
    if not k: return True
    with db.session() as s: st = s.get(Setting, k); return security.check_password(pw or "", st.value if st and st.value else s.get(User, u.id).pw_hash)


def register(app, PAGES, user_fn, nav, common):
    global _user
    _user = user_fn
    for _g, _i, _c, items in nav:
        for it in items:
            for k, l in (it[2] if it[0] == "::sub" else [it]):
                if k not in _ALIAS: TITLE[k] = l

    def stop(msg):
        if request.headers.get("X-Fin") == "1" or request.path.startswith("/rec/"): return jsonify(ok=False, msg=msg), 403
        m = _KEYED.match(request.path)
        return render_template("table.html", active=m.group(1) if m else "", heading="🔒 مالكش صلاحية", subtitle="", headers=[], rows=[], note=msg, **common()), 403

    @app.before_request
    def _gate():
        if not session.get("uid"): return                           # كل صفحة بتحوّل لتسجيل الدخول لوحدها
        path = request.path; m = _KEYED.match(path)
        if not m and not path.startswith("/cf/") and not (path.startswith("/print/") or path.startswith("/import/")): return
        u = _user()
        if not u or u.is_admin: return
        if path.startswith("/print/"):
            need = {"permit": ("local_permits", "cash_permits", "export_permits", "approve_local", "route_local", "route_cash", "cps", "deliveries"), "delivery": ("deliveries", "review_local", "issue_local", "security_exit", "issue_cash", "review_cash", "export_invoice", "export_review", "item_inquiry"),
                    "invoice": ("invoices_local", "returns", "export_invoice", "eta", "review_local", "review_cash", "fin_sales_account", "fin_withdrawals"), "warning": ("hr_warnings",), "certificate": ("hr_certificates",), "covers": ("hr_postal",), "badge": ("hr_sheets", "hr_directory"), "sheet": ("hr_sheets",)}.get(path.split("/")[2])
            return None if need is None or any(can_open(u, k) for k in need) else stop("مالكش صلاحية تطبع المستند ده — كلّم مدير النظام.")
        if m and m.group(1) in ("certificate",): return None if can_open(u, "hr_certificates") else stop("مالكش صلاحية.")
        if m and not can_open(u, m.group(1)): return stop(f"مالكش صلاحية تفتح «{title(m.group(1)) or m.group(1)}» — كلّم مدير النظام.")
        if request.method != "POST" or path.startswith("/import/"): return
        for rx, perms in POST_PERMS:
            if re.search(rx, path):
                if not any(sv.has_perm(u, p) for p in perms): return stop("مالكش صلاحية تعمل العملية دي — كلّم مدير النظام.")
                break
        if path.startswith("/action/"):
            do = request.form.get("do") or ""
            if do in ("اعتماد", "رفض") and not sv.has_perm(u, _CHANNEL.get(m.group(1), "permit_approve")): return stop("مالكش صلاحية الاعتماد — كلّم مدير النظام.")
            if do in ("إلغاء", "حذف") and not R.can_act(u, title(m.group(1)) or "", R.DELETE, legacy=True): return stop("مالكش صلاحية المسح في الشاشة دي — كلّم مدير النظام.")
        if m and re.search(r"/(delete|cancel)$", path) and not R.can_act(u, title(m.group(1)) or "", R.DELETE, legacy=True): return stop("مالكش صلاحية المسح في الشاشة دي — كلّم مدير النظام.")
        if path == "/p/admin_users/new" and (request.form.get("role") == "مدير" or _is_admin_uid(request.args.get("edit"))): return stop("المدير بس اللي يعمل أو يعدّل حساب مدير.")

    def _is_admin_uid(x):
        if not str(x or "").isdigit(): return False
        with db.session() as s: t = s.get(User, int(x)); return bool(t and t.is_admin)

    @app.context_processor
    def _nav():
        """القايمة بتوري المسموح بس + أزرار المعاينة/التعديل/المسح للصفحة المفتوحة."""
        u = user_fn() if session.get("uid") else None; keys = list(TITLE) + list(_ALIAS)
        m = _KEYED.match(request.path or ""); k = m.group(1) if m and request.path.startswith("/p/") else ""; t = title(k) or ""
        own = R.has_acts(t) or t == WH
        rec = dict(key=k, own=own, edit=own and can_act(u, k, R.EDIT), delete=own and can_act(u, k, R.DELETE), title=t) if u and k in PAGES and k not in ("trash", "settings", "chat", "profile", "web_conn", "data_migrate", "custom_fields", "manager") else None
        return dict(fin_hidden=[x for x in keys if not (u and can_open(u, x))], rec=rec)

    # ------------------------------------------------------------ السجل اللي وراء الصف
    def _who(b):
        u = user_fn(); k = str(b.get("key") or "")
        if not u: return None, k, (jsonify(ok=False, msg="سجّل الدخول الأول"), 401)
        if request.headers.get("X-Fin") != "1": return None, k, (jsonify(ok=False, msg="طلب مش مسموح"), 403)
        if k not in PAGES or not can_open(u, k): return None, k, (jsonify(ok=False, msg="مالكش صلاحية تفتح الشاشة دي"), 403)
        return u, k, None

    @app.route("/rec/view", methods=["POST"])
    def rec_view():
        b = request.get_json(force=True, silent=True) or {}; u, k, err = _who(b)
        if err: return err
        rid = b.get("rid"); rid = int(rid) if str(rid or "").isdigit() else None; t = title(k) or ""
        try:
            rec = R.resolve(t, b.get("heads") or [], b.get("cells") or [], rid)
            if not rec: return jsonify(ok=True, row=True)
            i = R.info(*rec)
        except ValueError as x: return jsonify(ok=False, msg=str(x))
        w = R.writable(t, rec[0])
        i.update(ok=True, writable=w, may_edit=w and can_act(u, k, R.EDIT, rec[0]), may_del=w and can_act(u, k, R.DELETE, rec[0]), need_pw=bool(need_pw(rec[0])), screen=t); return jsonify(i)

    def _do(act):
        b = request.get_json(force=True, silent=True) or {}; u, k, err = _who(b)
        if err: return err
        tb, rid = str(b.get("table") or ""), b.get("id"); t = title(k) or ""
        if not isinstance(rid, int) or not R.writable(t, tb): return jsonify(ok=False, msg="السجل ده بيتعدّل ويتمسح من شاشته الأصلية"), 403
        if t == WH and tb == "stock_moves" and not _wh_act(u, rid, act): return jsonify(ok=False, msg=f"مالكش صلاحية {act} في المخزن ده"), 403
        if not can_act(u, k, act, tb): return jsonify(ok=False, msg=f"مالكش صلاحية {act} في «{t}» — المدير بيفتحها من «المستخدمين والصلاحيات»"), 403
        if tb == "users" and not u.is_admin and _is_admin_uid(rid): return jsonify(ok=False, msg="المدير بس اللي يعدّل حساب مدير"), 403
        if not pw_ok(u, tb, b.get("pw")): return jsonify(ok=False, bad_pw=True, msg="الباسورد غلط" if b.get("pw") else "اكتب الباسورد")
        try:
            if act == R.EDIT: n = R.update(tb, rid, b.get("values") or {}, u.username); return jsonify(ok=True, msg="التعديل اتحفظ ✓" if n else "مفيش حاجة اتغيرت")
            return jsonify(ok=True, msg=R.remove(tb, rid, str(b.get("reason") or ""), u.username))
        except ValueError as x: return jsonify(ok=False, msg=str(x))
        except Exception as x:
            app.logger.exception("rec %s %s %s", act, tb, rid); return jsonify(ok=False, msg=f"حصل خطأ ومفيش حاجة اتحفظت: {str(x)[:160]}")

    @app.route("/rec/save", methods=["POST"])
    def rec_save(): return _do(R.EDIT)

    @app.route("/rec/remove", methods=["POST"])
    def rec_remove(): return _do(R.DELETE)
