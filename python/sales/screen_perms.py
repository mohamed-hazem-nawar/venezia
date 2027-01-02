"""نظام صلاحيات على مستوى الشاشة — مبني أوتوماتيك من القايمة الرئيسية (NAV).
كل شاشة في القايمة = صلاحية مستقلة باسمها. المستخدم يتخزّن عنده قايمة الشاشات المسموح بيها.

انتقال آمن: الأدمن يشوف كل حاجة؛ والمستخدم اللي لسه مش متحوّل للنظام الجديد
(مفيش عنده أي شاشة مأشّرة) يفضل شغّال بصلاحياته القديمة (الـperms) لحد ما تتحفظ له الشاشات.
"""
from __future__ import annotations

# شاشات بتظهر للكل دايماً (مش محتاجة صلاحية) — نستبعدها من اختيار الصلاحيات
ALWAYS_ON = {"الرئيسية", "الملف الشخصي", "الرسائل والمحادثات"}

# شاشات فيها تابات داخلية = كل تاب يبقى صلاحية مستقلة (العنوان نفسه زي ما في الشاشة)
SCREEN_TABS = {
    "المخازن (كل المخازن)": ["مخزن الإنتاج التام", "مخزن التصدير", "مخزن قطع الغيار", "مخزن الكرتون",
                              "مخزن مهمات التعبئة والتغليف", "مخزن المواد الخام", "مخزن الزيوت والشحومات"],
}


def nav_tree():
    """[(اسم القسم, [("screen"/"__sub__", العنوان), ...]), ...] — مبنية من NAV.
    الشاشة اللي ليها تابات (SCREEN_TABS) بتتعرض كعنوان فرعي + كل تاب صلاحية لوحده."""
    from .ui import main_window as M
    out = []
    for head, entries in M.NAV:
        if not head:
            continue
        items = []
        for e in entries:
            if e[0] == "::sub":
                items.append(("__sub__", e[1]))
                for c in e[3]:
                    if c[0] not in ALWAYS_ON:
                        items.append(("screen", c[0]))
            elif e[0] in SCREEN_TABS:
                items.append(("__sub__", e[0]))
                for tab in SCREEN_TABS[e[0]]:
                    items.append(("screen", tab))
            elif e[0] not in ALWAYS_ON:
                items.append(("screen", e[0]))
        if any(k == "screen" for k, _ in items):
            out.append((head, items))
    return out


def parent_has_visible_tab(user, parent, legacy):
    """لشاشة فيها تابات: هل يشوفها (أي تاب متاح له)؟ None لو مش شاشة تابات."""
    tabs = SCREEN_TABS.get(parent)
    if tabs is None:
        return None
    if getattr(user, "is_admin", False):
        return True
    sp = parse(getattr(user, "screen_perms", "") or "")
    if sp:
        return any(t in sp for t in tabs)
    return bool(legacy)


def visible_tabs(user, parent, legacy_all=True):
    """التابات اللي المستخدم يشوفها جوه شاشة فيها تابات."""
    tabs = SCREEN_TABS.get(parent, [])
    if getattr(user, "is_admin", False):
        return set(tabs)
    sp = parse(getattr(user, "screen_perms", "") or "")
    if sp:
        return {t for t in tabs if t in sp}
    return set(tabs) if legacy_all else set()


def all_screens():
    """كل أسماء الشاشات اللي ليها صلاحية."""
    res = []
    for _, items in nav_tree():
        for kind, title in items:
            if kind == "screen":
                res.append(title)
    return res


# مفتاح الصلاحية = عنوان الشاشة نفسه (بنخزّنهم مفصولين بـ "|" في حقل screen_perms)
SEP = "|"

# ===== صلاحيات العمليات لكل شاشة (مصفوفة الصلاحيات: عرض/إضافة/تعديل/حذف/طباعة) =====
# التخزين متوافق مع القديم: "الشاشة" لوحدها = كل العمليات مسموحة (السلوك القديم).
# ولو متحكّم في العمليات: "الشاشة§vaedp" حيث الحروف = v عرض · a إضافة · e تعديل · d حذف · p طباعة.
OPSEP = "§"
OPS = ("view", "add", "edit", "delete", "print")
OP_CODE = {"view": "v", "add": "a", "edit": "e", "delete": "d", "print": "p"}
OP_LABEL = {"view": "عرض", "add": "إضافة", "edit": "تعديل", "delete": "حذف", "print": "طباعة"}
_CODE_OP = {c: o for o, c in OP_CODE.items()}
ALL_OPS = frozenset(OPS)


