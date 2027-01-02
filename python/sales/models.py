"""جداول قاعدة البيانات (SQLAlchemy — نفس الكود شغال على SQLite وSQL Server).
كل النصوص Unicode (NVARCHAR على SQL Server) عشان العربي يتخزن صح."""
from __future__ import annotations
import datetime as dt
from sqlalchemy import Unicode as String, UnicodeText, Integer, Float, Boolean, Date, DateTime, ForeignKey, UniqueConstraint
from sqlalchemy.dialects import mssql

# نص طويل: NVARCHAR(max) على SQL Server (مش NTEXT القديم)
Text = UnicodeText().with_variant(mssql.NVARCHAR(None), "mssql")
from sqlalchemy.orm import DeclarativeBase, Mapped, mapped_column, relationship


class Base(DeclarativeBase):
    pass


class Setting(Base):
    __tablename__ = "settings"
    key: Mapped[str] = mapped_column(String(80), primary_key=True)
    value: Mapped[str] = mapped_column(Text, default="")


class User(Base):
    __tablename__ = "users"
    id: Mapped[int] = mapped_column(primary_key=True)
    username: Mapped[str] = mapped_column(String(60), unique=True)
    full_name: Mapped[str] = mapped_column(String(120), default="")
    pw_hash: Mapped[str] = mapped_column(String(200))
    is_admin: Mapped[bool] = mapped_column(Boolean, default=False)
    perms: Mapped[str] = mapped_column(Text, default="")          # صلاحيات الإجراءات (قديمة) — مفصولة بفاصلة
    screen_perms: Mapped[str] = mapped_column(Text, default="")    # الشاشات اللي يشوفها (نظام القايمة) — مفصولة بـ |
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    review_shifts: Mapped[str] = mapped_column(String(10), default="")   # صلاحية المراجعة في ورديات معيّنة بس: "2" أو "2,3" — فاضي = أي وقت
    email: Mapped[str] = mapped_column(String(120), default="")          # الإيميل (للملف الشخصي)
    job_title: Mapped[str] = mapped_column(String(120), default="")      # المسمى الوظيفي
    inv_scope: Mapped[str] = mapped_column(String(10), default="both")   # صلاحية الفواتير: local / export / both
    photo: Mapped[str] = mapped_column(Text, default="")                 # صورة الملف الشخصي (Base64 PNG)


class Warehouse(Base):
    __tablename__ = "warehouses"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(120), unique=True)
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    # نوع المخزن: finished=الإنتاج التام، spare=قطع الغيار، carton=الكرتون، packaging=مهمات التعبئة، raw=المواد الخام، oils=الزيوت والشحومات
    kind: Mapped[str] = mapped_column(String(20), default="")
    sort: Mapped[int] = mapped_column(Integer, default=0)


class Customer(Base):
    __tablename__ = "customers"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(200), index=True)
    tax_id: Mapped[str] = mapped_column(String(40), default="")
    receiver_type: Mapped[str] = mapped_column(String(2), default="P")   # B شركة / P شخص / F أجنبي
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    governorate: Mapped[str] = mapped_column(String(60), default="")
    address: Mapped[str] = mapped_column(String(300), default="")
    phone: Mapped[str] = mapped_column(String(60), default="")
    notes: Mapped[str] = mapped_column(String(300), default="")
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    credit_limit: Mapped[float] = mapped_column(Float, default=0)              # حد الائتمان (0 = مفيش حد)
    nickname: Mapped[str] = mapped_column(String(120), default="")            # اسم الشهرة
    old_code: Mapped[str] = mapped_column(String(30), default="")             # الكود في النظام القديم
    since: Mapped[str] = mapped_column(String(10), default="")                # عميل من سنة ...
    kind: Mapped[str] = mapped_column(String(10), default="local", index=True)  # local محلي / export وكيل تصدير
    country: Mapped[str] = mapped_column(String(60), default="")              # الدولة (للتصدير)
    country_code: Mapped[str] = mapped_column(String(4), default="")          # كود الدولة ISO


class Item(Base):
    __tablename__ = "items"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), unique=True, index=True)
    gs1: Mapped[str] = mapped_column(String(20), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    size: Mapped[str] = mapped_column(String(30), default="")
    category: Mapped[str] = mapped_column(String(60), default="")       # الفئة العامة
    kind: Mapped[str] = mapped_column(String(30), default="")           # النوع: ارضيات/حوائط/ديكور
    sorting: Mapped[str] = mapped_column(String(20), default="")        # الفرز
    pricing_spec: Mapped[str] = mapped_column(String(80), default="")
    color: Mapped[str] = mapped_column(String(60), default="")
    tiles_per_box: Mapped[float] = mapped_column(Float, default=0)
    meters_per_box: Mapped[float] = mapped_column(Float, default=0)
    price: Mapped[float] = mapped_column(Float, default=0)              # سعر المتر
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    added_at: Mapped[str] = mapped_column(String(20), default="")
    price_usd: Mapped[float] = mapped_column(Float, default=0)                # سعر التصدير بالدولار للمتر
    min_stock: Mapped[float] = mapped_column(Float, default=0)             # حد الطلب بالمتر — تنبيه لما الرصيد يقل عنه (0 = من غير تنبيه)
    cost: Mapped[float] = mapped_column(Float, default=0)                  # سعر الشراء/التكلفة للمتر (ج.م) — لحساب الربح
    barcode: Mapped[str] = mapped_column(String(40), default="")           # باركود الصنف (لو مختلف عن الكود/GS1)


class Invoice(Base):
    __tablename__ = "invoices"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(40), unique=True, index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today)
    customer_id: Mapped[int] = mapped_column(ForeignKey("customers.id"))
    warehouse_id: Mapped[int | None] = mapped_column(ForeignKey("warehouses.id"), nullable=True)
    payment: Mapped[str] = mapped_column(String(10), default="آجل")     # آجل / نقدي
    status: Mapped[str] = mapped_column(String(10), default="مسودة")    # مسودة / نهائية / ملغاة
    notes: Mapped[str] = mapped_column(String(400), default="")
    subtotal: Mapped[float] = mapped_column(Float, default=0)
    discount: Mapped[float] = mapped_column(Float, default=0)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    # مرتجع المبيعات بيتسجّل في نفس الجدول: kind = "return" ومشاور على الفاتورة الأصلية
    kind: Mapped[str] = mapped_column(String(10), default="sale")             # sale / return
    ref_invoice_id: Mapped[int | None] = mapped_column(ForeignKey("invoices.id"), nullable=True)
    # الفاتورة الإلكترونية (وسيط التوقيع بيملاها)
    eta_status: Mapped[str] = mapped_column(String(20), default="")          # "" / في الانتظار / Submitted / Valid / Invalid / Rejected / Error
    eta_uuid: Mapped[str] = mapped_column(String(40), default="")
    eta_submission: Mapped[str] = mapped_column(String(40), default="")
    eta_error: Mapped[str] = mapped_column(Text, default="")
    eta_env: Mapped[str] = mapped_column(String(10), default="")              # prod / preprod
    eta_sent_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    # فاتورة طالعة من إذن تسليم (الدورة المستندية) — المخزون اتخصم وقت إذن المخزن، فمش بيتخصم تاني
    delivery_id: Mapped[int | None] = mapped_column(Integer, nullable=True, index=True)
    channel: Mapped[str] = mapped_column(String(10), default="local")        # local / cash / export
    currency: Mapped[str] = mapped_column(String(3), default="EGP")
    rate: Mapped[float] = mapped_column(Float, default=1)

    customer: Mapped[Customer] = relationship()
    warehouse: Mapped[Warehouse | None] = relationship()
    lines: Mapped[list["InvoiceLine"]] = relationship(back_populates="invoice", cascade="all, delete-orphan",
                                                      order_by="InvoiceLine.line_no")
    ref_invoice: Mapped["Invoice | None"] = relationship(remote_side="Invoice.id")


class InvoiceLine(Base):
    __tablename__ = "invoice_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    invoice_id: Mapped[int] = mapped_column(ForeignKey("invoices.id"))
    line_no: Mapped[int] = mapped_column(Integer, default=1)
    item_id: Mapped[int | None] = mapped_column(ForeignKey("items.id"), nullable=True)
    code: Mapped[str] = mapped_column(String(40), default="")
    gs1: Mapped[str] = mapped_column(String(20), default="")
    description: Mapped[str] = mapped_column(String(300), default="")
    size: Mapped[str] = mapped_column(String(30), default="")
    sorting: Mapped[str] = mapped_column(String(20), default="")
    color: Mapped[str] = mapped_column(String(60), default="")
    tone: Mapped[str] = mapped_column(String(30), default="")
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)                # بالمتر المربع
    unit_price: Mapped[float] = mapped_column(Float, default=0)
    discount_pct: Mapped[float] = mapped_column(Float, default=0)
    net: Mapped[float] = mapped_column(Float, default=0)                # بعد الخصم وقبل الضريبة
    vat_rate: Mapped[float] = mapped_column(Float, default=14)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)

    invoice: Mapped[Invoice] = relationship(back_populates="lines")


