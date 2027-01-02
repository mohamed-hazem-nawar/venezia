# -*- coding: utf-8 -*-
"""معاينة وتعديل ومسح أي سجل في البرنامج — نفس القواعد للبرنامج والويب (والسي شارب بيقرا نفس الجدول من records.json).

السياسة المتفق عليها:
  1 سجل عادي            → تعديل كل البيانات، والمسح بينزل «المحذوفات» ويرجع.
  2 سجل عليه حركات      → تعديل، والمسح = إيقاف (موقوف) من غير ما تاريخه يضيع.
  3 مستند فلوس/بضاعة     → تعديل البيانات والملاحظات بس (المبلغ والكمية بعد فك الاعتماد)، والمسح = إلغاء بسبب.
  4 رسمي (اتبعت للضرائب / سجل رقابة / تقرير) → معاينة بس.
كل تعديل بيتسجل: مين، إمتى، القيمة قبل وبعد."""
from __future__ import annotations
import datetime as dt, json
from sqlalchemy import select, func, or_, Date, Float, Integer, Boolean, String, inspect as sa_inspect
from . import db, models as M, trash

T, L, N, I, D, B = "text", "long", "num", "int", "date", "bool"      # أنواع الخانات
SHIFTS = ["الوردية الأولى", "الوردية الثانية", "الوردية الثالثة"]


def _f(key, label, kind=T, options=None, need=False): return dict(key=key, label=label, kind=kind, options=options, need=need)


