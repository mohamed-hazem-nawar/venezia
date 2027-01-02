# -*- coding: utf-8 -*-
"""مستندات الشؤون المطبوعة (إيصال مفردات الدخل / شهادة حكومية / جواب البنك / إيصال خزنة) — من غير Qt عشان الويب يستعملها زي البرنامج."""

GOV_CERT_CO = {"sijil": "10066", "tax_card": "200315234",
               "addr": "مدينة 6 أكتوبر - المنطقة الصناعية الرابعة - قطعة 69-70"}


def _income_payslip_html(one):
    """HTML إيصال مفردات الدخل بالتصميم الشامل (استحقاقات/استقطاعات/تكليف/إضافي/صافي)."""
    from .tafqeet import tafqeet
    val, labels = {}, {}
    for grp, items in one["groups"].items():
        for it in items:
            val[it["key"]] = it["value"]; labels[it["key"]] = it["label"]

    def m(x):
        return f"{(x or 0):,.2f}"

    inc = one["groups"].get("استحقاق", [])
    def _inc_lbl(it):
        return "إيصالات خارجية" if it["key"] == "other_rcpt" else it["label"]
    # البند يمين (عمود تاني) والرقم شمال (عمود أول)
    inc_rows = "".join(f"<tr><td class='n'>{m(it['value'])}</td><td>{_inc_lbl(it)}</td></tr>" for it in inc)
    # استقطاعات الإيصال = زي ورقة الطباعة (2): تأمينات + ضرائب (الفعلية من الملف) + زمالة + مدة سابقة
    _tot_ded = val.get("deductions", 0) or 0
    _ins_emp = val.get("ins_emp", 0) or 0
    _zamala = val.get("zamala", 0) or 0
    _prev = val.get("prev_period", 0) or 0
    _actual_tax = _tot_ded - _ins_emp - _zamala - _prev   # الضريبة الفعلية المخصومة (تطابق الصافي)
    _ded_items = [("تأمينات", _ins_emp), ("ضرائب", _actual_tax), ("زمالة", _zamala), ("مدة سابقة", _prev)]
    ded_rows = "".join(f"<tr><td class='n'>{m(v)}</td><td>{lbl}</td></tr>" for lbl, v in _ded_items)

    def shift(prefix, shkey):
        rows = ""
        for i, nm in enumerate(["الأولى", "الثانية", "الثالثة"], 1):
            rows += (f"<tr><td>{nm}</td><td class='n'>{m(val.get(prefix+'v%d' % i))}</td>"
                     f"<td class='n'>{m(val.get(prefix+'t%d' % i))}</td>"
                     f"<td class='n'>{m(val.get(prefix+'n%d' % i))}</td></tr>")
        return m(val.get(shkey)), rows
    tk_sh, tk_rows = shift("tk_", "tk_shamel")
    ex_sh, ex_rows = shift("ex_", "ex_shamel")

    gross = val.get("gross", 0); deduct = val.get("deductions", 0); net = val.get("net", 0)
    words = tafqeet(net)
    return f"""<html dir="rtl"><head><meta charset="utf-8"><style>
    body{{font-family:Tahoma,Arial;color:#1F2937;margin:0}}
    .hd{{background:#7A1026;color:#fff;padding:12px 18px}}
    .hd h1{{margin:0;font-size:20px}} .hd .hsub{{color:#FFFFFF;font-size:11.5px;margin-top:3px}}
    .hd .vlogo{{width:54px;height:54px;border-radius:50%;background:#fff;color:#7A1026;text-align:center;line-height:54px;font-size:28px;font-weight:bold}}
    .title{{background:#C79A3A;color:#fff;text-align:center;padding:6px;font-weight:bold;font-size:14px}}
    .emp{{border:1px solid #D1D5DB;border-radius:6px;margin:10px;padding:8px}}
    .emp table{{width:100%;border-collapse:collapse}} .emp td{{padding:3px 6px;font-size:11px}}
    .emp .lbl{{color:#6B7280;font-size:9px}} .emp b{{font-size:12px}}
    .code{{color:#7A1026;font-size:22px;font-weight:bold}}
    .cols{{display:flex;gap:10px;margin:0 10px}}
    .card{{flex:1;border:1px solid #D1D5DB;border-radius:6px;overflow:hidden;margin-bottom:8px}}
    .ch{{padding:6px 10px;font-weight:bold;font-size:12px;background:#F3E9EC;color:#7A1026}}
    table.kv{{width:100%;border-collapse:collapse}} table.kv td{{padding:4px 10px;font-size:11px;border-bottom:1px solid #EEE}}
    .n{{text-align:left;direction:ltr}}
    .tot td{{font-weight:bold;background:#FAF7F8}}
    table.sh{{width:100%;border-collapse:collapse}} table.sh th{{background:#F3EFE7;color:#6B5A2A;font-size:10px;padding:4px}}
    table.sh td{{text-align:center;font-size:11px;padding:3px;border:1px solid #EEE}}
    .net{{margin:10px;background:#ECFDF5;border:2px solid #A7F3D0;border-radius:8px;padding:10px;display:flex;justify-content:space-between;align-items:center}}
    .net .lab{{color:#065F46;font-weight:bold;font-size:15px}} .net .amt{{color:#065F46;font-weight:bold;font-size:20px;direction:ltr}}
    .words{{color:#047857;font-size:10px;margin:2px 10px 10px}}
    .sig{{display:flex;justify-content:space-around;margin:24px 10px 6px}} .sig div{{text-align:center;color:#6B7280;font-size:11px;border-top:1px solid #9CA3AF;padding-top:4px;width:28%}}
    </style></head><body>
    <table width="100%" cellpadding="10" cellspacing="0" bgcolor="#7A1026"><tr>
      <td bgcolor="#7A1026" style="color:#fff">
        <span style="font-size:20px;font-weight:bold;color:#fff">Ceramica Venezia</span><br>
        <span style="font-size:12px;color:#fff">سيراميكا فينيسيا — إدارة الموارد البشرية / قسم الأجور والاستحقاقات</span>
      </td>
      <td bgcolor="#7A1026" width="70" style="text-align:left">
        <div style="background:#fff;color:#7A1026;width:50px;height:50px;border-radius:25px;text-align:center;line-height:50px;font-size:24px;font-weight:bold">V</div>
      </td>
    </tr></table>
    <div class="title">إيصال مفردات الدخل</div>
    <table width="96%" align="center" cellspacing="0" cellpadding="7" style="border-collapse:collapse;margin:8px auto">
      <tr>
        <td rowspan="2" style="width:110px;text-align:center;border:1px solid #D1D5DB;background:#FAF7F8">
          <span class="lbl">الكود</span><br><b style="font-size:20px;color:#7A1026">{one['code']}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">اسم الموظف</span><br><b>{one['name']}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">القسم</span><br><b>{one['dept'] or ''}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">الوظيفة</span><br><b>{one['job'] or ''}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">تاريخ التعيين</span><br><b>{one['hire']}</b></td>
      </tr>
      <tr>
        <td style="border:1px solid #D1D5DB"><span class="lbl">الرقم القومي</span><br><b>{one['national_id'] or ''}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">الرقم التأميني</span><br><b>{one['insurance_no'] or ''}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">رقم الموبايل</span><br><b>{one['mobile'] or ''}</b></td>
        <td style="border:1px solid #D1D5DB"><span class="lbl">الحالة الاجتماعية</span><br><b>{one['marital'] or ''}</b></td>
      </tr>
    </table>
    <table width="100%" style="margin:0 10px" cellspacing="8"><tr>
      <td width="50%" valign="top"><div class="card"><div class="ch" style="background:#FEF2F2;color:#B91C1C">الاستقطاعات</div>
        <table class="kv">{ded_rows}<tr class="tot"><td class="n">{m(deduct)}</td><td>إجمالي الخصومات</td></tr></table></div></td>
      <td width="50%" valign="top"><div class="card"><div class="ch">الاستحقاقات</div>
        <table class="kv">{inc_rows}<tr class="tot"><td class="n">{m(gross)}</td><td>الإجمالي (Gross)</td></tr></table></div></td>
    </tr></table>
    <table width="100%" style="margin:0 10px" cellspacing="8"><tr>
      <td width="50%" valign="top"><div class="card"><div class="ch" style="background:#FDF6EC;color:#92610A">الإضافي — شامل: {ex_sh}</div>
        <table class="sh"><tr><th>الوردية</th><th>القيمة</th><th>الضريبة</th><th>الصافي</th></tr>{ex_rows}</table></div></td>
      <td width="50%" valign="top"><div class="card"><div class="ch" style="background:#FDF6EC;color:#92610A">التكليف — شامل: {tk_sh}</div>
        <table class="sh"><tr><th>الوردية</th><th>القيمة</th><th>الضريبة</th><th>الصافي</th></tr>{tk_rows}</table></div></td>
    </tr></table>
    <table width="96%" style="margin:10px" bgcolor="#ECFDF5" style="border:2px solid #A7F3D0"><tr>
      <td style="padding:10px;color:#065F46;font-weight:bold;font-size:15px">صافي الدخل</td>
      <td align="left" style="padding:10px;color:#065F46;font-weight:bold;font-size:20px">{m(net)} جنيه</td>
    </tr><tr><td colspan="2" style="padding:0 10px 8px;color:#047857;font-size:10px">{words}</td></tr></table>
    <table width="55%" align="center" style="margin:40px auto 6px"><tr>
      <td align="center" style="color:#7A1026;font-size:13px;font-weight:bold">يعتمد ،،،<br><br><br><span style="color:#C9C9C9;font-size:11px">ـــــــــــــــــــــــ</span><br>رئيس قسم الاستحقاقات</td>
    </tr></table>
    </body></html>"""