class StockMove(Base):
    """حركة مخزن: الرصيد = مجموع الكميات (الوارد موجب والمنصرف سالب)"""
    __tablename__ = "stock_moves"
    id: Mapped[int] = mapped_column(primary_key=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    item_id: Mapped[int] = mapped_column(ForeignKey("items.id"), index=True)
    warehouse_id: Mapped[int] = mapped_column(ForeignKey("warehouses.id"), index=True)
    qty: Mapped[float] = mapped_column(Float, default=0)                  # متر مربع (+ وارد / - منصرف)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    kind: Mapped[str] = mapped_column(String(20), default="")             # رصيد افتتاحي / وارد / تسوية / مبيعات / مرتجع / إلغاء
    invoice_id: Mapped[int | None] = mapped_column(ForeignKey("invoices.id"), nullable=True, index=True)
    notes: Mapped[str] = mapped_column(String(300), default="")
    # بيانات إذن المخازن (للمخازن اللي بتتورّد من موردين: قطع غيار/كرتون/تعبئة/خام/زيوت)
    supplier: Mapped[str] = mapped_column(String(160), default="")        # المورد / الجهة
    ref_no: Mapped[str] = mapped_column(String(60), default="")           # رقم الفاتورة / إذن التوريد
    unit_cost: Mapped[float] = mapped_column(Float, default=0)            # سعر الوحدة (لحساب القيمة)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)

    item: Mapped[Item] = relationship()
    warehouse: Mapped[Warehouse] = relationship()


# ====================================================================== الدورة المستندية للمبيعات المحلية
# تصريح بيع (Pe) ← اعتماد الحسابات ← إذن مخزن (CP) + إذن تسليم (De) ← خروج من بوابة الأمن ← مراجعة ← فاتورة
class Permit(Base):
    __tablename__ = "permits"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # Pe-4116
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    customer_id: Mapped[int] = mapped_column(ForeignKey("customers.id"), index=True)
    channel: Mapped[str] = mapped_column(String(10), default="local")               # local / cash / export
    payment: Mapped[str] = mapped_column(String(10), default="آجل")
    sale_type: Mapped[str] = mapped_column(String(30), default="بيع عادي")              # بيع عادي / دعاية وإعلان / عينات
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON)
    currency: Mapped[str] = mapped_column(String(3), default="EGP")                       # التصدير: USD
    rate: Mapped[float] = mapped_column(Float, default=1)                                 # سعر الصرف وقت التصريح
    # مسودة / بانتظار الاعتماد / معتمد / مرفوض / مصروف جزئي / مصروف بالكامل / ملغى
    status: Mapped[str] = mapped_column(String(20), default="مسودة", index=True)
    notes: Mapped[str] = mapped_column(String(400), default="")
    subtotal: Mapped[float] = mapped_column(Float, default=0)
    discount: Mapped[float] = mapped_column(Float, default=0)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    meters: Mapped[float] = mapped_column(Float, default=0)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    submitted_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    approved_by: Mapped[str] = mapped_column(String(60), default="")
    approved_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    reject_reason: Mapped[str] = mapped_column(String(300), default="")
    wh_released: Mapped[bool] = mapped_column(Boolean, default=False)   # المبيعات وجّهت إذن الصرف للمخزن (توجيه + طباعة)
    released_by: Mapped[str] = mapped_column(String(60), default="")
    released_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)

    customer: Mapped[Customer] = relationship()
    lines: Mapped[list["PermitLine"]] = relationship(back_populates="permit", cascade="all, delete-orphan",
                                                     order_by="PermitLine.line_no")


class PermitLine(Base):
    __tablename__ = "permit_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    permit_id: Mapped[int] = mapped_column(ForeignKey("permits.id"), index=True)
    line_no: Mapped[int] = mapped_column(Integer, default=1)
    item_id: Mapped[int | None] = mapped_column(ForeignKey("items.id"), nullable=True)
    code: Mapped[str] = mapped_column(String(40), default="")
    description: Mapped[str] = mapped_column(String(300), default="")
    size: Mapped[str] = mapped_column(String(30), default="")
    sorting: Mapped[str] = mapped_column(String(20), default="")
    color: Mapped[str] = mapped_column(String(60), default="")
    tone: Mapped[str] = mapped_column(String(30), default="")
    m_per_box: Mapped[float] = mapped_column(Float, default=0)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)                 # م2
    unit_price: Mapped[float] = mapped_column(Float, default=0)
    discount_pct: Mapped[float] = mapped_column(Float, default=0)
    net: Mapped[float] = mapped_column(Float, default=0)
    vat_rate: Mapped[float] = mapped_column(Float, default=14)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)
    delivered_boxes: Mapped[float] = mapped_column(Float, default=0)
    delivered_qty: Mapped[float] = mapped_column(Float, default=0)

    permit: Mapped[Permit] = relationship(back_populates="lines")
    item: Mapped[Item | None] = relationship()


class Delivery(Base):
    """إذن المخزن (CP) وإذن التسليم (De) — اتنين أرقام لنفس الصرفة"""
    __tablename__ = "deliveries"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # De-3070
    cp_number: Mapped[str] = mapped_column(String(30), default="", index=True)      # CP-3096
    permit_id: Mapped[int] = mapped_column(ForeignKey("permits.id"), index=True)
    customer_id: Mapped[int] = mapped_column(ForeignKey("customers.id"), index=True)
    warehouse_id: Mapped[int | None] = mapped_column(ForeignKey("warehouses.id"), nullable=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    car: Mapped[str] = mapped_column(String(60), default="")
    driver: Mapped[str] = mapped_column(String(100), default="")
    driver_phone: Mapped[str] = mapped_column(String(40), default="")
    trailer: Mapped[str] = mapped_column(String(60), default="")          # التصدير: المقطورة
    rep: Mapped[str] = mapped_column(String(100), default="")             # التصدير: المندوب
    country: Mapped[str] = mapped_column(String(60), default="")          # التصدير: الدولة / الوجهة
    # التصدير: بيانات الشحن والجمارك (بتتطبع على الفاتورة والباكينج)
    container: Mapped[str] = mapped_column(String(120), default="")       # الحاوية: «عدد 1 سياره برى»
    port_loading: Mapped[str] = mapped_column(String(120), default="")    # ميناء الشحن
    port_discharge: Mapped[str] = mapped_column(String(120), default="")  # ميناء الوصول / التفريغ
    net_weight: Mapped[str] = mapped_column(String(40), default="")       # الوزن الصافي
    gross_weight: Mapped[str] = mapped_column(String(40), default="")     # الوزن القائم
    stands: Mapped[str] = mapped_column(String(40), default="")           # الستاندات
    pallets: Mapped[str] = mapped_column(String(40), default="")          # البالتات
    notes: Mapped[str] = mapped_column(String(400), default="")
    # بانتظار الخروج / خرجت / معتمد للفوترة / تمت الفوترة / ملغى
    status: Mapped[str] = mapped_column(String(20), default="بانتظار الخروج", index=True)
    subtotal: Mapped[float] = mapped_column(Float, default=0)
    discount: Mapped[float] = mapped_column(Float, default=0)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    meters: Mapped[float] = mapped_column(Float, default=0)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    exit_by: Mapped[str] = mapped_column(String(60), default="")
    exit_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    reviewed_by: Mapped[str] = mapped_column(String(60), default="")
    reviewed_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    review_notes: Mapped[str] = mapped_column(String(300), default="")
    invoice_id: Mapped[int | None] = mapped_column(ForeignKey("invoices.id"), nullable=True)

    permit: Mapped[Permit] = relationship()
    customer: Mapped[Customer] = relationship()
    invoice: Mapped[Invoice | None] = relationship(foreign_keys=[invoice_id])
    lines: Mapped[list["DeliveryLine"]] = relationship(back_populates="delivery", cascade="all, delete-orphan",
                                                       order_by="DeliveryLine.line_no")


class DeliveryLine(Base):
    __tablename__ = "delivery_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    delivery_id: Mapped[int] = mapped_column(ForeignKey("deliveries.id"), index=True)
    permit_line_id: Mapped[int | None] = mapped_column(ForeignKey("permit_lines.id"), nullable=True)
    line_no: Mapped[int] = mapped_column(Integer, default=1)
    item_id: Mapped[int | None] = mapped_column(ForeignKey("items.id"), nullable=True, index=True)
    code: Mapped[str] = mapped_column(String(40), default="", index=True)
    description: Mapped[str] = mapped_column(String(300), default="")
    size: Mapped[str] = mapped_column(String(30), default="")
    sorting: Mapped[str] = mapped_column(String(20), default="")
    color: Mapped[str] = mapped_column(String(60), default="")
    tone: Mapped[str] = mapped_column(String(30), default="")
    m_per_box: Mapped[float] = mapped_column(Float, default=0)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)
    unit_price: Mapped[float] = mapped_column(Float, default=0)
    discount_pct: Mapped[float] = mapped_column(Float, default=0)
    net: Mapped[float] = mapped_column(Float, default=0)
    vat_rate: Mapped[float] = mapped_column(Float, default=14)
    vat: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)

    delivery: Mapped[Delivery] = relationship(back_populates="lines")


class PriceLog(Base):
    """سجل تعديل الأسعار"""
    __tablename__ = "price_log"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    batch: Mapped[str] = mapped_column(String(40), default="", index=True)
    item_id: Mapped[int] = mapped_column(ForeignKey("items.id"))
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    old_price: Mapped[float] = mapped_column(Float, default=0)
    new_price: Mapped[float] = mapped_column(Float, default=0)
    method: Mapped[str] = mapped_column(String(80), default="")
    user: Mapped[str] = mapped_column(String(60), default="")


class AccountNode(Base):
    """شجرة التوجيه الحسابي: حسابات رئيسية + حسابات/مراكز تكلفة فرعية تحتها.
    بتظهر كـ «التوجيه الحسابي» في وارد/صادر الصندوق وواردات البنوك والمصروفات."""
    __tablename__ = "account_nodes"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(120), default="", index=True)
    kind: Mapped[str] = mapped_column(String(10), default="main")        # main / sub (مركز تكلفة)
    parent_id: Mapped[int | None] = mapped_column(ForeignKey("account_nodes.id"), nullable=True)
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    sort: Mapped[int] = mapped_column(Integer, default=0)


class EtaSendLog(Base):
    """سجل إرسال الفواتير الإلكترونية الموحّد — بيتسجّل فيه كل فاتورة اتبعتت للمصلحة،
    سواء من داخل البرنامج (وسيط التوقيع) أو من «الإرسال من ملف Excel». منه بتتحسب إحصائيات الشاشة."""
    __tablename__ = "eta_send_log"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(60), default="", index=True)
    kind: Mapped[str] = mapped_column(String(12), default="local")      # local / export / return
    env: Mapped[str] = mapped_column(String(10), default="", index=True)   # prod / preprod
    status: Mapped[str] = mapped_column(String(20), default="")            # Submitted / Valid
    total: Mapped[float] = mapped_column(Float, default=0)
    source: Mapped[str] = mapped_column(String(10), default="app")         # app / excel
    sent_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    day: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)