_NOTES = _f("notes", "ملاحظات", L)
# الموديل: (المجموعة، [الخانات اللي بتتعدّل])
SPEC = {
    # ---- 1: عادي
    M.Warning: (1, [_f("kind", "الدرجة", T, "WARNING_KINDS"), _f("reason", "السبب", L, need=True), _f("date", "التاريخ", D), _f("penalty", "الجزاء")]),
    M.Certificate: (1, [_f("kind", "نوع الشهادة", T, "CERT_KINDS"), _f("to_whom", "الجهة"), _f("date", "التاريخ", D)]),
    M.ITCustody: (1, [_f("item", "الصنف", need=True), _f("serial", "السيريال"), _f("qty", "العدد", I), _f("given_at", "تاريخ التسليم", D), _f("status", "الحالة", T, ["مسلّمة", "مرتجعة"]), _f("returned_at", "تاريخ الاسترداد", D), _f("note", "ملاحظات", L)]),
    M.ClinicVisit: (1, [_f("date", "التاريخ", D), _f("complaint", "الشكوى", L, need=True), _f("diagnosis", "التشخيص", L), _f("treatment", "العلاج", L), _f("rest_days", "أيام الراحة", I)]),
    M.PostalLetter: (1, [_f("to_name", "اسم المرسل إليه", need=True), _f("governorate", "المحافظة"), _f("gov_no", "رقم المحافظة"), _f("address", "العنوان", L), _f("phone", "التليفون")]),
    M.EmployeeExit: (1, [_f("date", "التاريخ", D), _f("reason", "السبب"), _f("kind", "النوع", T, ["مهمة عمل", "إذن شخصي", "مرضي"]), _f("out_time", "وقت الخروج"), _f("back_time", "وقت العودة")]),
    M.EmployeeShiftDay: (1, [_f("date", "التاريخ", D), _f("shift", "الوردية", T, "SHIFTS")]),
    M.EmployeeEffect: (1, [_f("effect", "المؤثر", T, "EFFECTS", True), _f("shift", "الوردية", T, "SHIFTS"), _f("late_minutes", "التأخير (دقيقة)", I), _f("log_in", "وقت الحضور"), _f("out_time", "وقت الانصراف"), _f("note", "ملاحظات", L)]),
    M.PenaltyEntry: (1, [_f("kind", "النوع", T, "PENALTY_KINDS"), _f("date", "التاريخ", D), _f("value", "القيمة (أيام / جنيه)", N), _f("reason", "السبب", L), _f("location", "الموقع"), _f("note", "ملاحظات", L)]),
    M.LeaveReconcile: (1, [_f("annual", "السنوي", N), _f("casual", "العارضة", N), _f("note", "البيان / ملاحظات", L)]),
    M.CashboxReceipt: (1, [_f("amount", "المبلغ", N), _f("reason", "سبب الصرف", L), _f("note", "البيان", L)]),
    M.Custody: (1, [_f("date", "التاريخ", D), _f("recipient", "المستلم", need=True), _f("recipient_type", "نوع المستلم", T, ["موظف بالشركة", "مقاول", "عامل", "خارجي"]), _f("role", "الوظيفة"), _f("item_desc", "الصنف / المعدة", need=True), _f("count", "العدد", I), _f("serial", "السيريال"), _f("status", "الحالة", T, ["سارية", "مرتجعة", "مفقودة"]), _NOTES]),
    M.Recipe: (1, [_f("code", "كود الخلطة", need=True), _f("name", "الاسم"), _f("kind", "النوع", T, ["جسم", "بطانة", "جليز", "حبر"]), _NOTES]),
    M.DesignCard: (1, [_f("code", "كود التصميم", need=True), _f("name", "الاسم"), _f("size", "المقاس"), _f("machine", "الماكينة")]),
    M.CostBom: (1, [_f("size", "المقاس", need=True), _f("carton_item", "الكرتونة"), _f("carton_price", "سعر الكرتونة", N), _f("carton_meters", "أمتار الكرتونة", N), _f("cartons_per_pallet", "كراتين/بالتة", N), _f("pallet_price", "سعر البالتة", N), _f("waste_pct", "هالك %", N), _NOTES]),
    M.ProductionRun: (1, [_f("date", "التاريخ", D), _f("line", "الخط"), _f("design", "التصميم"), _f("size", "المقاس"), _f("first", "فرز أول", N), _f("second", "فرز ثاني", N), _f("commercial", "تجاري", N), _f("fourth", "رابع/كسر", N), _NOTES]),
    M.ArchiveDelivery: (1, []),
    M.ExchangeRate: (1, [_f("rate", "سعر الدولار", N, need=True)]),
    M.WithholdLine: (3, [_f("deal_type", "نوع التعامل"), _f("tax_no", "الرقم الضريبي"), _f("ref", "رقم الفاتورة"), _NOTES]),
    # ---- 2: بيتوقف
    M.Customer: (2, [_f("name", "الاسم", need=True), _f("nickname", "اسم الشهرة"), _f("tax_id", "الرقم الضريبي / القومي"), _f("receiver_type", "نوع المستلم (B شركة / P شخص / F أجنبي)", T, ["B", "P", "F"]), _f("governorate", "المحافظة"), _f("country", "الدولة"), _f("address", "العنوان", L), _f("phone", "التليفون"), _f("old_code", "الكود القديم"), _f("credit_limit", "حد الائتمان", N), _f("since", "عميل منذ سنة"), _NOTES, _f("active", "نشط", B)]),
    M.Item: (2, [_f("code", "الكود", need=True), _f("name", "الاسم", need=True), _f("size", "المقاس"), _f("kind", "النوع"), _f("sorting", "الفرز"), _f("color", "اللون"), _f("meters_per_box", "م²/كرتونة", N), _f("pricing_spec", "مواصفات التسعير"), _f("gs1", "GS1"), _f("min_stock", "حد الطلب", N), _f("active", "نشط", B)]),
    M.Supplier: (2, [_f("code", "الكود"), _f("name", "الاسم", need=True), _f("tax_id", "الرقم الضريبي"), _f("reg_no", "السجل التجاري"), _f("category", "التصنيف"), _f("activity", "النشاط"), _f("contact", "مسؤول الاتصال"), _f("phone", "الهاتف"), _f("governorate", "المحافظة"), _f("address", "العنوان", L), _NOTES, _f("active", "نشط", B)]),
    M.Employee: (2, [_f("name", "الاسم", need=True), _f("factory", "المصنع"), _f("form_emp", "القسم"), _f("sub_form_emp", "القسم الفرعي"), _f("job", "الوظيفة"), _f("shift", "الوردية", T, "SHIFTS"), _f("hire_date", "تاريخ التعيين", D), _f("contract", "عقد / بدون", T, ["عقد", "بدون"]), _f("contract_end", "تاريخ انتهاء العقد", D), _f("national_id", "الرقم القومي"), _f("insurance_no", "الرقم التأميني"), _f("insurance_job", "الوظيفة بالتأمينات"), _f("insurance_date", "تاريخ الالتحاق بالتأمينات", D), _f("education", "المؤهل"), _f("marital", "الحالة الاجتماعية"), _f("mobile", "الموبايل"), _f("phone", "التليفون"), _f("address", "العنوان", L), _f("card_code", "كود الكارت")]),
    M.User: (2, [_f("full_name", "الاسم", need=True), _f("job_title", "المسمى الوظيفي"), _f("email", "الإيميل")]),
    M.SparePart: (2, [_f("code", "الكود"), _f("name", "الاسم", need=True), _f("unit", "الوحدة"), _f("category", "التصنيف"), _f("location", "مكان التخزين"), _f("min_stock", "حد الطلب", N), _NOTES]),
    M.Equipment: (2, [_f("code", "كود المعدة"), _f("name", "اسم المعدة", need=True), _f("etype", "النوع"), _f("factory", "المصنع / الخط"), _f("active", "نشط", B)]),
    M.SpareSupplier: (2, [_f("code", "الكود"), _f("name", "الاسم", need=True), _f("phone", "التليفون"), _f("note", "ملاحظات", L), _f("active", "نشط", B)]),
    M.Contractor: (2, [_f("name", "الاسم", need=True), _f("national_id", "الرقم القومي"), _f("phone", "التليفون"), _f("job", "المهنة"), _f("party", "الجهة التابع لها"), _f("active", "نشط", B)]),
    M.AccountNode: (2, [_f("name", "اسم الحساب", need=True), _f("active", "نشط", B)]),
    M.Station: (2, [_f("code", "الكود", need=True), _f("name", "الاسم", need=True), _f("factory", "المصنع"), _f("active", "نشط", B)]),
    # ---- 3: مستندات
    M.Permit: (3, [_NOTES]),
    M.Delivery: (3, [_f("car", "العربية"), _f("driver", "السائق"), _f("driver_phone", "تليفون السائق"), _f("trailer", "المقطورة"), _f("rep", "المندوب"), _NOTES]),
    M.Invoice: (3, [_NOTES]),
    M.Payment: (3, [_f("ref", "رقم الشيك / المرجع"), _f("bank", "البنك"), _f("due_date", "تاريخ الاستحقاق", D), _NOTES]),
    M.Expense: (3, [_f("ref", "المرجع"), _f("notes", "المستفيد / ملاحظات", L)]),
    M.Purchase: (3, [_f("ref", "رقم الفاتورة"), _f("supplier_tax", "الرقم الضريبي للمورد"), _f("deal_type", "طبيعة التعامل"), _NOTES]),
    M.SupplierPayment: (3, [_f("ref", "المرجع"), _NOTES]),
    M.CashMove: (3, [_f("reason", "البيان", L), _f("ref", "المرجع")]),
    M.BankMove: (3, [_f("account_no", "رقم الحساب"), _f("ref", "المرجع"), _NOTES]),
    M.JournalEntry: (3, [_f("description", "بيان القيد", L)]),
    M.FixedAsset: (3, [_f("name", "اسم الأصل", need=True), _f("category", "التصنيف"), _NOTES]),
    M.StockMove: (3, [_f("ref_no", "رقم الفاتورة / الإذن"), _f("supplier", "المورد / الجهة"), _NOTES]),
    M.SparePartMove: (3, [_f("supplier", "المورد"), _f("recipient", "المستلم"), _f("ref", "المرجع"), _f("reason", "السبب", L)]),
    # ---- 4: معاينة بس
    M.AuditLog: (4, []), M.PriceLog: (4, []), M.EtaSendLog: (4, []), M.ImportLog: (4, []), M.SalaryEditLog: (4, []),
    M.PayrollEntry: (4, []), M.TamayozEntry: (4, []), M.CardSwipe: (4, []), M.EmployeeBalance: (4, []), M.EmployeeSalary: (4, []),
}
BY_TABLE = {m.__tablename__: m for m in SPEC}
VERB = {1: "مسح", 2: "إيقاف", 3: "إلغاء", 4: ""}
# حركات المخزن اللي بتتعمل لوحدها من مستند تاني (بتتلغي من مستندها)
AUTO_MOVES = ("مبيعات", "مرتجع", "صرف تسليم", "إلغاء", "استرجاع", "مشتريات", "تحويل")

