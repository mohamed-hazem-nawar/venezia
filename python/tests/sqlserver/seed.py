# -*- coding: utf-8 -*-
"""بيانات تجربة (وهمية كلها) — python tests/sqlserver/seed.py <رابط القاعدة أو ملف sqlite>"""
import sys,os,datetime as dt
sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
from sales import db,services as sv,finance as fin,collections as col,suppliers as sup,import_guard as ig
from sales.models import Customer,Invoice,InvoiceLine,Item,Warehouse,User
f=sys.argv[1]
if '://' not in f and os.path.exists(f): os.remove(f)
db.init(f if "://" in f else "sqlite:///"+f); T=dt.date.today(); D=lambda n:T-dt.timedelta(days=n)
adm=sv.create_user("admin","admin1",full_name="محمد حازم",is_admin=True)
sv.create_user("rep","rep123",full_name="عرض فقط",perms=["reports"]) if True else 0
with db.session() as s:
    a=s.query(User).filter_by(username="admin").one(); s.expunge(a)
ig.set_import_password(a,"import1")
with db.session() as s:
    cs=[Customer(name="حسين رمضان",old_code="101",tax_id="123456789",phone="01000000001",credit_limit=500000),Customer(name="شركة النور للسيراميك",old_code="102",phone="01000000002"),Customer(name="Al Amal Trading",old_code="E-1",kind="export",country="ليبيا")]
    s.add_all(cs); s.add_all([Item(code="RM-1",name="كاولين",kind="raw"),Item(code="SP-9",name="رولمان بلي",kind="spare")]); s.commit(); ids=[c.id for c in cs]
def inv(no,d,c,sub,disc,pay="آجل",kind="sale",ch="local",status="نهائية"):
    with db.session() as s:
        net=round(sub-disc,2); vat=0 if ch=="export" else round(net*.14,2)
        i=Invoice(number=no,date=d,customer_id=c,payment=pay,status=status,subtotal=sub,discount=disc,vat=vat,total=round(net+vat,2),kind=kind,channel=ch,currency="USD" if ch=="export" else "EGP")
        i.lines=[InvoiceLine(line_no=k+1,code=f"F60{k}",description="بورسلين فينيسيا",size="60×60",sorting="أول",boxes=50+k,qty=72.5+k,unit_price=85.15,net=round(net/2,2),vat=round(vat/2,2),total=round((net+vat)/2,2)) for k in range(2)]
        s.add(i); s.commit()
inv("A-1",D(40),ids[0],100000.55,500); inv("A-2",T,ids[0],20000,0); inv("A-3",D(3),ids[1],35123.33,123.33); inv("N-1",T,ids[1],8000,0,"نقدي",ch="cash"); inv("E-1",D(2),ids[2],5000,0,ch="export"); inv("R-1",D(1),ids[0],1000,0,kind="return"); inv("A-9",T,ids[1],999,0,status="مسودة")
n=col.add_payment(ids[0],25000,"admin",T,"نقدي","94695"); from sales.models import Payment
with db.session() as s: pid=s.query(Payment).filter_by(number=n).one().id
fin.save_routing("payment",pid,[dict(main="حساب العملاء",sub="عملاء أجل",amount=25000,discount=0,net=25000)])
col.add_payment(ids[1],5000.5,"admin",D(10),"نقدي"); col.add_payment(ids[0],40000,"admin",T,"تحويل بنكي","TR-88","بنك مصر"); col.add_payment(ids[1],100000,"admin",D(5),"شيك","123456","بنك القاهرة",T+dt.timedelta(days=4)); col.add_payment(ids[1],7000,"admin",D(50),"شيك","777","بنك مصر",D(3)); col.add_payment(ids[2],900,"admin",D(1),"تحويل بنكي","SW1","QNB الأهلي")
fin.add_cash("وارد",50000,"رأس مال افتتاحي","admin",D(60),account="رأس المال"); fin.add_cash("وارد",1500,"بيع خردة","admin",T,routing=[dict(main="إيرادات متنوعة",sub="خردة",amount=1500,discount=0,net=1500)],account="إيرادات متنوعة")
fin.add_cash("منصرف",300,"عهدة سائق","admin",T,account="حساب شخصي")
fin.add_expense("مؤسسة الصيانة",4500,"admin",T,notes="مؤسسة الصيانة",account="صيانة وإصلاحات",routing=[dict(main="صيانة وإصلاحات",sub="خط 1",amount=5000,discount=500,net=4500,notes="صيانة فرن")])
fin.add_expense("كهرباء ومياه",2300.75,"admin",D(8)); fin.add_expense("إيجار",9000,"admin",D(20),method="بنك")
for e in fin.expenses_list(): fin.approve_expense(e["id"],"admin")
fin.add_expense("مورد زجاج",1200,"admin",T,notes="مورد زجاج")
fin.add_bank_deposit("بنك مصر",10000,"admin",T,"1002003","D-1"); fin.add_bank_deposit("بنك مصر",2500,"admin",T,ref="W-1",direction="سحب"); fin.add_bank_deposit("بنك القاهرة",3000,"admin",D(30))
s1=sup.save_supplier(dict(name="المتحدة للتوريدات",tax_id="625800214",category="زيوت",opening=1500,phone="0100")); s2=sup.save_supplier(dict(name="مناجم سيناء",category="خام"))
sup.add_purchase(s1,[dict(code="",name="زيت هيدروليك",qty=4,unit_cost=2000)],"admin",T,ref="6122",kind="زيوت",deal_type="زيوت ومحروقات"); sup.add_purchase(s2,[dict(code="RM-1",qty=12.5,unit_cost=333.33),dict(code="RM-NEW",name="فلسبار",qty=3,unit_cost=100)],"admin",D(35),kind="خام"); p=sup.add_purchase(s2,[dict(code="RM-1",qty=1,unit_cost=100)],"admin",T,kind="خام"); sup.cancel_purchase(3,"غلط","admin"); sup.pay_supplier(s2,1000,"admin",D(1))
fin.add_journal_entry("إثبات قرض",[dict(account="البنك",debit=30000),dict(account="قرض بنكي",credit=30000)],"admin",D(12))
fin.add_asset("ماكينة تقطيع",250000,7,D(500),25000,"آلات ومعدات","admin"); fin.add_asset("سيارة نقل",900000,5,D(3000),0,"سيارات ووسائل نقل","admin")
print("seeded",fin.cash_balance())