class ArchiveDelivery(Base):
    """أرشيف إذون التسليم من النظام القديم (للعرض والطباعة بس)"""
    __tablename__ = "archive_deliveries"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(40), default="", index=True)
    ref: Mapped[str] = mapped_column(String(40), default="")              # CPF / التصريح
    customer: Mapped[str] = mapped_column(String(200), default="", index=True)
    governorate: Mapped[str] = mapped_column(String(60), default="")
    date: Mapped[dt.date | None] = mapped_column(Date, nullable=True, index=True)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    meters: Mapped[float] = mapped_column(Float, default=0)
    before_tax: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)
    exit_status: Mapped[str] = mapped_column(String(30), default="")
    responsible: Mapped[str] = mapped_column(String(100), default="")


class ImportLog(Base):
    """سجل استيراد الإكسل — مين استورد إيه ومن أنهي جهاز. الأدمن بس يشوفه، ومحدش يقدر يمسحه من البرنامج."""
    __tablename__ = "import_log"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    username: Mapped[str] = mapped_column(String(60), default="")
    page: Mapped[str] = mapped_column(String(120), default="")
    file_name: Mapped[str] = mapped_column(String(300), default="")
    added: Mapped[int] = mapped_column(Integer, default=0)
    updated: Mapped[int] = mapped_column(Integer, default=0)
    computer: Mapped[str] = mapped_column(String(120), default="")
    win_user: Mapped[str] = mapped_column(String(120), default="")
    ip: Mapped[str] = mapped_column(String(60), default="")
    result: Mapped[str] = mapped_column(String(30), default="")        # تم / فشل الباسورد / إلغاء / خطأ
    note: Mapped[str] = mapped_column(String(400), default="")


class Supplier(Base):
    __tablename__ = "suppliers"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(30), default="", index=True)           # كود المورد
    name: Mapped[str] = mapped_column(String(160), index=True)
    phone: Mapped[str] = mapped_column(String(60), default="")
    contact: Mapped[str] = mapped_column(String(100), default="")                   # مسؤول الاتصال
    tax_id: Mapped[str] = mapped_column(String(30), default="")                     # الرقم الضريبي
    reg_no: Mapped[str] = mapped_column(String(30), default="")                     # السجل التجاري
    category: Mapped[str] = mapped_column(String(30), default="خام", index=True)    # تصنيف التوريد: خام/قطع غيار/زيوت/تعبئة/خدمات
    activity: Mapped[str] = mapped_column(String(120), default="")                  # نشاط التوريد
    governorate: Mapped[str] = mapped_column(String(60), default="")                # المحافظة
    address: Mapped[str] = mapped_column(String(200), default="")
    opening: Mapped[float] = mapped_column(Float, default=0)                        # رصيد افتتاحي (علينا للمورد)
    notes: Mapped[str] = mapped_column(String(300), default="")
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class Purchase(Base):
    """فاتورة مشتريات من مورد — بتزوّد المخزن ورصيد المورد"""
    __tablename__ = "purchases"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # PU-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    supplier_id: Mapped[int] = mapped_column(ForeignKey("suppliers.id"), index=True)
    warehouse_id: Mapped[int | None] = mapped_column(ForeignKey("warehouses.id"), nullable=True)
    ref: Mapped[str] = mapped_column(String(60), default="")                        # رقم فاتورة المورد
    total: Mapped[float] = mapped_column(Float, default=0)                          # صافي المستحق (بعد ض.ق.م وخصم أ.ت.ص)
    kind: Mapped[str] = mapped_column(String(20), default="خام", index=True)        # خام / قطع غيار / زيوت / تعبئة / خدمات
    deal_type: Mapped[str] = mapped_column(String(40), default="توريدات")           # طبيعة التعامل (نموذج 41)
    supplier_tax: Mapped[str] = mapped_column(String(30), default="")               # الرقم الضريبي للمورد وقت الفاتورة
    before_tax: Mapped[float] = mapped_column(Float, default=0)                      # المبلغ قبل الضريبة
    vat_rate: Mapped[float] = mapped_column(Float, default=14)                       # نسبة ض.ق.م %
    vat: Mapped[float] = mapped_column(Float, default=0)                             # قيمة ض.ق.م
    wht_rate: Mapped[float] = mapped_column(Float, default=0)                        # نسبة الخصم والتحصيل أ.ت.ص %
    wht: Mapped[float] = mapped_column(Float, default=0)                             # قيمة الخصم المستقطع (نموذج 41)
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجلة", index=True)
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    supplier: Mapped[Supplier] = relationship()
    lines: Mapped[list["PurchaseLine"]] = relationship(cascade="all, delete-orphan", lazy="selectin")


class PurchaseLine(Base):
    __tablename__ = "purchase_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    purchase_id: Mapped[int] = mapped_column(ForeignKey("purchases.id", ondelete="CASCADE"), index=True)
    item_id: Mapped[int] = mapped_column(ForeignKey("items.id"))
    code: Mapped[str] = mapped_column(String(40), default="")
    description: Mapped[str] = mapped_column(String(200), default="")
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)
    unit_cost: Mapped[float] = mapped_column(Float, default=0)
    total: Mapped[float] = mapped_column(Float, default=0)


class SupplierPayment(Base):
    """دفعة لمورد — بتقلّل رصيده، ولو نقدي بتخصم من الخزنة"""
    __tablename__ = "supplier_payments"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # SP-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    supplier_id: Mapped[int] = mapped_column(ForeignKey("suppliers.id"), index=True)
    amount: Mapped[float] = mapped_column(Float, default=0)
    method: Mapped[str] = mapped_column(String(20), default="نقدي")                # نقدي / بنك / شيك
    ref: Mapped[str] = mapped_column(String(60), default="")
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    supplier: Mapped[Supplier] = relationship()


class Expense(Base):
    """مصروفات الشركة — بتخصم من الخزنة لو نقدي"""
    __tablename__ = "expenses"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # EX-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    category: Mapped[str] = mapped_column(String(60), default="", index=True)
    amount: Mapped[float] = mapped_column(Float, default=0)
    method: Mapped[str] = mapped_column(String(20), default="نقدي")                # نقدي / بنك
    account: Mapped[str] = mapped_column(String(160), default="")                   # التوجيه الحسابي
    ref: Mapped[str] = mapped_column(String(60), default="")
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    approved: Mapped[bool] = mapped_column(Boolean, default=False)                  # الموافقة على الصرف (المراجعة)
    approved_by: Mapped[str] = mapped_column(String(60), default="")
    approved_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    print_count: Mapped[int] = mapped_column(Integer, default=0)                    # عدد مرات طباعة السند (رقابة)
    deleted: Mapped[bool] = mapped_column(Boolean, default=False)                   # حذف soft (قابل للاسترجاع)
    deleted_by: Mapped[str] = mapped_column(String(60), default="")
    deleted_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    delete_reason: Mapped[str] = mapped_column(String(200), default="")
    edit_unlocked: Mapped[bool] = mapped_column(Boolean, default=False)             # فتح السند للتعديل بصلاحية المدير
    edit_unlocked_by: Mapped[str] = mapped_column(String(60), default="")


class CashMove(Base):
    """حركة خزنة يدوية: إيداع (منصرف من الخزنة للبنك) أو سحب/إضافة كاش"""
    __tablename__ = "cash_moves"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # CM-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    direction: Mapped[str] = mapped_column(String(10), default="وارد")             # وارد / منصرف
    amount: Mapped[float] = mapped_column(Float, default=0)
    reason: Mapped[str] = mapped_column(String(120), default="")
    account: Mapped[str] = mapped_column(String(160), default="")                   # التوجيه الحسابي
    ref: Mapped[str] = mapped_column(String(60), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class BankMove(Base):
    """حركة بنك: إيداع (خزنة ← بنك) أو سحب (بنك ← خزنة). رصيد البنك = مجموع الإيداعات − السحوبات + التحصيلات البنكية.
    كل إيداع بيتربط بحركة خزنة منصرف (cash_move_number) عشان الخزنة تقلّ والبنك يزيد."""
    __tablename__ = "bank_moves"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), default="", index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    bank: Mapped[str] = mapped_column(String(120), default="", index=True)
    direction: Mapped[str] = mapped_column(String(10), default="إيداع")           # إيداع / سحب
    amount: Mapped[float] = mapped_column(Float, default=0)
    account_no: Mapped[str] = mapped_column(String(60), default="")               # رقم الحساب البنكي
    ref: Mapped[str] = mapped_column(String(60), default="")                       # رقم الإشعار / المرجع
    cash_move_number: Mapped[str] = mapped_column(String(30), default="")          # حركة الخزنة المرتبطة
    notes: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class SparePart(Base):
    """صنف قطع غيار (مخزون منفصل عن السيراميك) — مطابق لموديول SP في البرنامج القديم."""
    __tablename__ = "spare_parts"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), default="", index=True)
    name: Mapped[str] = mapped_column(String(200), default="", index=True)
    unit: Mapped[str] = mapped_column(String(20), default="قطعة")          # الوحدة: قطعة/متر/كيلو...
    category: Mapped[str] = mapped_column(String(60), default="")           # تصنيف
    location: Mapped[str] = mapped_column(String(60), default="")          # مكان التخزين
    min_stock: Mapped[float] = mapped_column(Float, default=0)             # حد الطلب
    cost: Mapped[float] = mapped_column(Float, default=0)                  # تكلفة الوحدة
    opening: Mapped[float] = mapped_column(Float, default=0)               # رصيد افتتاحي
    notes: Mapped[str] = mapped_column(String(300), default="")
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class SparePartMove(Base):
    """حركة قطع غيار: وارد (+) / منصرف (−). الرصيد = الافتتاحي + مجموع الحركات."""
    __tablename__ = "spare_part_moves"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), default="", index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    part_id: Mapped[int] = mapped_column(ForeignKey("spare_parts.id"), index=True)
    direction: Mapped[str] = mapped_column(String(10), default="وارد")     # وارد / منصرف
    qty: Mapped[float] = mapped_column(Float, default=0)                   # دايمًا موجب (الاتجاه بيحدد +/−)
    cost: Mapped[float] = mapped_column(Float, default=0)                  # تكلفة الوحدة وقت الحركة (للوارد)
    supplier: Mapped[str] = mapped_column(String(160), default="")        # مورد (للوارد)
    recipient: Mapped[str] = mapped_column(String(160), default="")       # الجهة/العامل المستلم (للمنصرف)
    ref: Mapped[str] = mapped_column(String(60), default="")
    reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class RoutingLine(Base):
    """سطر توجيه حسابي لمستند مالي (صرف / وارد خزنة / صادر خزنة) — مطابق لموديول FI في البرنامج القديم.
    كل سطر: حساب رئيسي + حساب فرعي/مركز تكلفة + المبلغ + خصم/استقطاع + الصافي. مجموع الصافي = إجمالي المستند."""
    __tablename__ = "routing_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    doc_type: Mapped[str] = mapped_column(String(12), default="expense", index=True)   # expense / cashout / cashin
    doc_id: Mapped[int] = mapped_column(Integer, default=0, index=True)                 # id المستند الأب
    main_account: Mapped[str] = mapped_column(String(160), default="")                  # الحساب الرئيسي
    sub_account: Mapped[str] = mapped_column(String(160), default="")                   # الحساب الفرعي / مركز التكلفة
    amount: Mapped[float] = mapped_column(Float, default=0)                             # المبلغ قبل الخصم
    discount: Mapped[float] = mapped_column(Float, default=0)                           # خصم / استقطاع
    net: Mapped[float] = mapped_column(Float, default=0)                                # الصافي = المبلغ - الخصم
    notes: Mapped[str] = mapped_column(String(200), default="")
    est_notes: Mapped[str] = mapped_column(String(200), default="")                     # بيان الاستقطاعات
    sort: Mapped[int] = mapped_column(Integer, default=0)