LABEL = dict(trash.LABEL, factory="المصنع", form_emp="القسم", sub_form_emp="القسم الفرعي", job="الوظيفة", hire_date="تاريخ التعيين", national_id="الرقم القومي", insurance_no="الرقم التأميني",
             insurance_job="الوظيفة بالتأمينات", insurance_date="تاريخ الالتحاق بالتأمينات", education="المؤهل", marital="الحالة الاجتماعية", mobile="الموبايل", card_code="كود الكارت", contract="عقد / بدون", contract_end="انتهاء العقد",
             warehouse_id="المخزن", supplier="المورد / الجهة", ref_no="رقم الفاتورة / الإذن", unit_cost="سعر الوحدة", exit_by="خرّجها", exit_at="وقت الخروج", reviewed_by="راجعها", reviewed_at="وقت المراجعة",
             review_notes="ملاحظة المراجعة", approved_at="وقت الاعتماد", submitted_at="وقت الإرسال", reject_reason="سبب الرفض", released_by="وجّهه للمخزن", cp_number="إذن المخزن", permit_id="التصريح", channel="القسم",
             currency="العملة", rate="السعر", meters="الأمتار", eta_status="حالة الضرائب", eta_uuid="UUID", eta_error="رد المصلحة", eta_sent_at="وقت الإرسال للضرائب", check_state="حالة الشيك", direction="الاتجاه",
             account_no="رقم الحساب", cash_move_number="حركة الخزنة", nickname="اسم الشهرة", credit_limit="حد الائتمان", receiver_type="نوع المستلم", old_code="الكود القديم", since="عميل منذ", country="الدولة",
             gs1="GS1", color="اللون", tone="التون", pricing_spec="مواصفات التسعير", meters_per_box="م²/كرتونة", m_per_box="م/كرتونة", price="سعر المتر", price_usd="سعر التصدير ($)", min_stock="حد الطلب",
             activity="النشاط", contact="مسؤول الاتصال", reg_no="السجل التجاري", opening="رصيد افتتاحي", deal_type="طبيعة التعامل", supplier_tax="الرقم الضريبي", vat_rate="نسبة ض.ق.م %", wht_rate="نسبة الخصم %", wht="الخصم (نموذج 41)",
             life_years="العمر (سنة)", salvage="القيمة التخريدية", given_at="تاريخ التسليم", returned_at="تاريخ الاسترداد", recipient="المستلم", recipient_type="نوع المستلم", role="الوظيفة", item_desc="الصنف / المعدة", count="العدد",
             to_name="المرسل إليه", gov_no="رقم المحافظة", late_minutes="التأخير (دقيقة)", log_in="وقت الحضور", value="القيمة", location="المكان", annual="السنوي", casual="العارضة", year="السنة", month="الشهر", seq="العدد",
             line="الخط", design="التصميم", first="أول", second="ثاني", commercial="تجاري", fourth="رابع/كسر", machine="الماكينة", total_grmq="إجمالي Gr/Mq", ink_cost_m2="تكلفة الأحبار/م²", sizes="المقاس", spec="المواصفات",
             carton_item="الكرتونة", carton_price="سعر الكرتونة", carton_meters="أمتار الكرتونة", cartons_per_pallet="كراتين/بالتة", pallet_price="سعر البالتة", waste_pct="هالك %", etype="النوع", unit="الوحدة",
             party="الجهة", job_title="المسمى الوظيفي", email="الإيميل", debit="مدين", credit="دائن", sub="حساب فرعي", main_account="ح رئيسي", sub_account="ح فرعي", net="الصافي", discount_pct="خصم %", delivered_boxes="اتصرف منه",
             action="العملية", target="على", details="التفاصيل", result="النتيجة", computer="الجهاز", at="الوقت", old_price="السعر القديم", new_price="السعر الجديد", method="الطريقة", by="سجّله", source="المصدر", modified_by="آخر تعديل",
             station="المكنة", swipe_at="الوقت", tax_no="الرقم الضريبي", base="القيمة", period="الفترة", emp_code="كود الموظف", emp_name="اسم الموظف", dept="القسم", status_note="سبب الإيقاف", leave_date="تاريخ ترك الخدمة", active="نشط",
             taminat="تأمينات", shamel="شامل", adaa="الأداء", arbah="الأرباح", company_ins="الشركة", tax="الضريبة", zamala="زمالة", prev_period="مدة سابقة", talafyat="تلفيات", other="أخرى", salafyat="سلفيات", pay_method="طريقة الصرف", container="الحاوية",
             port_loading="ميناء الشحن", port_discharge="ميناء الوصول", net_weight="الوزن الصافي", gross_weight="الوزن القائم", pallets="البالتات", stands="الستاندات", line_no="م", trailer="المقطورة", rep="المندوب", driver_phone="تليفون السائق")
_REF = dict(trash._REF, warehouse_id=trash._name(M.Warehouse), permit_id=trash._name(M.Permit, "number"), invoice_id=trash._name(M.Invoice, "number"))
_HIDE = {"id", "extra", "photo", "pw_hash", "perms", "screen_perms", "line_no", "sort", "eta_submission", "item_id", "permit_line_id", "invoice_id", "released_at", "wh_released", "exit_photo"}
_CHILD = {M.Permit: (M.PermitLine, "permit_id"), M.Delivery: (M.DeliveryLine, "delivery_id"), M.Invoice: (M.InvoiceLine, "invoice_id"), M.Purchase: (M.PurchaseLine, "purchase_id"), M.JournalEntry: (M.JournalLine, "entry_id")}
_CHANNEL = {"local": "محلي", "cash": "نقدي", "export": "تصدير", "sale": "بيع", "return": "مرتجع"}


# ------------------------------------------------------------------ الصلاحيات
EDIT, DELETE = "تعديل", "مسح"
MARK = "@أزرار"                                              # بيتحط أول ما صلاحيات المستخدم تتحفظ بالنظام ده


def token(screen, act): return f"{act}:{screen}"


def can_act(user, screen, act, legacy=None):
    """يعدّل/يمسح في الشاشة دي؟ الأدمن آه. اللي صلاحياته لسه قديمة بيمشي على القديم (edit_records أو زرار الشاشة الأصلي)."""
    if not user: return False
    if getattr(user, "is_admin", False): return True
    from . import screen_perms as SP
    sp = SP.parse(getattr(user, "screen_perms", "") or "")
    if MARK in sp: return token(screen, act) in sp
    if legacy is not None: return bool(legacy)
    from . import services as sv
    return act == EDIT and sv.has_perm(user, "edit_records")


def acts_of(screens): return {t for s in screens for t in (token(s, EDIT), token(s, DELETE))}


# ------------------------------------------------------------------ القواعد
def _get(s, table, rid):
    model = BY_TABLE.get(table)
    o = s.get(model, rid) if model and rid is not None else None
    if o is None: raise ValueError("السجل مش موجود (يمكن اتمسح)")
    return model, o


