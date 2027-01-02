import hashlib, hmac, os

PERMS = {
    "items": "الأصناف (تعديل واستيراد)",
    "customers": "العملاء (تعديل واستيراد)",
    "warehouses": "المخازن",
    "inv_view": "عرض الفواتير",
    "inv_edit": "إنشاء وتعديل الفواتير",
    "inv_cancel": "إلغاء الفواتير",
    "manual_invoice": "فاتورة مبيعات كاملة بدون دورة مستندية — صلاحية خاصة",
    "price_edit": "تعديل سعر الصنف داخل الفاتورة",
    "reports": "التقارير",
    "permits": "تصاريح البيع (المبيعات): إنشاء وتعديل",
    "permit_approve": "اعتماد تصاريح البيع (الحسابات)",
    "warehouse_issue": "إذون المخزن والتسليم (المخزن)",
    "transfer_request": "تحويل المخازن (التصدير): تسجيل الطلب — مسؤول المخزن",
    "transfer_ok_local": "تحويل المخازن (التصدير): موافقة المبيعات المحلية",
    "transfer_ok_export": "تحويل المخازن (التصدير): موافقة مبيعات التصدير",
    "security_gate": "بوابة الأمن: خروج العربيات",
    "delivery_review": "مراجعة إذون التسليم",
    "invoice_issue": "إصدار فواتير إذون التسليم",
    "price_bulk": "تعديل أسعار الأصناف (جماعي)",
    "inquiry": "استعلام منصرف الأصناف",
    "cash_sales": "المبيعات النقدية",
    "export_sales": "مبيعات التصدير",
    "exchange_rate": "سعر الدولار الشهري وأسعار التصدير",
    "eta_send_local": "إرسال فواتير المبيعات المحلي للضرائب",
    "eta_send_export": "إرسال فواتير التصدير للضرائب",
    "eta_live": "الإرسال الفعلي للضرائب (مش تجريبي)",
    "excel_import": "استيراد ملفات Excel (محتاج باسورد الاستيراد كمان)",
    "collections": "التحصيل من العملاء (تسجيل إيصالات)",
    "checks": "متابعة الشيكات (تحصيل/ارتداد)",
    "cashbox": "الخزنة (إيداع/سحب كاش)",
    "expenses": "المصروفات",
    "expense_approve": "اعتماد سند الصرف (صادر الصندوق) — اللي عنده الصلاحية دي بس هو اللي يعتمد الصرف",
    "see_cost": "رؤية التكلفة والأرباح",
    "cost_edit": "تعديل وتسعير أصناف التكاليف واستيرادها (قسم التكاليف بس) — تعديل السعر والحفظ والاستيراد",
    "collections_cancel": "إلغاء إيصال تحصيل",
    "credit_override": "اعتماد تصريح بيعدّي حد ائتمان العميل",
    "users": "إدارة المستخدمين",
    "settings": "الإعدادات والنسخ الاحتياطي",
    "hr": "الشؤون الإدارية والعيادة وعهد IT (الشاشات بتتحدد من التاب الأول)",
    "trash_view": "المحذوفات: عرض ومعاينة",
    "trash_restore": "المحذوفات: استرجاع أي حاجة اتمسحت أو اتلغت أو اتوقفت",
    "edit_records": "تعديل السجلات الموجودة (التعديل فوق أي سجل متحفوظ)",
}