def _split_entry(entry: str):
    """يرجّع (اسم الشاشة, set(العمليات)) — بدون لاحقة = كل العمليات."""
    if OPSEP in entry:
        title, codes = entry.split(OPSEP, 1)
        ops = {_CODE_OP[c] for c in codes if c in _CODE_OP}
        return title, ops
    return entry, set(ALL_OPS)


def parse(screens_str: str) -> set:
    """مجموعة أسماء الشاشات المرئية (متوافق مع القديم — يتجاهل لاحقة العمليات)."""
    return {_split_entry(x)[0] for x in (screens_str or "").split(SEP) if x}


def parse_ops(screens_str: str) -> dict:
    """خريطة: اسم الشاشة → set(العمليات المسموحة). شاشة بدون لاحقة = كل العمليات."""
    out = {}
    for x in (screens_str or "").split(SEP):
        if not x:
            continue
        title, ops = _split_entry(x)
        out[title] = ops
    return out


def dump(screens) -> str:
    """يقبل set(أسماء شاشات) [توافق قديم = كل العمليات] أو dict(شاشة→set عمليات)."""
    if isinstance(screens, dict):
        parts = []
        for title in sorted(screens):
            ops = screens[title]
            if not ops:
                continue
            if set(ops) >= ALL_OPS:
                parts.append(title)                                  # كل العمليات = بدون لاحقة
            else:
                codes = "".join(OP_CODE[o] for o in OPS if o in ops)
                parts.append(f"{title}{OPSEP}{codes}")
        return SEP.join(parts)
    return SEP.join(sorted(screens))


def can_op(user, screen_title: str, op: str, legacy_allowed: bool = True) -> bool:
    """هل المستخدم مسموح له بالعملية (op) على الشاشة؟
    - الأدمن: كل حاجة. - لازم يشوف الشاشة الأول (can_see). - الشاشة دايمة الظهور: كل العمليات.
    - عنده مصفوفة جديدة: العملية لازم تكون ضمن عمليات الشاشة. - قديم (مفيش مصفوفة): legacy_allowed."""
    if getattr(user, "is_admin", False):
        return True
    if screen_title in ALWAYS_ON:
        return True
    sp = getattr(user, "screen_perms", "") or ""
    if not parse(sp):
        return bool(legacy_allowed)                                 # مستخدم قديم
    if screen_title not in parse(sp):
        return False                                                # مش شايف الشاشة أصلاً
    return op in parse_ops(sp).get(screen_title, ALL_OPS)


def can_see(user, screen_title: str, legacy_allowed: bool) -> bool:
    """هل المستخدم يشوف الشاشة؟
    - الأدمن: كل حاجة.
    - الشاشة دايمة الظهور: آه.
    - عنده قايمة شاشات جديدة: بالقايمة دي بس.
    - لسه متحوّلش (مفيش قايمة): نرجع لصلاحيته القديمة (legacy_allowed).
    """
    if getattr(user, "is_admin", False):
        return True
    if screen_title in ALWAYS_ON:
        return True
    sp = parse(getattr(user, "screen_perms", "") or "")
    if sp:
        return screen_title in sp
    return bool(legacy_allowed)