def _linked(s, model, o):
    """مستند تاني السجل ده تابع له."""
    if model is M.StockMove:
        if (o.kind or "").startswith("تحويل"): return "دي حركة تحويل بين مخزنين — اعمل تحويل عكسي عشان المخزنين يتظبطوا سوا"
        if o.invoice_id or any((o.kind or "").startswith(k) for k in AUTO_MOVES): return "الحركة دي أثر مستند — عدّل أو ألغي المستند نفسه وهي هتتظبط لوحدها"
    if model is M.CashMove:
        b = s.scalar(select(M.BankMove.number).where(M.BankMove.cash_move_number == o.number)) if o.number else None
        if b: return f"الحركة دي تبع حركة البنك {b} — عدّل أو ألغي من «الإيداعات البنكية»"
    return ""


def why_not_edit(s, model, o):
    if SPEC[model][0] == 4: return "ده سجل رقابة — معاينة بس"
    if not SPEC[model][1]: return "السجل ده للمعاينة بس"
    if model in trash.STATES and getattr(o, trash.STATES[model][0]) in trash.STATES[model][1] and trash.STATES[model][2] == trash.CANCEL: return "المستند ملغي — رجّعه من «المحذوفات» الأول"
    if model is M.Expense and o.deleted: return "السند ممسوح — رجّعه من «المحذوفات» الأول"
    if model is M.Invoice and o.eta_status in ("Valid", "Submitted", "في الانتظار"): return "الفاتورة اتبعتت للضرائب — معاينة بس. التصحيح بيبقى بمرتجع"
    return _linked(s, model, o)


def why_not_remove(s, model, o):
    if SPEC[model][0] == 4: return "ده سجل رقابة — مابيتمسحش"
    if model in trash.STATES and getattr(o, trash.STATES[model][0]) in trash.STATES[model][1]: return "متوقف بالفعل" if trash.STATES[model][2] == trash.STOP else "ملغي بالفعل"
    if model is M.Expense and (o.deleted or o.status == "ملغي"): return "ممسوح بالفعل"
    if model is M.Employee and o.status == "suspended_final": return "الموظف موقوف بالفعل"
    if model is M.Invoice and o.eta_status in ("Valid", "Submitted", "في الانتظار"): return "الفاتورة اتبعتت للضرائب — ماتتمسحش. اعمل لها مرتجع أو ألغيها من بوابة المصلحة الأول"
    if model is M.Invoice and o.status == "مسودة" and s.scalar(select(func.count(M.Delivery.id)).where(M.Delivery.invoice_id == o.id)): return "المسودة دي تبع إذن تسليم — ألغيها من المراجعة أو ألغي الإذن"
    if model is M.User and o.is_admin and (s.scalar(select(func.count(M.User.id)).where(M.User.is_admin.is_(True), M.User.active.is_(True))) or 0) <= 1: return "ده آخر مدير في البرنامج"
    if model is M.ExchangeRate:
        nxt = (o.date.replace(day=1) + dt.timedelta(days=32)).replace(day=1)
        if s.scalar(select(func.count(M.Invoice.id)).where(M.Invoice.currency == "USD", M.Invoice.date >= o.date.replace(day=1), M.Invoice.date < nxt)): return "فيه فواتير تصدير اتعملت بسعر الشهر ده"
    if model is M.StockMove and not _linked(s, model, o) and ((o.boxes or 0) > 0 or (o.qty or 0) > 0):
        b, q = s.execute(select(func.coalesce(func.sum(M.StockMove.boxes), 0), func.coalesce(func.sum(M.StockMove.qty), 0)).where(M.StockMove.item_id == o.item_id, M.StockMove.warehouse_id == o.warehouse_id)).one()
        if b - (o.boxes or 0) < -.001 or q - (o.qty or 0) < -.001: return "الكمية دي اتصرف منها — لو اتلغت رصيد الصنف هيبقى بالسالب"
    return _linked(s, model, o)


def verb(model, o):
    g = SPEC[model][0]
    if g == 3 and ((model in (M.Permit, M.Invoice) and o.status in ("مسودة", "مرفوض")) or model in (M.StockMove, M.SparePartMove, M.BankMove, M.Expense)): return "مسح"
    return VERB[g]


def _options(f):
    o = f.get("options")
    if not isinstance(o, str): return o
    if o == "SHIFTS": return SHIFTS
    from . import hr
    return list(getattr(hr, o, []) or [])


def _show(s, k, v):
    if k in _REF and v: return str(_REF[k](s, v) or v)
    if v is None: return ""
    if isinstance(v, bool): return "نعم" if v else "لا"
    if isinstance(v, float): return f"{v:,.3f}" if k in ("meters_per_box", "qty", "meters") and abs(v * 100 - round(v * 100)) > 1e-6 else f"{v:,.2f}"
    if isinstance(v, dt.datetime): return f"{v:%d/%m/%Y %H:%M}"
    if isinstance(v, dt.date): return f"{v:%d/%m/%Y}"
    if k == "status" and v in ("active", "suspended_temp", "suspended_final"): return {"active": "على رأس العمل", "suspended_temp": "موقوف مؤقتًا", "suspended_final": "موقوف نهائي"}[v]
    if k == "receiver_type": return {"B": "شركة (B)", "P": "شخص (P)", "F": "أجنبي (F)"}.get(v, str(v))
    return _CHANNEL.get(v, str(v)) if k in ("channel", "kind") else str(v)


def _pairs(s, o):
    out = []
    for c in o.__table__.columns:
        k = sa_inspect(type(o)).get_property_by_column(c).key
        if k in _HIDE and not (k == "item_id" and not hasattr(o, "code")) or k not in LABEL: continue
        v = getattr(o, k)
        if v in (None, "") or (isinstance(v, (int, float)) and not isinstance(v, bool) and v == 0 and k not in ("amount", "total")): continue
        out.append((LABEL[k], _show(s, k, v)))
    return out


# وارد لحسابات أخرى: بيانات اللي دفع محفوظة في extra — بتتعرض وتتعدّل زي أي خانة
_PAYER = [_f("payer", "الاسم"), _f("phone", "التليفون"), _f("nat", "رقم العميل / الرقم القومي"), _f("desc", "البيان", L)]


def _payer(o):
    """بيانات اللي دفع في وارد نقدي يدوي، أو None لو السجل مش كده."""
    if not isinstance(o, M.CashMove) or o.direction != "وارد": return None
    from . import custom_fields as cf
    x = cf.read(o); d = {k: str(x.get(k) or "") for k in ("payer", "phone", "nat", "desc")}
    if not d["payer"] and not d["desc"]: d["desc"] = o.reason or ""
    if not d["nat"]: d["nat"] = o.ref or ""
    return d