class JournalEntry(Base):
    """قيد يومية يدوي (دفتر اليومية العام) — جدول منفصل تمامًا، بيتضاف من غير ما يلمس أي عملية تانية.
    بيظهر في الأستاذ العام وميزان المراجعة زي أي قيد."""
    __tablename__ = "journal_entries"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)       # JE-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    description: Mapped[str] = mapped_column(String(300), default="")              # بيان القيد
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)    # مسجل / ملغي
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class JournalLine(Base):
    """سطر في قيد يومية: حساب + مدين + دائن (مجموع المدين لازم يساوي مجموع الدائن في القيد)."""
    __tablename__ = "journal_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    entry_id: Mapped[int] = mapped_column(ForeignKey("journal_entries.id"), index=True)
    account: Mapped[str] = mapped_column(String(160), default="")                  # الحساب الرئيسي
    sub: Mapped[str] = mapped_column(String(160), default="")                      # حساب فرعي / مركز تكلفة
    debit: Mapped[float] = mapped_column(Float, default=0)
    credit: Mapped[float] = mapped_column(Float, default=0)
    notes: Mapped[str] = mapped_column(String(200), default="")
    sort: Mapped[int] = mapped_column(Integer, default=0)


class FixedAsset(Base):
    """أصل ثابت: تكلفة + عمر إنتاجي + إهلاك بطريقة القسط الثابت."""
    __tablename__ = "fixed_assets"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)        # FA-1
    name: Mapped[str] = mapped_column(String(160), default="")
    category: Mapped[str] = mapped_column(String(80), default="")                   # مباني / آلات / سيارات…
    cost: Mapped[float] = mapped_column(Float, default=0)                           # تكلفة الشراء
    salvage: Mapped[float] = mapped_column(Float, default=0)                        # القيمة التخريدية
    life_years: Mapped[int] = mapped_column(Integer, default=5)                     # العمر الإنتاجي بالسنين
    purchase_date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    method: Mapped[str] = mapped_column(String(20), default="قسط ثابت")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)    # مسجل / مستبعد
    notes: Mapped[str] = mapped_column(String(300), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class Payment(Base):
    """التحصيل: فلوس العميل اللي اتحصّلت — بتنزّل رصيده (آجل) وبتظهر في كشف الحساب"""
    __tablename__ = "payments"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True, index=True)       # RC-1
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    customer_id: Mapped[int] = mapped_column(ForeignKey("customers.id"), index=True)
    amount: Mapped[float] = mapped_column(Float, default=0)
    currency: Mapped[str] = mapped_column(String(3), default="EGP")
    method: Mapped[str] = mapped_column(String(20), default="نقدي")                # نقدي / شيك / تحويل بنكي / إيداع
    ref: Mapped[str] = mapped_column(String(60), default="")                        # رقم الشيك / الإيصال / التحويل
    bank: Mapped[str] = mapped_column(String(80), default="")
    account: Mapped[str] = mapped_column(String(160), default="")                   # التوجيه الحسابي
    due_date: Mapped[dt.date | None] = mapped_column(Date, nullable=True)           # استحقاق الشيك
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)    # مسجل / ملغي
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    check_state: Mapped[str] = mapped_column(String(14), default="")       # للشيكات: تحت التحصيل / محصّل / مرتد
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)

    customer: Mapped[Customer] = relationship()


class AuditLog(Base):
    """سجل الحركات: مين عمل إيه وإمتى ومن أنهي جهاز — للأدمن بس، ومفيش مسح من البرنامج"""
    __tablename__ = "audit_log"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    username: Mapped[str] = mapped_column(String(60), default="", index=True)
    action: Mapped[str] = mapped_column(String(80), default="", index=True)
    target: Mapped[str] = mapped_column(String(200), default="")
    details: Mapped[str] = mapped_column(String(600), default="")
    result: Mapped[str] = mapped_column(String(20), default="تم")
    computer: Mapped[str] = mapped_column(String(120), default="")
    ip: Mapped[str] = mapped_column(String(60), default="")


class Trash(Base):
    """المحذوفات: أي حاجة اتمسحت أو اتلغت أو اتوقفت من أي شاشة — وبترجع من هنا (sales/trash.py)"""
    __tablename__ = "trash"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    username: Mapped[str] = mapped_column(String(60), default="")
    mode: Mapped[str] = mapped_column(String(10), default="", index=True)            # مسح / إلغاء / إيقاف
    section: Mapped[str] = mapped_column(String(80), default="", index=True)
    kind: Mapped[str] = mapped_column(String(60), default="")
    title: Mapped[str] = mapped_column(String(300), default="")
    reason: Mapped[str] = mapped_column(String(300), default="")
    table_name: Mapped[str] = mapped_column(String(60), default="", index=True)
    row_id: Mapped[int] = mapped_column(Integer, default=0, index=True)
    payload: Mapped[str] = mapped_column(UnicodeText, default="")                    # JSON: الصفوف كاملة أو الحالة القديمة
    old: Mapped[bool] = mapped_column(Boolean, default=False)                        # اتلغى قبل ما السلة تتعمل
    restored_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    restored_by: Mapped[str] = mapped_column(String(60), default="")


class ExportPriceRule(Base):
    """قائمة أسعار التصدير بالدولار للمتر: مقاس + مواصفات → سعر الفرز الأول والثاني"""
    __tablename__ = "export_price_rules"
    id: Mapped[int] = mapped_column(primary_key=True)
    sizes: Mapped[str] = mapped_column(String(80), default="")        # «60*30» أو أكتر من مقاس «60*20|60*14.5»
    spec: Mapped[str] = mapped_column(String(20), default="digital")   # digital / heavy / laser / strips
    label: Mapped[str] = mapped_column(String(120), default="")        # المواصفات زي ما في الورقة
    first: Mapped[float] = mapped_column(Float, default=0)
    second: Mapped[float] = mapped_column(Float, default=0)
    sort_order: Mapped[int] = mapped_column(Integer, default=0)


class ExchangeRate(Base):
    """سعر صرف الدولار — كل تحديث سطر جديد (السجل)"""
    __tablename__ = "exchange_rates"
    id: Mapped[int] = mapped_column(primary_key=True)
    currency: Mapped[str] = mapped_column(String(3), default="USD")
    rate: Mapped[float] = mapped_column(Float)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    by: Mapped[str] = mapped_column(String(60), default="")
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    source: Mapped[str] = mapped_column(String(30), default="يدوي")


class WithholdLine(Base):
    """نموذج 41 — إقرار الخصم والتحصيل من المنبع: سطر لكل تعامل مع مورد/متعامل"""
    __tablename__ = "withhold_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    period: Mapped[str] = mapped_column(String(12), default="", index=True)     # «2026-Q4»
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    name: Mapped[str] = mapped_column(String(200), default="", index=True)       # اسم المتعامل / المورد
    tax_no: Mapped[str] = mapped_column(String(30), default="")                  # الرقم الضريبي / التسجيل
    deal_type: Mapped[str] = mapped_column(String(40), default="توريدات")        # نوع التعامل
    base: Mapped[float] = mapped_column(Float, default=0)                        # القيمة الخاضعة للخصم
    rate: Mapped[float] = mapped_column(Float, default=0)                        # نسبة الخصم %
    amount: Mapped[float] = mapped_column(Float, default=0)                      # قيمة الخصم المستقطع
    ref: Mapped[str] = mapped_column(String(60), default="")                     # رقم الفاتورة / المرجع
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(10), default="مسجل", index=True)  # مسجل / ملغي
    cancel_reason: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class ChatMessage(Base):
    """شات داخلي بسيط بين المستخدمين — رسائل متخزّنة في قاعدة البيانات المشتركة."""
    __tablename__ = "chat_messages"
    id: Mapped[int] = mapped_column(primary_key=True)
    sender_id: Mapped[int] = mapped_column(ForeignKey("users.id"), index=True)
    recipient_id: Mapped[int] = mapped_column(ForeignKey("users.id"), index=True)
    body: Mapped[str] = mapped_column(Text, default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)
    read_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)