# خريطة: شاشة → صلاحيات الإجراءات اللي بتفتحها (مستخرجة أوتوماتيك من allowed في main_window)
SCREEN_REQ = {
    'تعديل أسعار الأصناف': ('price_bulk',),
    'تصاريح مبيعات آجل': ('permits', 'permit_approve', 'warehouse_issue', 'inv_view'),
    'إنشاء تصريح آجل': ('permits',),
    'اعتماد تصاريح البيع المحلي': ('permit_approve',),
    'توجيه إذن الصرف للمخزن': ('permits', 'warehouse_issue'),
    'توجيه إذن الصرف للمخزن (نقدي)': ('cash_sales', 'warehouse_issue'),
    'إذون تسليم مبيعات محلي': ('warehouse_issue',),
    'استعلام منصرف الأصناف بإذون': ('inquiry', 'reports', 'warehouse_issue'),
    'مراجعة إذون تسليم المبيعات آجل': ('delivery_review', 'invoice_issue'),
    'التحصيل من العملاء': ('collections', 'collections_cancel', 'reports'),
    'شجرة التوجيه الحسابي': ('cashbox', 'expenses', 'settings'),
    'وارد الصندوق': ('collections', 'collections_cancel', 'reports'),
    'صادر الصندوق': ('expenses', 'reports'),
    'توجيهات صادر الصندوق': ('expenses', 'reports'),
    'الموافقة على تصاريح الصرف': ('expense_approve',),
    'الرقابة والتدقيق': ('cashbox', 'expenses', 'reports'),
    'يومية حركة الخزينة': ('cashbox', 'reports'),
    'وارد الشيكات (أوراق القبض)': ('checks', 'collections', 'reports'),
    'المقبوضات البنكية': ('collections', 'reports'),
    'الإيداعات البنكية (خزنة ← بنك)': ('finance', 'collections', 'reports'),
    'حسابات العملاء وكشف الحركات': ('collections', 'reports'),
    'كشف حساب العملاء': ('collections', 'reports', 'inv_view'),
    'كشف حساب الموردين': ('purchases', 'reports'),
    'حساب المبيعات': ('reports', 'inv_view'),
    'حساب مسحوبات العملاء': ('collections', 'reports'),
    'الأستاذ العام': ('cashbox', 'expenses', 'reports'),
    'ميزان المراجعة': ('cashbox', 'expenses', 'reports'),
    'قائمة الدخل': ('reports',),
    'المركز المالي': ('reports',),
    'الأصول الثابتة والإهلاك': ('cashbox', 'expenses', 'reports'),
    'قيود اليومية': ('cashbox', 'expenses'),
    'تسعير أذونات الإضافة (قطع غيار)': ('cashbox', 'expenses', 'reports'),
    'بيان تكلفة منصرف قطع الغيار': ('cashbox', 'expenses', 'reports'),
    'كارتة الصنف المالية (قطع غيار)': ('cashbox', 'expenses', 'reports'),
    'الأرصدة والتكاليف الافتتاحية': ('cashbox', 'expenses', 'reports'),
    'دليل وتسعير الخامات': ('cashbox', 'expenses', 'reports'),
    'كارتة صنف الخامات': ('cashbox', 'expenses', 'reports'),
    'حاسبة تكلفة المتر المربع': ('cashbox', 'expenses', 'reports'),
    'بطاقات الخلطات والمعايير': ('cashbox', 'expenses', 'reports'),
    'سجل بطاقات التكلفة المحفوظة': ('cashbox', 'expenses', 'reports'),
    'تسعير أذونات الخامات': ('cashbox', 'expenses', 'reports'),
    'تسعير أذونات إضافة الكرتون': ('cashbox', 'expenses', 'reports'),
    'تسعير إضافة الأدوات والمطبوعات': ('cashbox', 'expenses', 'reports'),
    'تسعير منصرف الكرتون والمهمات': ('cashbox', 'expenses', 'reports'),
    'دليل وأرصدة أصناف الكرتون': ('cashbox', 'expenses', 'reports'),
    'سجل أذونات وتوريدات المخزن': ('cashbox', 'expenses', 'reports'),
    'كارتة صنف المهمات والتعبئة': ('cashbox', 'expenses', 'reports'),
    'معايير تكلفة التعبئة للمتر': ('cashbox', 'expenses', 'reports'),
    'دليل وتقييم أصناف الزيوت': ('cashbox', 'expenses', 'reports'),
    'سجل أذون الإضافة والصرف (زيوت)': ('cashbox', 'expenses', 'reports'),
    'كارتة الصنف بالمتوسط': ('cashbox', 'expenses', 'reports'),
    'مجمع تكاليف الأقسام': ('cashbox', 'expenses', 'reports'),
    'تسعير أذونات الزيوت': ('cashbox', 'expenses', 'reports'),
    'لوحة حصر الإنتاج التام': ('cashbox', 'expenses', 'reports'),
    'حصر الرقابة الفنية': ('cashbox', 'expenses', 'reports'),
    'تسجيل خلط المبخور': ('cashbox', 'expenses', 'reports'),
    'مطابقة إضافات المخزن (CPS)': ('cashbox', 'expenses', 'reports'),
    'كارتة تكلفة المتر المربع': ('cashbox', 'expenses', 'reports'),
    'استيراد شيت إكسيل الإنتاج': ('cashbox', 'expenses', 'reports'),
    'أذونات منصرف التكاليف': ('cashbox', 'expenses', 'reports'),
    'سجل رقابة وتدقيق التكاليف': ('cashbox', 'expenses', 'reports'),
    'وارد الصندوق - عملاء آجل': ('cashbox', 'collections', 'reports'),
    'سجل الموردين الموحّد': ('reports', 'settings'),
    'دليل وحسابات الموردين': ('reports', 'settings'),
    'مشتريات المواد الخام': ('reports', 'settings'),
    'مشتريات قطع الغيار': ('reports', 'settings'),
    'مشتريات الزيوت والمحروقات': ('reports', 'settings'),
    'مشتريات التعبئة والتغليف': ('reports', 'settings'),
    'مشتريات الصيانة والإصلاح': ('reports', 'settings'),
    'مشتريات الكتابة والطباعة': ('reports', 'settings'),
    'اليومية الشهرية للمشتريات': ('reports', 'settings'),
    'إقرار الخصم (نموذج 41)': ('reports', 'settings'),
    'تصاريح مبيعات نقدي': ('cash_sales',),
    'إنشاء تصريح نقدي': ('cash_sales',),
    'مراجعة وفوترة النقدي': ('cash_sales', 'delivery_review', 'invoice_issue'),
    'إصدار إذن التسليم والفاتورة': ('permits', 'invoice_issue'),
    'إصدار إذن التسليم والفاتورة نقدي': ('cash_sales', 'invoice_issue'),
    'الوكلاء تصدير (العملاء)': ('export_sales', 'customers'),
    'دليل أصناف التصدير': ('export_sales', 'items'),
    'إذون مخزن التصدير (CPS)': ('export_sales', 'warehouse_issue'),
    'مراجعة وفوترة التصدير': ('export_sales', 'invoice_issue'),
    'مراجعة التصدير (المالية)': ('delivery_review',),
    'تصاريح مبيعات التصدير': ('export_sales',),
    'إنشاء تصريح تصدير': ('export_sales',),
    'سعر صرف العملة (الدولار)': ('export_sales', 'exchange_rate'),
    'قائمة أسعار التصدير': ('export_sales', 'exchange_rate'),
    'صرف وتسليم المبيعات': ('warehouse_issue',),
    'تحويل بين المخازن': ('warehouse_issue', 'warehouses', 'transfer_request'),
    'إدارة المخازن': ('warehouses',),
    'طلبات الشراء': ('warehouses', 'reports', 'settings'),
    'ملف ضريبة المرتبات': ('settings', 'reports'),
    'اعتماد خروج الشحنات': ('security_gate',),
    'بيان دخول الموظفين (حضور)': ('security_gate', 'hr', 'reports', 'settings'),
    'ضبط ماكينة الحضور والانصراف': ('security_gate', 'settings'),
    'بيان منصرف مكتب أمن البوابة': ('security_gate', 'reports', 'settings'),
    'سيارات التصدير بالدول (خروج)': ('security_gate', 'reports', 'settings'),
    'دليل شؤون الموظفين': ('hr', 'reports', 'settings'),
    'تحليل التسكين (داش بورد)': ('hr', 'reports', 'settings'),
    'لوحة التنبيهات': ('hr', 'reports', 'settings'),
    'سجل الإنذارات والجزاءات': ('hr', 'settings'),
    'الشهادات والمستخرجات': ('hr', 'settings'),
    'كشوف وبطاقات': ('hr', 'settings'),
    'تسجيل كروت الموظفين': ('hr', 'settings'),
    'محطة الحضور (الكارت)': ('hr', 'security_gate', 'settings'),
    'نسيان ضرب الكارت': ('hr', 'security_gate', 'reports', 'settings'),
    'من بالداخل الآن': ('hr', 'security_gate', 'reports', 'settings'),
    'سجل التدقيق': ('hr', 'reports', 'settings'),
    'مؤثرات الموظفين': ('hr', 'reports', 'settings'),
    'تسجيل المؤثرات والجزاءات': ('hr', 'settings'),
    'إحصائيات المؤثرات': ('hr', 'reports', 'settings'),
    'استعلام المؤثرات': ('hr', 'reports', 'settings'),
    'حركة الموظفين والغياب': ('hr', 'settings'),
    'تسجيل التأخيرات': ('hr', 'settings'),
    'تسجيل الانصراف والخروج': ('hr', 'security_gate', 'settings'),
    'إذن خروج وعودة': ('hr', 'settings'),
    'أرصدة إجازات الموظفين': ('hr', 'reports', 'settings'),
    'صحيفة الإجازات ومطابقة الرصيد': ('hr', 'reports', 'settings'),
    'ورديات الموظفين': ('hr', 'settings'),
    'التقرير الشامل': ('hr', 'reports', 'settings'),
    'مراسلات الموظفين (QR)': ('hr', 'settings'),
    'عهد تكنولوجيا المعلومات': ('hr', 'settings'),
    'العيادة والخدمات الطبية': ('hr', 'settings'),
    'الاستحقاقات': ('settings',),
    'الجزاءات والتلفيات': ('settings',),
    'التميز الشهري': ('settings',),
}