def _save_payer(o, values):
    """بيرجّع الفروق [(الخانة، قبل، بعد)] وبيظبط السبب والمرجع معاهم."""
    from . import custom_fields as cf
    old = _payer(o); new = {k: " ".join(str(values.get(k, old[k]) or "").split()) for k in old}; diff = [(f["label"], old[f["key"]], new[f["key"]]) for f in _PAYER if old[f["key"]] != new[f["key"]]]
    if not diff: return []
    if any(c.isalpha() for c in new["phone"]): raise ValueError("التليفون أرقام بس")
    if not new["payer"] and not new["desc"]: raise ValueError("اكتب الاسم أو البيان")
    o.reason = " — ".join(x for x in (new["payer"], new["desc"]) if x)[:120]; o.ref = new["nat"][:60]
    o.extra = cf.dump({**{k: v for k, v in cf.read(o).items() if k not in new}, **{k: v for k, v in new.items() if v}})
    return diff


def info(table, rid):
    """كل اللي الشاشة محتاجاه: العنوان، البيانات، السطور، الخانات، وليه التعديل أو المسح مقفول."""
    with db.session() as s:
        model, o = _get(s, table, rid); sec, kind, title = trash._info(s, o); lines, heads = [], []
        if model in _CHILD:
            ch, fk = _CHILD[model]; got = [dict(_pairs(s, x)) for x in s.scalars(select(ch).where(getattr(ch, fk) == rid).order_by(ch.id))]
            for g in got: heads += [h for h in g if h not in heads]
            lines = [[g.get(h, "") for h in heads] for g in got]
        elif model is M.Expense:
            rl = s.scalars(select(M.RoutingLine).where(M.RoutingLine.doc_type == "expense", M.RoutingLine.doc_id == rid).order_by(M.RoutingLine.sort)).all()
            if rl: heads = ["ح رئيسي", "ح فرعي", "المبلغ", "الخصم", "الصافي", "ملاحظات"]; lines = [[x.main_account, x.sub_account, f"{x.amount or 0:,.2f}", f"{x.discount or 0:,.2f}", f"{x.net or 0:,.2f}", x.notes or ""] for x in rl]
        elif model is M.Recipe:
            try: comp = json.loads(o.components or "[]")
            except ValueError: comp = []
            if comp: heads = ["كود الخامة", "الخامة", "النسبة %", "السعر"]; lines = [[x.get("code", ""), x.get("name", ""), x.get("pct", ""), x.get("price", "")] for x in comp]
        elif model is M.DesignCard:
            try: cl = json.loads(o.colors or "{}")
            except ValueError: cl = {}
            if cl: heads = ["اللون", "Gr/Mq"]; lines = [[k, v] for k, v in cl.items()]
        ed, rm = why_not_edit(s, model, o), why_not_remove(s, model, o)
        fields = []
        if not ed:
            for f in SPEC[model][1]:
                if _payer(o) is not None: break
                v = getattr(o, f["key"]); fields.append(dict(f, options=_options(f), value=v.isoformat()[:10] if isinstance(v, dt.date) else ("" if v is None else v)))
        pairs = _pairs(s, o); py = _payer(o)
        if py is not None:
            if not ed: fields = [dict(f, value=py[f["key"]]) for f in _PAYER]
            x = [(f["label"], py[f["key"]]) for f in _PAYER if py[f["key"]]]; i = next((n for n, p in enumerate(pairs) if p[0] == LABEL["reason"]), len(pairs)); pairs = pairs[:i] + x + [p for p in pairs[i:] if p[0] not in (LABEL["reason"], LABEL["ref"])]
        return dict(table=table, id=rid, kind=kind, section=sec, title=title, group=SPEC[model][0], pairs=pairs, heads=heads, lines=[[str(c) for c in l] for l in lines], fields=fields, no_edit=ed, no_remove=rm,
                    verb=verb(model, o), history=[dict(at=f"{a.at:%d/%m/%Y %H:%M}", user=a.username, details=a.details) for a in s.scalars(select(M.AuditLog).where(M.AuditLog.action == "تعديل سجل", M.AuditLog.target == f"{kind}: {title}"[:200]).order_by(M.AuditLog.id.desc()).limit(20))])


def _parse(f, v):
    k = f["kind"]
    if k == B: return v in (True, 1, "1", "true", "True", "on", "نعم")
    v = "" if v is None else str(v).strip()
    if k in (N, I):
        x = v.replace(",", "").replace("٬", "").translate(str.maketrans("٠١٢٣٤٥٦٧٨٩٫", "0123456789."))
        try: x = float(x or 0)
        except ValueError: raise ValueError(f"«{f['label']}» لازم رقم")
        if x != x or abs(x) > 1e13: raise ValueError(f"«{f['label']}» رقم مش مظبوط")
        if x < 0: raise ValueError(f"«{f['label']}» ماينفعش بالسالب")
        return int(x) if k == I else x
    if k == D:
        if not v: return None
        for fm in ("%Y-%m-%d", "%d/%m/%Y", "%d-%m-%Y"):
            try: return dt.datetime.strptime(v.strip()[:10], fm).date()
            except ValueError: pass
        raise ValueError(f"«{f['label']}» تاريخ مش مظبوط")
    return v