BANK_LETTER = {
    "bank": "بنك مصر ــ المنطقة الصناعية الرابعة",
    "from_acc": "1870001000003426",
    "to_acc": "1400290000000026",
    "company_code": "007",
    "gm": "الأستاذ / ياسر فاروق مصطفى محمد",
    "gm_title": "المدير العام وعضو مجلس الإدارة المنتدب",
    "chairman": "مهندس / فاروق مصطفى محمد",
    "chairman_title": "رئيس مجلس الإدارة",
}


def _bank_letter_html(amount, purpose="مرتب شهر ديسمبر 2026", bank=None, from_acc=None, to_acc=None,
                      date=None, sig_title=None, sig_name=None, company_code=None):
    """جواب بنك بتحويل إجمالي مبلغ لحسابات العاملين — صفحة بيضاء بالظبط زي شيت «جواب البنك» (تتطبع على ورق الشركة)."""
    import datetime as _dt
    from .tafqeet import tafqeet
    bank = bank or BANK_LETTER["bank"]; from_acc = from_acc or BANK_LETTER["from_acc"]
    to_acc = to_acc or BANK_LETTER["to_acc"]; date = date or _dt.date.today().strftime("%Y / %m / %d")
    sig_title = sig_title or BANK_LETTER["chairman_title"]; sig_name = sig_name or BANK_LETTER["chairman"]
    company_code = company_code or BANK_LETTER["company_code"]
    return f"""<html dir="rtl"><head><meta charset="utf-8"><style>
    body{{font-family:Tahoma,Arial;color:#000;margin:0;font-size:15px;line-height:2.3}}
    .body{{margin:0 60px 0}}
    .body div{{margin:9px 0}}
    .sig td{{text-align:center;vertical-align:top}}
    </style></head><body>
    <div style="line-height:235px">&nbsp;</div>
    <div class="body">
      <div style="font-weight:bold;font-size:16px">السادة / {bank}</div>
      <div>تحية طيبة وبعد ،،،</div>
      <div>الرجاء من سيادتكم تحويل مبلغ وقدره ( <b>{amount:,.2f}</b> ) جنيه</div>
      <div>( {tafqeet(amount)} )</div>
      <div>وذلك من حسابنا الجاري طرفكم بالجنيه المصري رقم ( <b>{from_acc}</b> )</div>
      <div>إلى حساب / مركز البطاقات  كود الشركة ( <b>{company_code}</b> )</div>
      <div>رقم ( <b>{to_acc}</b> )</div>
      <div>للعاملين بالشركة عن {purpose} .</div>
      <div style="margin-top:8px">وتفضلوا بقبول فائق الاحترام ،،،</div>
      <div style="margin-top:8px">تحرير في : &nbsp; {date}</div>
      <table width="100%" style="margin:60px 0 0"><tr>
        <td width="48%"></td>
        <td width="52%" style="text-align:center;vertical-align:top">
          <div style="font-weight:bold;font-size:15px">{sig_title}</div>
          <div style="margin-top:50px;font-weight:bold;font-size:15px">{sig_name}</div>
        </td>
      </tr></table>
    </div>
    </body></html>"""


