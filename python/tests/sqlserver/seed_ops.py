# -*- coding: utf-8 -*-
"""بيانات تجربة وهمية: موظفين ودورات بيع ومخازن وتكاليف — بعد seed.py."""
import os,sys,datetime as dt; sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
from sales import db,hr,cycle as cy,services as sv,warehouses as wh,costing as cst,models as M
from sqlalchemy import select
db.init(sys.argv[1] if "://" in sys.argv[1] else "sqlite:///"+sys.argv[1]); T=dt.date.today(); D=lambda n:T-dt.timedelta(days=n)
with db.session() as s:
    for i,(n,f) in enumerate([("أحمد علي","فينيسيا 1"),("محمود حسن","فينيسيا 2"),("سعيد كامل","فينيسيا 1")]):
        s.add(M.Employee(code=str(500+i),name=n,factory=f,form_emp="الأفران",sub_form_emp="فرن 1",job="فني",hire_date=dt.date(2015,3,1),card_code=f"C{i}",national_id="2900101123456"+str(i),mobile="0100000000"+str(i)))
    s.commit(); E=[e.id for e in s.scalars(select(M.Employee))]
    s.add_all([M.EmployeeEffect(employee_id=E[0],date=D(k),effect="حضور" if k%3 else "غياب",shift="الوردية الأولى",late_minutes=k*5,log_in="07:40",created_by="admin") for k in range(8)]+[M.EmployeeEffect(employee_id=E[1],date=T,effect="حضور",shift="الوردية الأولى",log_in="07:30")])
    s.add_all([M.Warning(employee_id=E[0],emp_code="500",emp_name="أحمد علي",dept="الأفران",factory="فينيسيا 1",kind="إنذار أول",reason="تأخير متكرر",date=T,penalty="خصم يوم",by_user="admin"),
      M.Certificate(employee_id=E[0],emp_code="500",emp_name="أحمد علي",dept="الأفران",kind="شهادة خبرة",to_whom="البنك",date=T,by_user="admin"),
      M.ITCustody(employee_id=E[0],item="لاب توب",serial="SN1"),M.ClinicVisit(employee_id=E[0],date=T,complaint="صداع",diagnosis="إجهاد",treatment="مسكن",rest_days=1,by_user="admin"),
      M.PostalLetter(to_name="أحمد علي",governorate="الجيزة",gov_no="21",address="شارع الهرم",phone="01000000000"),M.EmployeeExit(employee_id=E[0],date=T,reason="بنك",out_time="10:00",by_user="admin"),
      M.EmployeeShiftDay(employee_id=E[0],date=T,shift="الوردية الثالثة"),M.EmployeeShiftDay(employee_id=E[1],date=T,shift="الوردية الأولى"),M.PenaltyEntry(employee_id=E[0],kind="جزاء",date=T,value=1,reason="تأخير"),M.PenaltyEntry(employee_id=E[0],kind="تلفيات",date=T,value=150,reason="كسر"),
      M.LeaveReconcile(employee_id=E[0],emp_code="500",emp_name="أحمد علي",dept="الأفران",year=T.year,annual=21,casual=6),M.CashboxReceipt(employee_id=E[0],code="500",name="أحمد علي",amount=300,reason="سلفة"),
      M.CardSwipe(card_code="C0",employee_id=E[0],station="محطة 1",kind="حضور"),M.EmployeeBalance(employee_id=E[0],annual_total=21,casual_total=6,year=T.year),
      M.Equipment(code="M-1",name="كباس",etype="ميكانيكا"),M.SpareSupplier(code="S1",name="ورشة الأمل"),M.Contractor(name="سباك خارجي",job="سباكة"),
      M.Recipe(code="REC-1",name="جسم",components='[{"code":"RM-1","name":"كاولين","pct":60,"price":5}]'),M.DesignCard(code="D-1",name="تصميم",size="60×60",colors='{"أزرق":0.7}'),M.CostBom(size="60×60",carton_price=5,carton_meters=1.44),
      M.ProductionRun(date=T,line="خط 1",design="D-1",size="60×60",first=1000,second=50)])
    s.commit()
wh.custody_add("أحمد علي","شنيور",user_name="admin")
fin=wh.wh_by_kind("finished"); 
with db.session() as s:
    it=M.Item(code="F6001",name="بورسلين 60×60",size="60×60",sorting="أول",kind="أرضيات",meters_per_box=1.44,price=85,price_usd=2.5); s.add(it); s.commit(); iid=it.id; C={c.kind:c.id for c in s.scalars(select(M.Customer))}
sv.add_stock_move(iid,fin["id"],1440,1000,user_name="admin")
u="admin"
import inspect
print(inspect.signature(cy.save_permit)); print(inspect.signature(cy.create_delivery) if hasattr(cy,"create_delivery") else [n for n in dir(cy) if "deliver" in n])
P=cy.save_permit
def mk(ch,c,b=50,appr=True):
    p=P(dict(customer_id=c,channel=ch,payment="نقدي" if ch=="cash" else "آجل"),[dict(code="F6001",boxes=b)],u)
    if appr:
        if ch=="local": cy.submit_permits([p]); cy.approve_permits([p],u,True)
        else: cy.instant_approve(p,u)
    return p
def dl(p,b): return cy.create_delivery(p,{cy.permit_remaining(p)[1][0]["id"]:b},u,car="ن ب 1",driver="سيد")
for ch,c in (("local",C["local"]),("cash",C["local"]),("export",C["export"])):
    try:
        mk(ch,c,10,False); p=mk(ch,c); 
        p2=mk(ch,c)
        cy.direct_to_warehouse([p,p2],u); d=dl(p,20)
        p3=mk(ch,c); cy.direct_to_warehouse([p3],u); d3=dl(p3,50); cy.sales_issue([d3],u); cy.gate_exit([d3],u)
        p4=mk(ch,c); cy.direct_to_warehouse([p4],u); d4=dl(p4,50); cy.sales_issue([d4],u)
    except Exception as e: print(ch,repr(e))