# شاشات خاصة: True=للكل، 'sview'=أي صلاحية مبيعات، 'inv_ok'=عرض/تعديل فواتير
SCREEN_SPECIAL = {
    'الرئيسية': 'all',
    'دليل أصناف المبيعات': 'sales',
    'دليل أصناف المبيعات (GS1)': 'sales',
    'الوكلاء محلي (العملاء)': 'sales',
    'فواتير المبيعات المحلية': 'inv',
    'المرتجعات': 'inv',
    'المخازن (كل المخازن)': 'all',
    'الفواتير الإلكترونية': 'inv',
    'لوحة المدير': ('reports',),
    'الرسائل والمحادثات': 'all',
    'الملف الشخصي': 'all',
    'التقارير': ('reports',),
    'حسابات الضرائب': ('settings',),
    'المستخدمين والصلاحيات': ('users',),
    'استعلام منصرف الأصناف نقدي': ('cash_sales', 'reports', 'warehouse_issue'),
    'استعلام منصرف الأصناف تصدير': ('export_sales', 'reports', 'warehouse_issue'),
    'بيان المبيعات': ('permits', 'reports'),
    'بيان مبيعات النقدي': ('cash_sales', 'reports'),
    'بيان مبيعات التصدير': ('export_sales', 'reports'),
    'فواتير المبيعات النقدي': ('cash_sales', 'reports', 'invoice_issue'),
    'فواتير التصدير': ('export_sales', 'reports', 'invoice_issue'),
    'مرتجعات النقدي': ('cash_sales', 'reports', 'delivery_review'),
    'مرتجعات التصدير': ('export_sales', 'reports', 'delivery_review'),
    'تسجيل عودة إذون الخروج': ('security_gate', 'settings'),
    'تكلفة وربحية الأصناف': ('see_cost',),
    'الحقول الإضافية': ('settings',),
    'المحذوفات': ('trash_view', 'trash_restore'),
    'الإعدادات': ('settings',),
}