# الصلاحيات مجمّعة حسب القسم — عشان تظهر مرتّبة في شاشة المستخدم بدل قايمة واحدة طويلة
# كل صلاحية في مجموعة واحدة بس
PERM_GROUPS = [
    ("المبيعات", ["items", "customers", "permits", "inv_view", "inv_edit", "inv_cancel",
                   "manual_invoice", "price_edit", "cash_sales", "export_sales", "credit_override", "inquiry"]),
    ("المالية والحسابات", ["permit_approve", "collections", "collections_cancel", "checks",
                            "cashbox", "expenses", "expense_approve", "see_cost", "reports", "exchange_rate"]),
    ("المخازن والتسليم", ["warehouses", "warehouse_issue", "delivery_review", "transfer_request", "transfer_ok_local", "transfer_ok_export"]),
    ("التكاليف الصناعية", ["cost_edit"]),
    ("الشؤون والعيادة والعهد", ["hr"]),
    ("الأمن والبوابة", ["security_gate"]),
    ("الفواتير الإلكترونية والضرائب", ["invoice_issue", "eta_send_local", "eta_send_export", "eta_live", "excel_import", "price_bulk"]),
    ("إدارة النظام", ["users", "settings", "edit_records", "trash_view", "trash_restore"]),
]

# الأدوار الوظيفية الجاهزة — تختار الدور فتتعلّم صلاحياته أوتوماتيك (وتقدر تعدّل بعدها)
# "__admin__" = مدير بكل الصلاحيات
ROLE_BUNDLES = {
    "— بدون (أحدد يدوي) —": [],
    "مبيعات محلي": ["items", "customers", "permits", "inv_view", "inv_edit", "price_edit", "inquiry", "transfer_ok_local"],
    "مبيعات نقدي": ["items", "customers", "cash_sales", "price_edit"],
    "مبيعات تصدير": ["items", "customers", "permits", "inv_view", "inv_edit", "export_sales", "exchange_rate", "inquiry", "transfer_ok_export"],
    "الحسابات والمالية": ["permit_approve", "collections", "collections_cancel", "checks", "cashbox",
                           "expenses", "expense_approve", "see_cost", "reports", "inv_view", "credit_override"],
    "المخازن والتسليم": ["warehouses", "warehouse_issue", "delivery_review", "inv_view", "transfer_request"],
    "قسم التكاليف": ["cost_edit", "see_cost", "cashbox", "expenses", "reports"],
    "الشؤون الإدارية": ["hr"],
    "العيادة والخدمات الطبية": ["hr"],
    "عهد تكنولوجيا المعلومات": ["hr"],
    "أمن البوابة": ["security_gate"],
    "الفواتير الإلكترونية / الضرائب": ["invoice_issue", "eta_send_local", "eta_send_export", "eta_live", "excel_import", "inv_view"],
    "التسعير": ["price_bulk", "price_edit", "items", "inquiry"],
    "مدير نظام (كل الصلاحيات)": ["__admin__"],
}

# شاشات كل دور = شاشات قسمه بس؛ أي شاشة زيادة المدير بيعلّمها بإيده
ROLE_CYCLES = {
    "مبيعات محلي": ["المبيعات المحلية"],
    "مبيعات نقدي": ["المبيعات النقدية"],
    "مبيعات تصدير": ["مبيعات التصدير"],
    "الحسابات والمالية": ["الإدارة المالية والحسابات"],
    "المخازن والتسليم": ["المخازن"],
    "قسم التكاليف": ["التكاليف"],
    "الشؤون الإدارية": ["الشؤون الإدارية"],
    "العيادة والخدمات الطبية": ["العيادة والخدمات الطبية"],
    "عهد تكنولوجيا المعلومات": ["عهد تكنولوجيا المعلومات"],
    "أمن البوابة": ["مكتب الأمن"],
    "الفواتير الإلكترونية / الضرائب": ["الضرائب"],
    "التسعير": ["المبيعات المحلية"],
}

ITERATIONS = 200_000


def hash_password(pw: str) -> str:
    salt = os.urandom(16)
    h = hashlib.pbkdf2_hmac("sha256", pw.encode("utf-8"), salt, ITERATIONS)
    return f"pbkdf2${ITERATIONS}${salt.hex()}${h.hex()}"


def check_password(pw: str, stored: str) -> bool:
    try:
        _, it, salt, h = stored.split("$")
        calc = hashlib.pbkdf2_hmac("sha256", pw.encode("utf-8"), bytes.fromhex(salt), int(it))
        return hmac.compare_digest(calc.hex(), h)
    except Exception:
        return False