def update(table, rid, values, user_name=""):
    """تعديل السجل: بيتأكد من القواعد ويسجّل قبل/بعد. بيرجّع عدد الخانات اللي اتغيرت."""
    from . import audit
    with db.session() as s:
        model, o = _get(s, table, rid); no = why_not_edit(s, model, o)
        if no: raise ValueError(no)
        cols = {sa_inspect(model).get_property_by_column(c).key: c for c in model.__table__.columns}; py = _payer(o) is not None; diff = _save_payer(o, values) if py else []
        for f in [] if py else SPEC[model][1]:
            k = f["key"]
            if k not in values: continue
            v, old = _parse(f, values[k]), getattr(o, k); c = cols[k]
            if f["need"] and v in ("", None, 0, 0.0): raise ValueError(f"اكتب «{f['label']}»")
            if v is None and not c.nullable: raise ValueError(f"اكتب «{f['label']}»")
            if (isinstance(f["options"], list) or f["options"] == "PENALTY_KINDS") and v != old and v not in _options(f): raise ValueError(f"«{f['label']}» لازم يكون: " + " / ".join(_options(f)))
            if isinstance(v, str) and getattr(c.type, "length", None) and len(v) > c.type.length: raise ValueError(f"«{f['label']}» أطول من {c.type.length} حرف")
            if v == old or (v in ("", None) and old in ("", None)): continue
            if model is M.Employee and k in ("national_id", "mobile") and v:
                from . import hr
                with s.no_autoflush: v = hr.check_nid(v, rid, s) if k == "national_id" else hr.check_mobile(v)
            if (c.unique or (model in (M.Station, M.Recipe, M.DesignCard, M.Supplier) and k == "code")) and v and s.scalar(select(func.count()).select_from(model).where(getattr(model, k) == v, model.id != rid)): raise ValueError(f"«{f['label']}» «{v}» متسجّل لسجل تاني")
            diff.append((f["label"], _show(s, k, old), _show(s, k, v))); setattr(o, k, v)
        if not diff: return 0
        if model is M.EmployeeShiftDay: o.modified_by = user_name; o.modified_at = dt.datetime.now()
        if model is M.EmployeeShiftDay or model is M.EmployeeEffect: _same_day(s, model, o)
        _sec, kind, title = trash._info(s, o); tok = trash.USER.set(user_name) if user_name else None
        try: s.commit()
        finally:
            if tok: trash.USER.reset(tok)
    audit.log(user_name, "تعديل سجل", f"{kind}: {title}", " | ".join(f"{a}: «{b}» ← «{c}»" for a, b, c in diff))
    return len(diff)


def _same_day(s, model, o):
    with s.no_autoflush:
        if s.scalar(select(func.count(model.id)).where(model.employee_id == o.employee_id, model.date == o.date, model.id != o.id)): raise ValueError("الموظف متسجّل له سجل تاني في نفس اليوم")


def remove(table, rid, reason="", user_name=""):
    """مسح / إيقاف / إلغاء حسب نوع السجل — كله بينزل في «المحذوفات». بيرجّع اللي حصل."""
    from . import audit, collections as col, finance as fin, suppliers as sup, cycle as cy, services as sv, hr
    reason = (reason or "").strip()
    with db.session() as s:
        model, o = _get(s, table, rid); no = why_not_remove(s, model, o)
        if no: raise ValueError(no)
        v = verb(model, o); g = SPEC[model][0]; _sec, kind, title = trash._info(s, o); draft = getattr(o, "status", "") in ("مسودة", "مرفوض")
    if g == 3 and not draft and not reason: raise ValueError("اكتب السبب")
    tok = trash.USER.set(user_name) if user_name else None; tr = trash.REASON.set(reason)
    try:
        own = {M.Payment: lambda: col.cancel_payment(rid, reason, user_name), M.Expense: lambda: fin.expense_soft_delete(rid, reason, user_name), M.Purchase: lambda: sup.cancel_purchase(rid, reason, user_name),
               M.SupplierPayment: lambda: sup.cancel_supplier_payment(rid, reason, user_name), M.JournalEntry: lambda: fin.cancel_journal_entry(rid, reason, user_name), M.FixedAsset: lambda: fin.dispose_asset(rid, reason, user_name),
               M.Permit: lambda: cy.delete_permit(rid) if draft else cy.cancel_permit(rid, user_name), M.Delivery: lambda: cy.cancel_delivery(rid, user_name),
               M.Invoice: lambda: sv.delete_draft(rid) if draft else sv.set_status(rid, "ملغاة", user_name), M.Employee: lambda: hr.set_status(rid, "suspended_final", reason)}.get(model)
        if own:
            if own() == "closed": v = "إقفال الباقي"
        else:
            with db.session() as s:
                model, o = _get(s, table, rid)
                if model is M.CashMove: o.status = "ملغي"
                elif model is M.WithholdLine: o.status = "ملغي"; o.cancel_reason = reason[:200]
                elif model is M.BankMove:
                    c = s.scalar(select(M.CashMove).where(M.CashMove.number == o.cash_move_number)) if o.cash_move_number else None
                    if c: c.status = "ملغي"; c._no_trash = True
                    s.delete(o)
                elif g == 2: o.active = False
                else: s.delete(o)
                s.commit()
    finally:
        trash.REASON.reset(tr)
        if tok: trash.USER.reset(tok)
    audit.log(user_name, f"{v} سجل", f"{kind}: {title}", reason)
    return f"{v} ✓ — {kind}: {title}"


# ------------------------------------------------------------------ من رقم المستند للسجل (كشوف الحساب والأستاذ والتقارير)
_PREFIX = {"RC": M.Payment, "EX": M.Expense, "PU": M.Purchase, "SP": M.SupplierPayment, "JE": M.JournalEntry, "FA": M.FixedAsset, "CM": M.CashMove, "BK": M.BankMove, "BD": M.BankMove, "Pe": M.Permit, "De": M.Delivery, "CUST": M.Custody}


def by_number(no):
    """(الجدول، الرقم الداخلي) لأي رقم مستند، أو None."""
    no = str(no or "").strip()
    if not no or len(no) > 40: return None
    with db.session() as s:
        order = [M.Invoice, M.Payment, M.Expense, M.Purchase, M.SupplierPayment, M.JournalEntry, M.CashMove, M.BankMove, M.Permit, M.Delivery, M.FixedAsset, M.Custody]
        p = _PREFIX.get(no.split("-")[0]); order = ([p] if p else []) + [m for m in order if m is not p]
        for m in order:
            i = s.scalar(select(m.id).where(m.number == no).order_by(m.id.desc()).limit(1))
            if i: return m.__tablename__, i
        i = s.scalar(select(M.Delivery.id).where(M.Delivery.cp_number == no).limit(1))
        return ("deliveries", i) if i else None


def by_code(model, code):
    code = str(code or "").strip()
    if not code: return None
    with db.session() as s:
        i = s.scalar(select(model.id).where(model.code == code).limit(1))
        return (model.__tablename__, i) if i else None


# الشاشة → جدول السجل اللي في صفوفها (الرقم الداخلي id). اللي مش هنا: بيتعرف من رقم المستند أو الكود اللي في الصف.
_ITEMS = ["دليل أصناف المبيعات", "تعديل أسعار الأصناف", "دليل أصناف المبيعات (GS1)", "دليل أصناف التصدير", "الأرصدة والتكاليف الافتتاحية", "كارتة الصنف المالية (قطع غيار)", "دليل وتسعير الخامات", "كارتة صنف الخامات",
          "دليل وأرصدة أصناف الكرتون", "كارتة صنف المهمات والتعبئة", "دليل وتقييم أصناف الزيوت", "كارتة الصنف بالمتوسط"]