def _parse_egy_nid(nid):
    """الرقم القومي المصري (14 رقم) بيشفّر تاريخ الميلاد والنوع — نرجّع (تاريخ الميلاد، النوع، السن)."""
    import datetime as _dt
    nid = (nid or "").strip()
    if len(nid) != 14 or not nid.isdigit():
        return None, "", None
    cent = {"2": 1900, "3": 2000}.get(nid[0])
    if not cent:
        return None, "", None
    try:
        bd = _dt.date(cent + int(nid[1:3]), int(nid[3:5]), int(nid[5:7]))
    except ValueError:
        return None, "", None
    gender = "ذكر" if int(nid[12]) % 2 == 1 else "أنثى"
    t = _dt.date.today()
    age = t.year - bd.year - ((t.month, t.day) < (bd.month, bd.day))
    return bd, gender, age


def _gov_salary_cert_html(one, dest="بنك التنمية والائتمان الزراعي المصري", addr=None):
    """شهادة مرتب حكومية «لمن يهمه الأمر» — بتتقدّم لجهة حكومية/بنك. مطابقة لشيت «مفردات مرتب حكومية»."""
    import datetime as _dt
    from .tafqeet import tafqeet
    from .paylink import gov_vals
    val = gov_vals({it["key"]: (it["value"] or 0) for g in one["groups"].values() for it in g})

    def m(x):
        return f"{(x or 0):,.2f}"
    shamel = val.get("shamel", 0); adaa = val.get("adaa", 0); arbah = val.get("arbah", 0)
    tamayoz = val.get("tamayoz", 0); ins_emp = val.get("ins_emp", 0)
    zamala = val.get("zamala", 0); prev = val.get("prev_period", 0)
    tax = val["gov_tax"]                                  # ضريبة المرتب والتميز العادي بس (من غير تميز 2/20/3)
    adaa_badalat = adaa + tamayoz                         # الأداء + بدلات (علاوة التميز مدمجة)
    gov_gross = shamel + adaa_badalat + arbah             # إجمالي الدخل الحكومي (بدون تميز2/20/3 والخارجية)
    gov_net = gov_gross - ins_emp - tax - zamala - prev   # صافي الأجر المنصرف
    _bd, gender, age = _parse_egy_nid(one.get("national_id"))
    addr = addr if addr is not None else (one.get("address") or "")
    today = _dt.date.today().strftime("%Y / %m / %d")
    icon = "👩" if gender == "أنثى" else "👨"

    def drow(lbl, v, bold=False, hdr=False):
        if hdr:
            return f"<tr><td colspan='2' style='background:#C79A3A;color:#fff;font-weight:bold;text-align:center;padding:5px'>{lbl}</td></tr>"
        st = "font-weight:bold;background:#FBF6EC" if bold else ""
        # القيمة عمود أول (تطلع شمال) والبند عمود تاني (يطلع يمين) — البند يمين والرقم شمال زي الإكسل
        return (f"<tr><td style='border:1px solid #D7C7CC;padding:5px 10px;text-align:center;width:36%;{st}'>{m(v)}</td>"
                f"<td style='border:1px solid #D7C7CC;padding:5px 10px;text-align:right;{st}'>{lbl}</td></tr>")

    return f"""<html dir="rtl"><head><meta charset="utf-8"><style>
    body{{font-family:Tahoma,Arial;color:#2A2A2A;margin:0;font-size:12.5px;line-height:1.45}}
    .hd td{{color:#fff}}
    .code{{text-align:left;color:#7A1026;font-weight:bold;font-size:14px;margin:6px 40px 0}}
    .title{{text-align:center;margin:4px auto 2px;font-weight:bold;font-size:19px;color:#7A1026;
            text-decoration:underline;text-underline-offset:6px}}
    .body{{margin:4px 42px}}
    .body div{{margin:2px 0}}
    .idtab{{width:100%;border-collapse:collapse;margin:5px 0}}
    .idtab td{{padding:2px 6px;font-size:12px}}
    .idlbl{{color:#7A1026;font-weight:bold}}
    .sal{{width:60%;border-collapse:collapse;margin:5px auto}}
    .sal td{{padding:3px 10px !important}}
    .note{{background:#EAF7EE;border:1px solid #A7D8B5;border-radius:6px;padding:6px 12px;color:#14532D;font-weight:bold;margin:6px 0}}
    .hl{{background:#FBF1D8;padding:1px 6px;border-radius:4px;font-weight:bold;color:#7A1026}}
    .sig{{width:92%;margin:22px auto 0}}
    .sig td{{text-align:center;color:#7A1026;font-weight:bold;font-size:13px;padding:0 30px}}
    .sig .ln{{border-top:1px solid #C9A9B2;margin:26px 30px 4px}}
    </style></head><body>
    <table width="100%" cellpadding="10" cellspacing="0" bgcolor="#7A1026" class="hd"><tr>
      <td style="color:#fff"><span style="font-size:19px;font-weight:bold;color:#fff">Ceramica Venezia</span><br>
        <span style="font-size:11.5px;color:#fff">سيراميكا فينيسيا — إدارة الموارد البشرية / قسم الأجور والاستحقاقات</span></td>
      <td width="70" style="text-align:left"><div style="background:#fff;color:#7A1026;width:50px;height:50px;border-radius:25px;text-align:center;line-height:50px;font-size:24px;font-weight:bold">V</div></td>
    </tr></table>
    <div class="code">الكود : {one['code']}</div>
    <div class="title">لمــن يهمــه الأمـــر</div>
    <div class="body">
      <div style="margin:4px 0">تحية طيبة وبعد ،،،</div>
      <div>تشهد شركة سيراميكا فينيسيا (ش.م.م) بأن السيد / <b>{one['name']}</b> من ضمن العاملين بالشركة الكائنة بـ {GOV_CERT_CO['addr']} .</div>
      <table class="idtab">
        <tr><td class="idlbl">سجل تجاري :</td><td>{GOV_CERT_CO['sijil']}</td>
            <td class="idlbl">بطاقة ضريبية :</td><td>{GOV_CERT_CO['tax_card']}</td></tr>
        <tr><td class="idlbl">ويعمل بوظيفة :</td><td>{one.get('insurance_job') or one.get('job') or ''}</td>
            <td class="idlbl">القسم :</td><td>{one.get('dept') or ''}</td></tr>
        <tr><td class="idlbl">ومؤمن عليه تحت رقم :</td><td>{one.get('insurance_no') or ''}</td>
            <td class="idlbl">الرقم القومي :</td><td>{one.get('national_id') or ''}</td></tr>
        <tr><td class="idlbl">تاريخ التعيين :</td><td>{one.get('hire') or ''}</td>
            <td class="idlbl">رقم الموبايل :</td><td>{one.get('mobile') or ''}</td></tr>
        <tr><td class="idlbl">النوع :</td><td>{icon} {gender}</td>
            <td class="idlbl">السن :</td><td>{age if age is not None else ''}</td></tr>
      </table>
      <div style="font-weight:bold;color:#7A1026;text-align:center">بيان مفردات مرتبه كالتالي :</div>
      <table width="100%" cellpadding="0" cellspacing="0"><tr>
      <td width="22%"></td><td width="56%">
      <table class="sal" width="100%">
        {drow("الشامل", shamel)}
        {drow("الأداء + بدلات", adaa_badalat)}
        {drow("حافز + انتظام + أرباح", arbah)}
        {drow("إجمالي الدخل", gov_gross, bold=True)}
        {drow("يخصم منه", 0, hdr=True)}
        {drow("حصة تأمين العامل", ins_emp)}
        {drow("ضرائب مستحقة", tax)}
        {drow("صندوق زمالة", zamala)}
        {drow("مدة سابقة", prev)}
        {drow("صافي الأجر المنصرف", gov_net, bold=True)}
      </table>
      </td><td width="22%"></td></tr></table>
      <div class="note">{tafqeet(gov_net)}</div>
      <div>وعنوانه كما هو مدرج بملفات الخدمة هو : <span class="hl">{addr}</span></div>
      <div>وذلك لتقديمها إلى : <span class="hl">{dest}</span></div>
      <div style="margin-top:6px">دون أدنى مسئولية على الشركة من قِبَل الغير .</div>
      <div>وهذه شهادة منا بذلك ،،،</div>
      <div style="margin-top:8px">تحريراً في : <b>{today}</b></div>
      <table width="100%" cellspacing="8" style="margin:28px 0 0"><tr>
        <td width="50%"><div style="text-align:center;color:#7A1026;font-weight:bold;font-size:13px">مدير شئون العاملين</div>
          <div style="border-top:1px solid #C9A9B2;margin:42px 30px 0"></div></td>
        <td width="50%"><div style="text-align:center;color:#7A1026;font-weight:bold;font-size:13px">المختص</div>
          <div style="border-top:1px solid #C9A9B2;margin:42px 30px 0"></div></td>
      </tr></table>
    </div>
    </body></html>"""