class Employee(Base):
    """موظف في الشركة — ماستر شؤون العاملين (التسكين). واحد لكل كود."""
    __tablename__ = "employees"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(20), unique=True, index=True)          # كود الموظف
    name: Mapped[str] = mapped_column(String(160), index=True)                      # الاسم
    factory: Mapped[str] = mapped_column(String(60), default="", index=True)        # المصنع (فينيسيا 1/2/3)
    form_emp: Mapped[str] = mapped_column(String(120), default="", index=True)      # القسم (الإدارة/المصنع)
    sub_form_emp: Mapped[str] = mapped_column(String(160), default="", index=True)  # القسم الفرعي (المجموعة)
    job: Mapped[str] = mapped_column(String(120), default="")                       # الوظيفة بالمصنع
    hire_date: Mapped[dt.date | None] = mapped_column(Date, nullable=True)          # تاريخ التعيين
    hire_date_old: Mapped[dt.date | None] = mapped_column(Date, nullable=True)      # تاريخ التعيين القديم
    leave_date: Mapped[dt.date | None] = mapped_column(Date, nullable=True)         # تاريخ ترك الخدمة (للمغادرين)
    national_id: Mapped[str] = mapped_column(String(20), default="")                # الرقم القومي
    insurance_no: Mapped[str] = mapped_column(String(20), default="")               # الرقم التأميني
    insurance_job: Mapped[str] = mapped_column(String(160), default="")             # الوظيفة بالتأمينات
    insurance_date: Mapped[dt.date | None] = mapped_column(Date, nullable=True)     # تاريخ الالتحاق بالتأمينات
    education: Mapped[str] = mapped_column(String(80), default="")                  # المؤهل الدراسي
    marital: Mapped[str] = mapped_column(String(30), default="")                    # الحالة الاجتماعية
    address: Mapped[str] = mapped_column(String(250), default="")                   # العنوان
    box_no: Mapped[str] = mapped_column(String(20), default="")                     # رقم البوكس
    phone: Mapped[str] = mapped_column(String(60), default="")                      # رقم التليفون
    mobile: Mapped[str] = mapped_column(String(30), default="")                     # رقم الموبايل
    specialty: Mapped[str] = mapped_column(String(120), default="")                 # التخصص / الشعبة
    card_code: Mapped[str] = mapped_column(String(30), default="", index=True)      # كود الكارت (ZKTeco)
    contract: Mapped[str] = mapped_column(String(10), default="عقد")                # عقد / بدون
    contract_end: Mapped[dt.date | None] = mapped_column(Date, nullable=True)        # تاريخ انتهاء العقد
    shift: Mapped[str] = mapped_column(String(30), default="الوردية الأولى")        # الوردية الحالية
    status: Mapped[str] = mapped_column(String(14), default="active", index=True)   # active / suspended_temp / suspended_final
    status_note: Mapped[str] = mapped_column(String(200), default="")               # سبب الإيقاف/الاستقالة
    photo: Mapped[str] = mapped_column(String(250), default="")                     # مسار الصورة
    managers_gate: Mapped[bool] = mapped_column(Boolean, default=False)            # مسجّل كمدير ببوابة المديرين
    leave_blocked: Mapped[bool] = mapped_column(Boolean, default=False)            # موقوف صرف إجازات (استنفد رصيده)
    pay_method: Mapped[str] = mapped_column(String(10), default="بنك")              # طريقة الصرف الثابتة: بنك/خزينة
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class EmployeeEffect(Base):
    """سجل مؤثر يومي لموظف (hr_emp_log): حضور/غياب/سنوي/عارضة/تأخير… بيغذّي المرتب."""
    __tablename__ = "employee_effects"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    date: Mapped[dt.date] = mapped_column(Date, index=True)
    effect: Mapped[str] = mapped_column(String(30), default="حضور", index=True)  # نوع المؤثر
    shift: Mapped[str] = mapped_column(String(30), default="")                    # الوردية
    late_minutes: Mapped[int] = mapped_column(Integer, default=0)                 # التأخير بالدقائق
    log_in: Mapped[str] = mapped_column(String(10), default="")                   # وقت الحضور (بصمة)
    out_time: Mapped[str] = mapped_column(String(10), default="")                  # وقت الانصراف
    note: Mapped[str] = mapped_column(String(200), default="")
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class PenaltyEntry(Base):
    """سجل جزاء/تلفيات يومي لموظف. بيتجمّع في «مجمع الجزاءات» ويغذّي المرتب:
    kind: جزاء / ربع يوم / انصراف (value = أيام) أو تلفيات (value = فلوس)."""
    __tablename__ = "penalty_entries"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    kind: Mapped[str] = mapped_column(String(20), default="جزاء", index=True)   # جزاء / ربع يوم / انصراف / تلفيات
    date: Mapped[dt.date] = mapped_column(Date, index=True)                       # تاريخ الجزاء
    value: Mapped[float] = mapped_column(Float, default=0.0)                      # أيام (جزاء/ربع/انصراف) أو فلوس (تلفيات)
    reason: Mapped[str] = mapped_column(String(200), default="")                  # سبب الجزاء
    location: Mapped[str] = mapped_column(String(120), default="")               # موقع الجزاء
    note: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class TamayozEntry(Base):
    """التميز الشهري (نسخة مصغّرة من المرتب) لكل موظف/شهر، بمعادلات حيّة:
    العلاوة = تميز ثابت(300+200) + تميز سنة سابقة؛ مبلغ الجزاء = أيام الجزاء × الشامل ÷ 30؛
    الصافي = (العلاوة − الضريبة) − مبلغ الجزاء."""
    __tablename__ = "tamayoz_entries"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    year: Mapped[int] = mapped_column(Integer, index=True)
    month: Mapped[int] = mapped_column(Integer, index=True)
    shamel: Mapped[float] = mapped_column(Float, default=0.0)          # الشامل (من المرتب — لحساب مبلغ الجزاء)
    tamayoz_fixed: Mapped[float] = mapped_column(Float, default=0.0)   # تميز 300ج + 200ج (ثابت)
    tamayoz_prev: Mapped[float] = mapped_column(Float, default=0.0)    # إجمالي تميز السنة السابقة (بدون 300)
    tax: Mapped[float] = mapped_column(Float, default=0.0)             # الضريبة
    penalty_days: Mapped[float] = mapped_column(Float, default=0.0)    # عدد أيام الجزاء (جزاء التميز)
    pay_method: Mapped[str] = mapped_column(String(20), default="بنك")  # بنك / مصنع
    left_work: Mapped[bool] = mapped_column(Boolean, default=False)    # سالب الشهر (محذوفين احتياطي)
    note: Mapped[str] = mapped_column(String(200), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class EmployeeBalance(Base):
    """أرصدة إجازات الموظف السنوية (بتتجدد كل سنة)."""
    __tablename__ = "employee_balances"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True, unique=True)
    annual_total: Mapped[float] = mapped_column(Float, default=0)     # الرصيد السنوي
    casual_total: Mapped[float] = mapped_column(Float, default=0)     # الرصيد العارض
    year: Mapped[int] = mapped_column(Integer, default=0)
    updated_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, onupdate=dt.datetime.now)


class LeaveYear(Base):
    """رصيد الإجازات لكل سنة لوحدها — employee_balances فيها آخر سنة بس."""
    __tablename__ = "leave_years"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(Integer, index=True)
    year: Mapped[int] = mapped_column(Integer, default=0)
    annual: Mapped[float] = mapped_column(Float, default=0)
    casual: Mapped[float] = mapped_column(Float, default=0)
    carry: Mapped[bool] = mapped_column(Boolean, default=False)          # رحّل باقي السنة اللي قبلها فوقه
    used_a: Mapped[float] = mapped_column(Float, default=0)             # مستخدم من بره البرنامج
    used_c: Mapped[float] = mapped_column(Float, default=0)
    updated_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class EmployeeSalary(Base):
    """مرتب الموظف — سرّي، يظهر في قسم الاستحقاقات فقط.
    الإجمالي = الشامل + الأداء + الأرباح + التميز. الشهري لوحده (مش داخل الإجمالي)."""
    __tablename__ = "employee_salaries"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), unique=True, index=True)
    shamel: Mapped[float] = mapped_column(Float, default=0)        # الشامل
    adaa: Mapped[float] = mapped_column(Float, default=0)          # الأداء
    arbah: Mapped[float] = mapped_column(Float, default=0)         # الأرباح
    tamayoz: Mapped[float] = mapped_column(Float, default=0)       # التميز
    taqyeem: Mapped[float] = mapped_column(Float, default=0)       # التقييم
    shahri: Mapped[float] = mapped_column(Float, default=0)        # الشهري (منفصل)
    tamayoz1: Mapped[float] = mapped_column(Float, default=0)
    tamayoz2: Mapped[float] = mapped_column(Float, default=0)
    tamayoz3: Mapped[float] = mapped_column(Float, default=0)
    tamayoz20: Mapped[float] = mapped_column(Float, default=0)
    extra: Mapped[str] = mapped_column(Text, default="")          # بنود استحقاقات إضافية (JSON {key: value})
    locked: Mapped[bool] = mapped_column(Boolean, default=True)    # متقفل بعد أول حفظ
    created_by: Mapped[str] = mapped_column(String(60), default="")
    updated_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, onupdate=dt.datetime.now)

    @property
    def total(self) -> float:
        return (self.shamel or 0) + (self.adaa or 0) + (self.arbah or 0) + (self.tamayoz or 0) + (self.taqyeem or 0)


class SalaryEditLog(Base):
    """سجل أي تعديل على المرتب — ينبّه المدير (الاستحقاقات)."""
    __tablename__ = "salary_edit_logs"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id"), index=True)
    emp_code: Mapped[str] = mapped_column(String(20), default="")
    emp_name: Mapped[str] = mapped_column(String(160), default="")
    field: Mapped[str] = mapped_column(String(30), default="")
    old_value: Mapped[float] = mapped_column(Float, default=0)
    new_value: Mapped[float] = mapped_column(Float, default=0)
    by_user: Mapped[str] = mapped_column(String(60), default="")
    seen: Mapped[bool] = mapped_column(Boolean, default=False)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class SalaryEditPermit(Base):
    """تصريح تعديل مرتب — يطلبه مُدخِل البيانات، يعتمده المدير من الاستحقاقات."""
    __tablename__ = "salary_edit_permits"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id"), index=True)
    emp_code: Mapped[str] = mapped_column(String(20), default="")
    requested_by: Mapped[str] = mapped_column(String(60), default="")
    reason: Mapped[str] = mapped_column(String(200), default="")
    status: Mapped[str] = mapped_column(String(14), default="pending", index=True)  # pending/approved/used/rejected
    approved_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    approved_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)