_PERMITS = ["تصاريح مبيعات آجل", "اعتماد تصاريح البيع المحلي", "توجيه إذن الصرف للمخزن", "تصاريح مبيعات نقدي", "توجيه إذن الصرف للمخزن (نقدي)", "تصاريح مبيعات التصدير", "إذون مخزن التصدير (CPS)"]
_DELIV = ["إذون تسليم مبيعات محلي", "إصدار إذن التسليم والفاتورة", "مراجعة إذون تسليم المبيعات آجل", "إصدار إذن التسليم والفاتورة نقدي", "مراجعة وفوترة النقدي", "مراجعة وفوترة التصدير", "مراجعة التصدير (المالية)", "اعتماد خروج الشحنات"]
_STOCK = ["تسعير أذونات الإضافة (قطع غيار)", "بيان تكلفة منصرف قطع الغيار", "تسعير أذونات الخامات", "تسعير أذونات إضافة الكرتون", "تسعير إضافة الأدوات والمطبوعات", "تسعير منصرف الكرتون والمهمات", "سجل أذونات وتوريدات المخزن", "تسعير أذونات الزيوت",
          "سجل أذون الإضافة والصرف (زيوت)", "أذونات منصرف التكاليف"]
_PURCH = ["مشتريات المواد الخام", "مشتريات قطع الغيار", "مشتريات الزيوت والمحروقات", "مشتريات التعبئة والتغليف", "مشتريات الصيانة والإصلاح", "مشتريات الكتابة والطباعة"]
BY_SCREEN = {**{x: "items" for x in _ITEMS}, **{x: "permits" for x in _PERMITS}, **{x: "deliveries" for x in _DELIV}, **{x: "stock_moves" for x in _STOCK}, **{x: "purchases" for x in _PURCH},
             "الوكلاء محلي (العملاء)": "customers", "الوكلاء تصدير (العملاء)": "customers", "فواتير المبيعات المحلية": "invoices", "المرتجعات": "invoices", "فواتير المبيعات النقدي": "invoices", "مرتجعات النقدي": "invoices", "فواتير التصدير": "invoices", "مرتجعات التصدير": "invoices", "سعر صرف العملة (الدولار)": "exchange_rates",
             "وارد الصندوق": "payments", "صادر الصندوق": "expenses", "توجيهات صادر الصندوق": "expenses", "الموافقة على تصاريح الصرف": "expenses", "الأصول الثابتة والإهلاك": "fixed_assets", "قيود اليومية": "journal_entries",
             "وارد الشيكات (أوراق القبض)": "payments", "الإيداعات البنكية (خزنة ← بنك)": "bank_moves", "سجل الموردين الموحّد": "suppliers", "دليل وحسابات الموردين": "suppliers",
             "معايير تكلفة التعبئة للمتر": "cost_bom", "حاسبة تكلفة المتر المربع": "cost_bom", "بطاقات الخلطات والمعايير": "recipes", "تسجيل خلط المبخور": "recipes", "سجل بطاقات التكلفة المحفوظة": "design_cards",
             "لوحة حصر الإنتاج التام": "production_runs", "حصر الرقابة الفنية": "production_runs", "استيراد شيت إكسيل الإنتاج": "production_runs",
             "دليل شؤون الموظفين": "employees", "تسجيل كروت الموظفين": "employees", "مراسلات الموظفين (QR)": "postal_letters", "إذن خروج وعودة": "employee_exits", "سجل الإنذارات والجزاءات": "warnings", "الشهادات والمستخرجات": "certificates",
             "ورديات الموظفين": "employee_shift_days", "الجزاءات والتلفيات": "penalty_entries", "عهد تكنولوجيا المعلومات": "it_custody", "العيادة والخدمات الطبية": "clinic_visits", "محطة الحضور (الكارت)": "card_swipes",
             "تسجيل التأخيرات": "employee_effects", "تسجيل الانصراف والخروج": "employee_effects", "مؤثرات الموظفين": "employee_effects", "حركة الموظفين والغياب": "employee_effects", "نسيان ضرب الكارت": "employee_effects", "تسجيل المؤثرات والجزاءات": "employee_effects",
             "المستخدمين والصلاحيات": "users", "شجرة التوجيه الحسابي": "account_nodes", "الرقابة والتدقيق": "audit_log", "سجل الحركات": "audit_log"}
# شاشات بيتعدّل ويتمسح منها كمان أنواع تانية بتظهر في نفس الجدول
ALSO = {"وارد الصندوق": ("cash_moves",), "يومية حركة الخزينة": ("payments", "expenses", "cash_moves", "supplier_payments"), "المقبوضات البنكية": ("payments", "cash_moves"), "وارد الصندوق - عملاء آجل": ("payments",), "كشف حساب الموردين": ("supplier_payments",),
        "صحيفة الإجازات ومطابقة الرصيد": ("leave_reconciles",), "الاستحقاقات": ("cashbox_receipts",), "استعلام المؤثرات": ("employee_effects",), "اليومية الشهرية للمشتريات": ("purchases",), "إقرار الخصم (نموذج 41)": ("purchases",), "الفواتير الإلكترونية": ("invoices",),
        "المخازن (كل المخازن)": ("stock_moves", "custodies", "equipment", "spare_suppliers", "contractors"), "إذون تسليم مبيعات محلي": ("permits",), "إذون مخزن التصدير (CPS)": ("deliveries",)}
_NUM_HEADS = ("رقم الإذن", "إذن التسليم", "إذن التسليم (De)", "رقم الإيصال", "رقم السند", "رقم القيد", "رقم التصريح", "رقم إذن العهدة", "المستند", "رقم الفاتورة", "الإذن", "رقم المستند", "رقم", "الرقم", "التصريح", "إذن المخزن", "إذن المخزن (CPS)", "CPS", "رقم المرتجع", "على")


def clean_head(h): return str(h or "").replace("▾", "").replace("🔽", "").replace("▼", "").strip()


_WH_TABS = ("مخزن الإنتاج التام", "مخزن التصدير", "مخزن قطع الغيار", "مخزن الكرتون", "مخزن مهمات التعبئة والتغليف", "مخزن المواد الخام", "مخزن الزيوت والشحومات")


def has_acts(screen):
    """الشاشة دي فيها سجلات بتتعدّل وتتمسح؟ (عشان شاشة الصلاحيات تعرض خانة تعديل ومسح جنبها)"""
    m = BY_TABLE.get(BY_SCREEN.get(screen, ""))
    return screen in _WH_TABS or screen in ALSO or (m is not None and SPEC[m][0] != 4)