def _cashbox_receipt_html(r):
    """HTML إيصال الخزنة — سند صرف نقدية بتصميم رسمي أنيق."""
    from .tafqeet import tafqeet
    amt = r.get("amount") or 0
    words = tafqeet(amt)
    return f"""<html dir="rtl"><head><meta charset="utf-8"><style>
    body{{font-family:Tahoma,Arial;color:#2A2A2A;margin:0;font-size:13.5px}}
    .page{{margin:0;padding:0}}
    .head{{text-align:center;padding:22px 0 10px}}
    .logo{{width:58px;height:58px;border-radius:50%;background:#7A1026;color:#fff;text-align:center;line-height:58px;font-size:30px;font-weight:bold;margin:0 auto 6px;
           box-shadow:0 2px 6px rgba(122,16,38,.25)}}
    .co{{font-size:21px;font-weight:bold;color:#7A1026;letter-spacing:.5px}}
    .co small{{font-size:12px;color:#8A6D74;font-weight:normal}}
    .dept{{font-size:11.5px;color:#6B7280;margin-top:2px}}
    .rule{{height:3px;background:#7A1026;margin:10px 60px 0}}
    .rule2{{height:1px;background:#C79A3A;margin:2px 60px 0}}
    .meta{{text-align:center;color:#7A1026;font-size:12px;font-weight:bold;margin:8px auto 0;width:300px;border:1px solid #E3D6DA;border-radius:16px;padding:4px}}
    .title{{text-align:center;margin:14px auto 4px;width:260px;border:1.5px solid #C79A3A;border-radius:22px;
            padding:7px;color:#7A1026;font-weight:bold;font-size:16px;background:#FBF6EC}}
    .body{{margin:16px 60px;line-height:2.5}}
    .pill{{display:inline-block;background:#7A1026;color:#fff;border-radius:8px;padding:7px 20px;font-size:17px;font-weight:bold;direction:ltr}}
    .words{{color:#6B5159;font-size:12.5px}}
    .reason{{color:#7A1026;font-weight:bold}}
    .emp{{margin:10px 60px;border:1px solid #E3D6DA;border-radius:10px;overflow:hidden}}
    .emp td{{padding:10px 14px;font-size:13.5px;border-left:1px solid #EFE7EA}}
    .emp .k{{color:#9A8288;font-size:10px}} .emp b{{color:#2A2A2A}}
    .note{{margin:8px 60px}}
    .notebox{{border:1px dashed #C9A9B2;border-radius:10px;background:#FCFAFB;text-align:center;padding:26px;color:#7A1026;font-size:22px;font-weight:bold;letter-spacing:1px}}
    .sig{{width:88%;margin:26px auto 0}}
    .sig td{{text-align:center;font-size:12.5px;color:#7A1026;font-weight:bold;padding-bottom:4px}}
    .sig .ln{{border-top:1px solid #C9A9B2;margin:28px 14px 4px}}
    .sig .who{{color:#8A8288;font-weight:normal;font-size:10.5px}}
    .foot{{height:6px;background:#7A1026;margin-top:18px}}
    </style></head><body><div class="page">
      <div class="head">
        <div class="logo">V</div>
        <div class="co">شركة سيراميكا فينيسيا <small>(ش.م.م)</small></div>
        <div class="dept">إدارة الموارد البشرية — قسم الأجور والاستحقاقات</div>
      </div>
      <div class="rule"></div><div class="rule2"></div>
      <div class="meta">سند رقم {r.get('id','')} / {r.get('seq','')} &nbsp;•&nbsp; بتاريخ {r.get('date','')}</div>
      <div class="title">إذن صرف نقدية</div>

      <div class="body">
        السيد الأستاذ المحاسب / المدير المالي ،،،<br>
        تحية طيبة وبعد ،،،<br>
        نرجو التكرّم باتخاذ اللازم نحو صرف مبلغ وقدره &nbsp; <span class="pill">{amt:,.2f} جنيه</span><br>
        <span class="words">( {words} )</span><br>
        وذلك قيمة : &nbsp; <span class="reason">{r.get('reason','') or '................'}</span>
      </div>

      <table class="emp" width="80%" align="center" cellspacing="0"><tr>
        <td width="46%"><span class="k">السيد / الموظف</span><br><b>{r.get('name','')}</b></td>
        <td width="32%"><span class="k">القسم</span><br><b>{r.get('dept','') or ''}</b></td>
        <td width="22%" style="text-align:center;white-space:nowrap"><span class="k">الكود</span><br><b style="color:#7A1026;font-size:16px">{r.get('code','')}</b></td>
      </tr></table>

      <div class="note">وبيانه كالتالي :</div>
      <div class="note"><div class="notebox">{r.get('note','') or 'حسب المرفق'}</div></div>

      <table width="98%" align="center" cellpadding="4" style="margin:30px auto 0"><tr>
        <td align="center" style="color:#7A1026;font-size:11.5px;font-weight:bold">مسؤول الاستحقاقات</td>
        <td align="center" style="color:#7A1026;font-size:11.5px;font-weight:bold">المراجعة</td>
        <td align="center" style="color:#7A1026;font-size:11.5px;font-weight:bold">مدير شؤون العاملين</td>
        <td align="center" style="color:#7A1026;font-size:11.5px;font-weight:bold">نائب المدير العام والعضو المنتدب</td>
      </tr><tr>
        <td align="center" style="color:#C9A9B2;font-size:11px;padding-top:42px">ـــــــــــــ</td>
        <td align="center" style="color:#C9A9B2;font-size:11px;padding-top:42px">ـــــــــــــ</td>
        <td align="center" style="color:#C9A9B2;font-size:11px;padding-top:42px">ـــــــــــــ</td>
        <td align="center" style="color:#C9A9B2;font-size:11px;padding-top:42px">ـــــــــــــ</td>
      </tr></table>
      <table width="34%" align="center" style="margin:20px auto 0"><tr>
        <td align="center" style="color:#7A1026;font-size:11.5px;font-weight:bold">المستلم<br><br><span style="color:#C9A9B2;font-size:11px">ـــــــــــــ</span></td>
      </tr></table>
      <div class="foot"></div>
    </div></body></html>"""