class CashboxReceipt(Base):
    """إيصال خزنة (طلب صرف لموظف) — يتحفظ في سجل ويتطبع PDF بفولدر كود الموظف."""
    __tablename__ = "cashbox_receipts"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int | None] = mapped_column(ForeignKey("employees.id"), nullable=True, index=True)
    code: Mapped[str] = mapped_column(String(20), default="", index=True)
    name: Mapped[str] = mapped_column(String(160), default="")
    dept: Mapped[str] = mapped_column(String(120), default="")
    amount: Mapped[float] = mapped_column(Float, default=0)
    reason: Mapped[str] = mapped_column(String(200), default="")   # سبب الصرف
    note: Mapped[str] = mapped_column(String(300), default="حسب المرفق")  # البيان (حسب المرفق) — قابل للكتابة
    seq: Mapped[int] = mapped_column(Integer, default=1)            # العدد لكل موظف
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class IncomeField(Base):
    """تعريف أعمدة إجمالي الدخل — المسمى قابل لإعادة التسمية، والعمود يتضاف/يتشال.
    grp: استحقاق / استقطاع / تكليف / اضافي / خارجي / صافي / ضريبة."""
    __tablename__ = "income_fields"
    id: Mapped[int] = mapped_column(primary_key=True)
    key: Mapped[str] = mapped_column(String(60), unique=True, index=True)   # مفتاح ثابت
    label: Mapped[str] = mapped_column(String(100), default="")             # المسمى الظاهر (قابل للتغيير)
    grp: Mapped[str] = mapped_column(String(16), default="استحقاق")
    ord: Mapped[int] = mapped_column(Integer, default=0)
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    builtin: Mapped[bool] = mapped_column(Boolean, default=False)           # أساسي (مايتحذفش)


class EmployeeIncomeValue(Base):
    """قيمة بند دخل لموظف — مرن (key-value) عشان الأعمدة تتضاف من غير تعديل كود."""
    __tablename__ = "employee_income_values"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    field_key: Mapped[str] = mapped_column(String(60), index=True)
    value: Mapped[float] = mapped_column(Float, default=0)


class LeaveReconcile(Base):
    """سجل إقرار مطابقة وترحيل رصيد الإجازات (صحيفة الإجازات)."""
    __tablename__ = "leave_reconciles"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    emp_code: Mapped[str] = mapped_column(String(20), default="")
    emp_name: Mapped[str] = mapped_column(String(160), default="")
    dept: Mapped[str] = mapped_column(String(120), default="")
    year: Mapped[int] = mapped_column(Integer, default=0, index=True)
    annual: Mapped[float] = mapped_column(Float, default=0)   # الرصيد السنوي وقت الإقرار
    casual: Mapped[float] = mapped_column(Float, default=0)   # الرصيد العارض وقت الإقرار
    note: Mapped[str] = mapped_column(String(200), default="")  # البيان / ملاحظات
    by_user: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class Warning(Base):
    """سجل الإنذارات والجزاءات (لفت نظر / إنذار أول/ثانٍ/ثالث/نهائي)."""
    __tablename__ = "warnings"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    emp_code: Mapped[str] = mapped_column(String(20), default="")
    emp_name: Mapped[str] = mapped_column(String(160), default="")
    dept: Mapped[str] = mapped_column(String(120), default="")
    factory: Mapped[str] = mapped_column(String(80), default="")
    kind: Mapped[str] = mapped_column(String(30), default="إنذار أول", index=True)
    reason: Mapped[str] = mapped_column(String(400), default="")       # سبب الإنذار
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    penalty: Mapped[str] = mapped_column(String(100), default="")      # الجزاء (خصم يوم… اختياري)
    by_user: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class Certificate(Base):
    """سجل الشهادات والمستخرجات (خبرة / إفادة تأمينية / بيان حالة…)."""
    __tablename__ = "certificates"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    emp_code: Mapped[str] = mapped_column(String(20), default="")
    emp_name: Mapped[str] = mapped_column(String(160), default="")
    dept: Mapped[str] = mapped_column(String(120), default="")
    kind: Mapped[str] = mapped_column(String(40), default="شهادة خبرة", index=True)
    to_whom: Mapped[str] = mapped_column(String(160), default="")   # الجهة الموجّه إليها
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    by_user: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class CardSwipe(Base):
    """ضربة كارت من محطة حضور (USB) — تتسجّل في القاعدة المشتركة."""
    __tablename__ = "card_swipes"
    id: Mapped[int] = mapped_column(primary_key=True)
    card_code: Mapped[str] = mapped_column(String(30), index=True)
    employee_id: Mapped[int | None] = mapped_column(ForeignKey("employees.id"), nullable=True, index=True)
    station: Mapped[str] = mapped_column(String(40), default="", index=True)
    shift: Mapped[str] = mapped_column(String(30), default="")
    kind: Mapped[str] = mapped_column(String(10), default="حضور")
    swipe_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, index=True)


class Station(Base):
    """محطة حضور (مكنة QR) — كود بيحدّد مكانها (مصنع/مشترك)، يتغيّر في أي وقت."""
    __tablename__ = "stations"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), unique=True, index=True)
    name: Mapped[str] = mapped_column(String(80))
    factory: Mapped[str] = mapped_column(String(60), default="")
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class ITCustody(Base):
    """عهدة تكنولوجيا المعلومات المسلّمة لموظف."""
    __tablename__ = "it_custody"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id"), index=True)
    item: Mapped[str] = mapped_column(String(120))
    serial: Mapped[str] = mapped_column(String(80), default="")
    qty: Mapped[int] = mapped_column(Integer, default=1)
    given_at: Mapped[dt.date] = mapped_column(Date, default=dt.date.today)
    returned_at: Mapped[dt.date | None] = mapped_column(Date, nullable=True)
    note: Mapped[str] = mapped_column(String(200), default="")
    status: Mapped[str] = mapped_column(String(14), default="مسلّمة", index=True)


class ClinicVisit(Base):
    """زيارة عيادة / خدمة طبية لموظف."""
    __tablename__ = "clinic_visits"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id"), index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    complaint: Mapped[str] = mapped_column(String(200), default="")
    diagnosis: Mapped[str] = mapped_column(String(200), default="")
    treatment: Mapped[str] = mapped_column(String(200), default="")
    rest_days: Mapped[int] = mapped_column(Integer, default=0)
    by_user: Mapped[str] = mapped_column(String(60), default="")


class PostalLetter(Base):
    """مراسلة/خطاب بريد لموظف — بكود QR."""
    __tablename__ = "postal_letters"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    to_name: Mapped[str] = mapped_column(String(160))
    governorate: Mapped[str] = mapped_column(String(60), default="")
    gov_no: Mapped[str] = mapped_column(String(10), default="")
    address: Mapped[str] = mapped_column(String(250), default="")
    phone: Mapped[str] = mapped_column(String(40), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class EmployeeExit(Base):
    """إذن خروج وعودة أثناء الوردية."""
    __tablename__ = "employee_exits"
    extra: Mapped[str] = mapped_column(UnicodeText, default="")   # حقول إضافية (JSON) يعرّفها المستخدم
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id"), index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    reason: Mapped[str] = mapped_column(String(120), default="")       # سبب الخروج
    out_time: Mapped[str] = mapped_column(String(10), default="")
    back_time: Mapped[str] = mapped_column(String(10), default="")
    kind: Mapped[str] = mapped_column(String(20), default="مهمة عمل")  # مهمة عمل / إذن شخصي / مرضي
    by_user: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class EmployeeShiftDay(Base):
    """وردية موظف في يوم محدد (سجل يومي) — زي إدارة الورديات في النظام."""
    __tablename__ = "employee_shift_days"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    date: Mapped[dt.date] = mapped_column(Date, index=True)
    shift: Mapped[str] = mapped_column(String(30), default="الوردية الأولى")
    modified_by: Mapped[str] = mapped_column(String(60), default="")
    modified_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now, onupdate=dt.datetime.now)


class EmployeeDocument(Base):
    """مستند موظف (PDF): شهادة ميلاد، تخرج، جيش، كشف طبي…"""
    __tablename__ = "employee_documents"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    doc_type: Mapped[str] = mapped_column(String(80))       # نوع المستند
    file_path: Mapped[str] = mapped_column(String(300))     # مسار الملف
    note: Mapped[str] = mapped_column(String(200), default="")
    uploaded_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