def writable(screen, table):
    """السجل ده من سجلات الشاشة دي (يتعدّل ويتمسح منها) ولا ظاهر فيها للعرض بس؟"""
    return bool(table) and (BY_SCREEN.get(screen) == table or table in ALSO.get(screen, ()))


def _same_row(s, o, cells):
    """أمان: السجل اللي طلع بالرقم الداخلي هو فعلاً اللي مكتوب في الصف (رقمه أو كوده أو كود موظفه ظاهر فيه)."""
    seen = {c.lstrip("● ").strip() for c in cells}; ids = [str(getattr(o, k)) for k in ("number", "cp_number", "code", "username", "to_name") if getattr(o, k, None)]
    if getattr(o, "employee_id", None): ids += [e.code for e in [s.get(M.Employee, o.employee_id)] if e]
    if isinstance(o, (M.StockMove, M.PriceLog)) and o.item_id: ids = [i.code for i in [s.get(M.Item, o.item_id)] if i]
    if isinstance(o, (M.Customer, M.Supplier, M.AccountNode, M.Contractor, M.Equipment, M.SpareSupplier)): ids.append(o.name)
    if isinstance(o, M.StockMove): ids += [str(o.id), f"IN-{o.id}", f"OUT-{o.id}"] + ([o.ref_no] if o.ref_no else [])
    if isinstance(o, M.EmployeeEffect): ids += [f"{o.date:%d/%m/%Y}", f"{o.date:%Y-%m-%d}"]
    if isinstance(o, M.CostBom): ids.append(o.size)                                                    # مالهمش رقم ظاهر: لازم المقاس أو اليوم يبقوا هما هما
    if isinstance(o, (M.ProductionRun, M.ExchangeRate)) and o.date: ids += [f"{o.date:%d/%m/%Y}", f"{o.date:%Y-%m-%d}", f"{o.date:%m/%Y}", f"{o.date:%Y-%m}"]
    return not ids or any(i.strip() in seen for i in ids)


def resolve(screen, heads, cells, rid=None, table=""):
    """السجل اللي وراء الصف: (الجدول، id) أو None. rid = الرقم الداخلي لو الشاشة عارفاه."""
    if "طالب التعديل" in heads: return None                                              # تصاريح تعديل المرتب: اعتماد بس، مش ملف الموظف
    table = table or ("leave_reconciles" if "سجّل بواسطة" in heads and "العارضة" in heads else "cashbox_receipts" if "سبب الصرف" in heads and screen == "الاستحقاقات" else BY_SCREEN.get(screen, ""))      # سجل الإقرارات تحت صحيفة الإجازات
    if table and isinstance(rid, int) and not isinstance(rid, bool):
        with db.session() as s:
            o = s.get(BY_TABLE[table], rid)
            if o is not None and _same_row(s, o, [str(c or "").replace("\u200e", "").strip() for c in cells]): return table, rid
    row = {clean_head(h): str(c or "").replace("\u200e", "").strip() for h, c in zip(heads, cells)}
    for h in _NUM_HEADS:
        if row.get(h):
            r = by_number(row[h])
            if r: return r
    if row.get("كود الموظف") or "اسم الموظف" in row or ("القسم" in row and ("كود" in row or "الكود" in row)):
        r = by_code(M.Employee, row.get("كود الموظف") or row.get("كود") or row.get("الكود"))
        if r: return r
    for h in ("كود الصنف", "الكود", "كود", "الصنف"):
        if row.get(h):
            r = by_code(M.Item, row[h])
            if r: return r
    names = [(M.Customer, ("اسم العميل / الشركة", "العميل / الوكيل", "اسم العميل", "العميل", "الاسم")), (M.Supplier, ("اسم المورد الرسمي", "اسم الممول (المورد)", "المورد"))]
    with db.session() as s:
        for m, hs in names:
            for h in hs:
                if row.get(h):
                    i = s.scalar(select(m.id).where(m.name == row[h]).limit(1))
                    if i: return m.__tablename__, i
    return None


def catalog():
    """نفس القواعد كلها للسي شارب (assets/records.json) — python -m sales.records <الملف>."""
    kind = lambda c: "bool" if isinstance(c.type, Boolean) else "date" if isinstance(c.type, Date) else "stamp" if isinstance(c.type, M.DateTime) else "num" if isinstance(c.type, Float) else "int" if isinstance(c.type, Integer) else "text"
    prop = lambda m, c: sa_inspect(m).get_property_by_column(c).key
    out = {}
    for t, m in BY_TABLE.items():
        cols = m.__table__.columns; st = trash.STATES.get(m)
        out[t] = dict(group=SPEC[m][0], fields=[dict(f, options=_options(f), strict=isinstance(f["options"], list) or f["options"] == "PENALTY_KINDS", length=getattr(cols[f["key"]].type, "length", None) or 0, null=bool(cols[f["key"]].nullable),
                      unique=bool(cols[f["key"]].unique) or (m in (M.Station, M.Recipe, M.DesignCard, M.Supplier) and f["key"] == "code")) for f in SPEC[m][1]],
                      cols=[[c.name, kind(c)] for c in cols if c.name == prop(m, c)], state=dict(field=st[0], off=[str(int(x)) if isinstance(x, bool) else x for x in st[1]], mode=st[2]) if st else None)
    child = {k.__tablename__: [v[0].__tablename__, v[1], [[c.name, kind(c)] for c in v[0].__table__.columns]] for k, v in _CHILD.items()}
    from . import screen_perms as SP, services as sv
    perms = {}
    for k in [x[0] for x in sv.PERMS] if not isinstance(sv.PERMS, dict) else sv.PERMS:
        for scr in SP.screens_for_perms({k}): perms.setdefault(scr, []).append(k)
    nav = [[g, [x[1] for x in items if x[0] == "screen"]] for g, items in SP.nav_tree()]
    return dict(nav=nav, perms=perms, tables=out, child=child, label=LABEL, hide=sorted(_HIDE), by_screen=BY_SCREEN, also={k: list(v) for k, v in ALSO.items()}, heads=list(_NUM_HEADS), auto_moves=list(AUTO_MOVES), wh_tabs=list(_WH_TABS))


if __name__ == "__main__":
    import sys
    with open(sys.argv[1], "w", encoding="utf-8") as fh: json.dump(catalog(), fh, ensure_ascii=False, separators=(",", ":"))