# صلاحيات المبيعات (لتحديد شاشات 'sales' الخاصة)
_SALES_PERMS = {"inv_view", "inv_edit", "permits", "permit_approve", "cash_sales", "export_sales",
                "invoice_issue", "delivery_review", "warehouse_issue", "price_bulk", "reports"}


def role_screens(role):
    """شاشات الدور الجاهز: شاشات قسمه بس."""
    from .security import ROLE_BUNDLES, ROLE_CYCLES
    own = {t for head, items in nav_tree() if head in ROLE_CYCLES.get(role, ()) for k, t in items if k == "screen"}
    return own & screens_for_perms(set(ROLE_BUNDLES.get(role, [])))


def screens_for_perms(perms, is_admin=False):
    """الشاشات اللي مستخدم بصلاحيات الإجراءات دي (perms) يشوفها افتراضياً —
    عشان اختيار الدور يأشّر شاشاته، ولرجوع المستخدم القديم. الأدمن = كل الشاشات."""
    pset = set(perms or [])
    out = set()
    for title in all_screens():
        req = SCREEN_REQ.get(title)
        sp = SCREEN_SPECIAL.get(title)
        ok = is_admin
        if not ok and req:
            ok = any(p in pset for p in req)
        if not ok and sp is not None:
            if sp == "all":
                ok = True
            elif sp == "sales":
                ok = bool(pset & _SALES_PERMS)
            elif sp == "inv":
                ok = ("inv_view" in pset) or ("inv_edit" in pset)
            elif isinstance(sp, tuple):
                ok = any(p in pset for p in sp)
        if ok:
            out.add(title)
    return out


# تابات المخازن = عامة افتراضياً (زي شاشة «المخازن (كل المخازن)» الأصلية اللي كانت للكل)
for _t in SCREEN_TABS.get("المخازن (كل المخازن)", []):
    SCREEN_SPECIAL.setdefault(_t, "all")