# ====================================================================== مخزن قطع الغيار: معدات + عهد + موردين + مقاولون
class Equipment(Base):
    """المعدات والكبّات (قطع الغيار): سجل المعدات والأجهزة بالمصنع."""
    __tablename__ = "equipment"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), default="")       # كود المعدة M-999 / 170-49
    name: Mapped[str] = mapped_column(String(160))                  # اسم المعدة
    etype: Mapped[str] = mapped_column(String(80), default="")      # النوع
    factory: Mapped[str] = mapped_column(String(80), default="")    # المصنع / الخط
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class SpareSupplier(Base):
    """موردو قطع الغيار."""
    __tablename__ = "spare_suppliers"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(160))
    phone: Mapped[str] = mapped_column(String(60), default="")
    note: Mapped[str] = mapped_column(String(200), default="")
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class Contractor(Base):
    """دليل غير المعيّنين والمقاولين (عمالة مؤقتة/فنيين خارجيين/مقاولين)."""
    __tablename__ = "contractors"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(160))
    national_id: Mapped[str] = mapped_column(String(40), default="")
    phone: Mapped[str] = mapped_column(String(60), default="")
    job: Mapped[str] = mapped_column(String(120), default="")       # المهنة / التخصص
    party: Mapped[str] = mapped_column(String(160), default="")     # المقاول / الجهة التابع لها
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class Custody(Base):
    """أذون صرف العهد الشخصية (قطع الغيار/المعدات): صرف معدة أو أداة كعهدة لشخص."""
    __tablename__ = "custodies"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(40), default="", index=True)  # CUST-EX-...
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    recipient: Mapped[str] = mapped_column(String(160))             # المستلم (طرف العهدة)
    recipient_type: Mapped[str] = mapped_column(String(60), default="موظف بالشركة")  # موظف/مقاول/عامل/خارجي
    role: Mapped[str] = mapped_column(String(80), default="")       # الوظيفة (رئيس قسم/عامل/سائق…)
    item_desc: Mapped[str] = mapped_column(String(200))            # الصنف/المعدة
    count: Mapped[int] = mapped_column(Integer, default=1)          # عدد المعدات
    status: Mapped[str] = mapped_column(String(30), default="سارية")  # سارية / مرتجعة / مفقودة
    serial: Mapped[str] = mapped_column(String(80), default="")     # السيريال
    notes: Mapped[str] = mapped_column(String(300), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


# ===================================================================== التكاليف الصناعية
class CostItem(Base):
    """صنف في منظومة التكاليف (خامة/كرتون/قطع غيار/زيوت) — تقييم بالمتوسط المرجح المتحرك.
    قسم التكاليف هو اللي بيسعّر (Costing Bridge): الأذونات بتدخل غير مسعّرة ثم يحط لها السعر."""
    __tablename__ = "cost_items"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), index=True)                      # كود الصنف
    name: Mapped[str] = mapped_column(String(200), default="")                     # اسم الصنف ومواصفاته
    grp: Mapped[str] = mapped_column(String(80), default="", index=True)           # المجموعة التصنيعية (طينة/جليز/كرتون…)
    section: Mapped[str] = mapped_column(String(30), default="خامات", index=True)  # خامات/قطع غيار/كرتون/زيوت
    unit: Mapped[str] = mapped_column(String(20), default="كجم")                   # الوحدة (كجم/طن/عدد/لتر)
    opening_qty: Mapped[float] = mapped_column(Float, default=0)                    # رصيد أول المدة
    opening_price: Mapped[float] = mapped_column(Float, default=0)                 # سعر أول المدة
    balance: Mapped[float] = mapped_column(Float, default=0)                        # الرصيد الحالي
    avg_price: Mapped[float] = mapped_column(Float, default=0)                      # المتوسط المرجح الحالي
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class CostMove(Base):
    """حركة مخزن تكاليف: وارد (إضافة) أو منصرف (تشغيل) — بالمتوسط المرجح التراكمي."""
    __tablename__ = "cost_moves"
    id: Mapped[int] = mapped_column(primary_key=True)
    item_id: Mapped[int] = mapped_column(ForeignKey("cost_items.id"), index=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    kind: Mapped[str] = mapped_column(String(10), default="وارد")                  # وارد / منصرف
    permit_no: Mapped[str] = mapped_column(String(40), default="", index=True)     # رقم إذن الإضافة/الصرف
    party: Mapped[str] = mapped_column(String(160), default="")                    # المورد (وارد) / القسم المنصرف له (منصرف)
    qty: Mapped[float] = mapped_column(Float, default=0)                            # الكمية
    price: Mapped[float] = mapped_column(Float, default=0)                          # سعر الوحدة (للوارد المسعّر)
    priced: Mapped[bool] = mapped_column(Boolean, default=False)                   # مسعّر؟ (الوارد يدخل غير مسعّر لحد ما التكاليف تسعّره)
    bal_after: Mapped[float] = mapped_column(Float, default=0)                      # الرصيد بعد الحركة
    avg_after: Mapped[float] = mapped_column(Float, default=0)                      # المتوسط المرجح بعد الحركة
    notes: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class CostBom(Base):
    """معايير تكلفة التعبئة للمتر (BOM) لكل مقاس بلاطة — الكرتونة والبالتة والهالك."""
    __tablename__ = "cost_bom"
    id: Mapped[int] = mapped_column(primary_key=True)
    size: Mapped[str] = mapped_column(String(30), index=True)                       # المقاس (60×60…)
    carton_item: Mapped[str] = mapped_column(String(200), default="")              # الكرتونة المخصصة (كود/اسم)
    carton_price: Mapped[float] = mapped_column(Float, default=0)                   # سعر الكرتونة
    carton_meters: Mapped[float] = mapped_column(Float, default=0)                 # أمتار الكرتونة (م²)
    cartons_per_pallet: Mapped[float] = mapped_column(Float, default=0)            # كراتين/بالتة
    pallet_price: Mapped[float] = mapped_column(Float, default=0)                  # سعر البالتة الخشبية
    waste_pct: Mapped[float] = mapped_column(Float, default=2)                      # هالك معياري %
    notes: Mapped[str] = mapped_column(String(200), default="")


class DesignCard(Base):
    """بطاقة تصميم (طباعة ديجيتال) ومعدلات استهلاك الأحبار Gr/Mq — من نظام بطاقات التصاميم بطروادة."""
    __tablename__ = "design_cards"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(60), index=True)       # كود/اسم التصميم (fashion/121, porto2, 6092)
    name: Mapped[str] = mapped_column(String(200), default="")
    size: Mapped[str] = mapped_column(String(30), default="")        # المقاس (60×60)
    machine: Mapped[str] = mapped_column(String(20), default="V3")   # المصنع النشط
    total_grmq: Mapped[float] = mapped_column(Float, default=0)      # إجمالي استهلاك الماكينة Gr/Mq
    colors: Mapped[str] = mapped_column(UnicodeText, default="")     # JSON: {"أزرق":0.749,"بيج":1.24,...}
    ink_cost_m2: Mapped[float] = mapped_column(Float, default=0)     # تكلفة الأحبار للمتر (محسوبة)
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class ProductionRun(Base):
    """حصر الإنتاج التام (الرقابة الفنية) بالفرز — فرز أول/ثاني/تجاري/رابع."""
    __tablename__ = "production_runs"
    id: Mapped[int] = mapped_column(primary_key=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    line: Mapped[str] = mapped_column(String(30), default="")        # خط الإنتاج
    design: Mapped[str] = mapped_column(String(60), default="")      # التصميم
    size: Mapped[str] = mapped_column(String(30), default="")
    first: Mapped[float] = mapped_column(Float, default=0)           # فرز أول م²
    second: Mapped[float] = mapped_column(Float, default=0)          # فرز ثاني
    commercial: Mapped[float] = mapped_column(Float, default=0)      # تجاري
    fourth: Mapped[float] = mapped_column(Float, default=0)          # رابع/كسر
    notes: Mapped[str] = mapped_column(String(200), default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class Recipe(Base):
    """خلطة معيارية (جسم/بطانة/جليز/حبر) ومكوّناتها بالنسب — لحساب تكلفة الخلطة للطن/الكيلو."""
    __tablename__ = "recipes"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(40), index=True)        # REC-BODY-STD
    name: Mapped[str] = mapped_column(String(160), default="")
    kind: Mapped[str] = mapped_column(String(30), default="جسم")     # جسم/بطانة/جليز/حبر
    components: Mapped[str] = mapped_column(UnicodeText, default="")  # JSON: [{"code","name","pct","price"}]
    notes: Mapped[str] = mapped_column(String(200), default="")


class PayrollEntry(Base):
    """مدخلات المرتب الشهري لكل موظف (نسخه كامله) — بنفس أعمدة الإكسل.
    الأعمدة المحسوبة (العاملين/الغياب/المرضى/الإداري/جملة المستقطع/الصافي) بتتحسب في الكود، مش متخزّنة."""
    __tablename__ = "payroll_entries"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employees.id", ondelete="CASCADE"), index=True)
    year: Mapped[int] = mapped_column(Integer, index=True)
    month: Mapped[int] = mapped_column(Integer, index=True)       # 1..12
    # بيانات الدخل (إدخال)
    taminat: Mapped[float] = mapped_column(Float, default=0)      # تامينات (E)
    shamel: Mapped[float] = mapped_column(Float, default=0)       # شامل (F)
    adaa: Mapped[float] = mapped_column(Float, default=0)         # الأداء (G)
    arbah: Mapped[float] = mapped_column(Float, default=0)        # الأرباح (H)
    # خصومات إدخال
    company_ins: Mapped[float] = mapped_column(Float, default=0)  # الشركة (J)
    tax: Mapped[float] = mapped_column(Float, default=0)          # الضريبة (L)
    zamala: Mapped[float] = mapped_column(Float, default=0)       # زمالة (M)
    prev_period: Mapped[float] = mapped_column(Float, default=0)  # مدة سابقة (N)
    talafyat: Mapped[float] = mapped_column(Float, default=0)     # تلفيات (O)
    other: Mapped[float] = mapped_column(Float, default=0)        # أخرى (P)
    salafyat: Mapped[float] = mapped_column(Float, default=0)     # سلفيات (Q)
    note: Mapped[str] = mapped_column(String(250), default="")    # ملاحظات (W)
    # أيام المؤثرات (إدخال — تيجي من المؤثرات)
    days_absence: Mapped[float] = mapped_column(Float, default=0)   # أيام الغياب (X)
    days_sick: Mapped[float] = mapped_column(Float, default=0)      # أيام المرضى (Y)
    days_injury: Mapped[float] = mapped_column(Float, default=0)    # أيام الإصابة (Z)
    no_pay: Mapped[float] = mapped_column(Float, default=0)         # بدون أجر (AA)
    delays: Mapped[float] = mapped_column(Float, default=0)         # التأخيرات (AB)
    clinic: Mapped[float] = mapped_column(Float, default=0)         # العيادة (AC)
    admin_penalty: Mapped[float] = mapped_column(Float, default=0)  # الجزاء الإداري (AD)
    pay_method: Mapped[str] = mapped_column(String(10), default="بنك")  # طريقة الصرف: بنك/خزينة
    left_work: Mapped[bool] = mapped_column(Boolean, default=False)     # مستقيل/مشى برّه المصنع


# ====================================================================== نفس جداول برنامج الـ C# (دفعات 1-2027) — الاتنين بيشتغلوا على نفس القاعدة
class TransferRequest(Base):
    """طلب تحويل طرفه مخزن التصدير: المخزن يطلب، والمحلي والتصدير يوافقوا، وبعدها الرصيد يتحرك."""
    __tablename__ = "transfer_requests"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), default="")
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    from_id: Mapped[int] = mapped_column(Integer, default=0)
    to_id: Mapped[int] = mapped_column(Integer, default=0)
    notes: Mapped[str] = mapped_column(String(300), default="")
    user: Mapped[str] = mapped_column(String(60), default="")
    status: Mapped[str] = mapped_column(String(40), default="", index=True)
    loc: Mapped[str] = mapped_column(String(10), default="")
    loc_by: Mapped[str] = mapped_column(String(60), default="")
    loc_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    exp: Mapped[str] = mapped_column(String(10), default="")
    exp_by: Mapped[str] = mapped_column(String(60), default="")
    exp_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    reason: Mapped[str] = mapped_column(String(300), default="")
    done_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    seen: Mapped[int] = mapped_column(Integer, default=0)


class TransferLine(Base):
    __tablename__ = "transfer_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    request_id: Mapped[int] = mapped_column(Integer, index=True)
    item_id: Mapped[int] = mapped_column(Integer, default=0)
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)
    from_before: Mapped[float] = mapped_column(Float, default=0)
    to_before: Mapped[float] = mapped_column(Float, default=0)


class QtyRequest(Base):
    """كمية فاتورة اتعدّلت بعد الصرف: المخزن يأكد (اختياري) والمراجع والمدير يوافقوا قبل ما الفاتورة تبقى نهائية."""
    __tablename__ = "qty_requests"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    delivery_id: Mapped[int] = mapped_column(Integer, index=True)
    delivery_line_id: Mapped[int] = mapped_column(Integer, default=0)
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    old_boxes: Mapped[float] = mapped_column(Float, default=0)
    new_boxes: Mapped[float] = mapped_column(Float, default=0)
    reason: Mapped[str] = mapped_column(String(300), default="")
    user: Mapped[str] = mapped_column(String(60), default="")
    status: Mapped[str] = mapped_column(String(40), default="")
    decided_by: Mapped[str] = mapped_column(String(60), default="")
    decided_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    place: Mapped[str] = mapped_column(String(80), default="")
    mgr: Mapped[str] = mapped_column(String(10), default="")
    mgr_by: Mapped[str] = mapped_column(String(60), default="")
    mgr_at: Mapped[dt.datetime | None] = mapped_column(DateTime, nullable=True)
    note: Mapped[str] = mapped_column(String(300), default="")
    seen: Mapped[int] = mapped_column(Integer, default=0)


class ItemChange(Base):
    """تغييرات الأصناف بين المبيعات والتصدير (الجرس والتلوين)."""
    __tablename__ = "item_changes"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    item_id: Mapped[int] = mapped_column(Integer, default=0, index=True)
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    side: Mapped[str] = mapped_column(String(20), default="")
    action: Mapped[str] = mapped_column(String(20), default="")
    field: Mapped[str] = mapped_column(String(60), default="")
    old_value: Mapped[str] = mapped_column(String(200), default="")
    new_value: Mapped[str] = mapped_column(String(200), default="")
    user: Mapped[str] = mapped_column(String(60), default="")


class CustomerChange(Base):
    """تعديلات بيانات العملاء (تنبيه المدير والسجل)."""
    __tablename__ = "customer_changes"
    id: Mapped[int] = mapped_column(primary_key=True)
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)
    customer_id: Mapped[int] = mapped_column(Integer, default=0, index=True)
    name: Mapped[str] = mapped_column(String(200), default="")
    action: Mapped[str] = mapped_column(String(20), default="")
    field: Mapped[str] = mapped_column(String(60), default="")
    old_value: Mapped[str] = mapped_column(String(300), default="")
    new_value: Mapped[str] = mapped_column(String(300), default="")
    user: Mapped[str] = mapped_column(String(60), default="")


class PurchaseRequest(Base):
    """طلب شراء: ورقة داخلية — فاتورة المشتريات مش مستنياه ولا بتتوقف عليه."""
    __tablename__ = "purchase_requests"
    id: Mapped[int] = mapped_column(primary_key=True)
    number: Mapped[str] = mapped_column(String(30), unique=True)
    date: Mapped[dt.date] = mapped_column(Date, default=dt.date.today, index=True)
    dept: Mapped[str] = mapped_column(String(100), default="")
    requester: Mapped[str] = mapped_column(String(100), default="")
    wh: Mapped[str] = mapped_column(String(80), default="")
    notes: Mapped[str] = mapped_column(String(300), default="")
    status: Mapped[str] = mapped_column(String(20), default="")
    done_ref: Mapped[str] = mapped_column(String(60), default="")
    reason: Mapped[str] = mapped_column(String(200), default="")
    user: Mapped[str] = mapped_column(String(60), default="")
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class PurchaseRequestLine(Base):
    __tablename__ = "purchase_request_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    request_id: Mapped[int] = mapped_column(Integer, index=True)
    code: Mapped[str] = mapped_column(String(40), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    unit: Mapped[str] = mapped_column(String(30), default="")
    stock: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)
    notes: Mapped[str] = mapped_column(String(200), default="")


class PayTaxLine(Base):
    """ملف ضريبة المرتبات الشهري (على الأجر التأميني بس) — مالوش علاقة بالمرتبات."""
    __tablename__ = "paytax_lines"
    __table_args__ = (UniqueConstraint("year", "month", "code"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    year: Mapped[int] = mapped_column(Integer)
    month: Mapped[int] = mapped_column(Integer)
    code: Mapped[str] = mapped_column(String(30), default="")
    name: Mapped[str] = mapped_column(String(200), default="")
    national_id: Mapped[str] = mapped_column(String(20), default="")
    mobile: Mapped[str] = mapped_column(String(20), default="")
    ins_job: Mapped[str] = mapped_column(String(150), default="")
    company: Mapped[str] = mapped_column(String(150), default="")
    ins_no: Mapped[str] = mapped_column(String(20), default="")
    ins_date: Mapped[str] = mapped_column(String(10), default="")
    base: Mapped[float] = mapped_column(Float, default=0)
    allowances: Mapped[float] = mapped_column(Float, default=0)
    increments: Mapped[float] = mapped_column(Float, default=0)
    emp_share: Mapped[float] = mapped_column(Float, default=0)
    exemption: Mapped[float] = mapped_column(Float, default=0)
    manual: Mapped[bool] = mapped_column(Boolean, default=False)
    by_user: Mapped[str] = mapped_column(String(60), default="")
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class DailyBalance(Base):
    """أرصدة المخزن المحفوظة كل يوم."""
    __tablename__ = "daily_balances"
    __table_args__ = (UniqueConstraint("date", "warehouse_id", "item_id"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    date: Mapped[dt.date] = mapped_column(Date)
    warehouse_id: Mapped[int] = mapped_column(Integer)
    item_id: Mapped[int] = mapped_column(Integer)
    boxes: Mapped[float] = mapped_column(Float, default=0)
    qty: Mapped[float] = mapped_column(Float, default=0)
    by_user: Mapped[str] = mapped_column(String(60), default="")
    at: Mapped[dt.datetime] = mapped_column(DateTime, default=dt.datetime.now)


class PayRun(Base):
    """كشف صرف بره المرتب: إضافي / تكليف / حافز / تميز 2 و20 و3 — ومعاملاته محفوظة معاه."""
    __tablename__ = "pay_runs"
    id: Mapped[int] = mapped_column(primary_key=True)
    kind: Mapped[str] = mapped_column(String(10), default="", index=True)
    year: Mapped[int] = mapped_column(Integer, default=0)
    month: Mapped[int] = mapped_column(Integer, default=0)
    title: Mapped[str] = mapped_column(String(150), default="")
    params: Mapped[str] = mapped_column(Text, default="")
    created_by: Mapped[str] = mapped_column(String(60), default="")
    created_at: Mapped[dt.datetime | None] = mapped_column(DateTime, default=dt.datetime.now, nullable=True)


class PayRunLine(Base):
    __tablename__ = "pay_run_lines"
    id: Mapped[int] = mapped_column(primary_key=True)
    run_id: Mapped[int] = mapped_column(Integer, index=True)
    employee_id: Mapped[int] = mapped_column(Integer, default=0)
    code: Mapped[str] = mapped_column(String(30), default="")
    name: Mapped[str] = mapped_column(String(150), default="")
    dept: Mapped[str] = mapped_column(String(150), default="")
    cat: Mapped[str] = mapped_column(String(40), default="")
    base: Mapped[float] = mapped_column(Float, default=0)
    days: Mapped[str] = mapped_column(Text, default="")
    h1: Mapped[float] = mapped_column(Float, default=0)
    h2: Mapped[float] = mapped_column(Float, default=0)
    h3: Mapped[float] = mapped_column(Float, default=0)
    d_abs: Mapped[float] = mapped_column(Float, default=0)
    d_ann: Mapped[float] = mapped_column(Float, default=0)
    d_nopay: Mapped[float] = mapped_column(Float, default=0)
    d_sick: Mapped[float] = mapped_column(Float, default=0)
    d_inj: Mapped[float] = mapped_column(Float, default=0)
    d_clin: Mapped[float] = mapped_column(Float, default=0)
    amount: Mapped[float] = mapped_column(Float, default=0)
    tax_mode: Mapped[str] = mapped_column(String(10), default="")
    tax_val: Mapped[float] = mapped_column(Float, default=0)
    tax_f: Mapped[str] = mapped_column(String(200), default="")
    pay_method: Mapped[str] = mapped_column(String(20), default="")
    removed: Mapped[bool] = mapped_column(Boolean, default=False)
    note: Mapped[str] = mapped_column(String(200), default="")
