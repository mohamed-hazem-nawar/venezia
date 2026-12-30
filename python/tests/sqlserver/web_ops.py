# -*- coding: utf-8 -*-
"""الويب على SQL Server: كل الصفحات + المخازن والجزاءات والمرتب والتميز والتكاليف — القاعدة من VENEZIA_DB (متعبّية بـ seed.py و seed_ops.py). بيرجّع غلط لو أي خطوة وقعت."""
import os, sys, io, datetime as dt
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); sys.path[:0] = [os.path.join(ROOT, "web"), ROOT]
assert "ci_" in os.environ["VENEZIA_DB"], "قاعدة التجربة لازم اسمها يبدأ بـ ci_"
import app as A; from sales import db,hr,warehouses as wh,import_guard as ig; from sales.models import *; import fin_web as F, datetime as dt, openpyxl
A._ensure_db(); c=A.app.test_client()
with db.session() as s: uid=s.query(User).filter_by(is_admin=True).first().id; it=s.query(Item).first(); IT=f"{it.code} — {it.name}"; codes=[e.code for e in s.query(Employee).limit(3)]
with c.session_transaction() as z: z["uid"]=uid
H={"X-Fin":"1"}; ok=bad=0
def C(n,x,i=""):
    global ok,bad; ok+=bool(x); bad+=not x
    if not x: print("✗",n,str(i)[:300])
def P(k,a,**d): j=c.post(f"/fin/{k}/{a}",json=d,headers=H).get_json(); C(f"{k}/{a}",j["ok"],j); return j
def G(u,has=()): r=c.get(u); t=r.get_data(as_text=True); C("GET "+u,r.status_code==200 and "تعذّر" not in t and all(h in t for h in has),(r.status_code,[h for h in has if h not in t],t[t.find("تعذّر"):][:200])); return t

# كل صفحات الويب بتفتح
for k in A.PAGES: G("/p/" + k)
G("/")
# warehouses: every warehouse × every tab
import wh_web as W
for k,_ in W.KINDS:
    for t,_n in W.TABS+(W.SPARE if k=="spare" else []): G(f"/p/wh_hub?w={k}&tab={t}")
w=wh.wh_by_kind("raw"); b0=sum(r["boxes"] for r in wh.balances(w["id"]))
P("wh_hub","move_in",qs=dict(w="raw"),item=IT,boxes=10,cost=5,supplier="م",ref="F-1"); P("wh_hub","move_out",qs=dict(w="raw"),item=IT,boxes=4,src="خط 1"); P("wh_hub","opening",qs=dict(w="raw"),item=IT,boxes=3)
C("balance",abs(sum(r["boxes"] for r in wh.balances(w["id"]))-b0-9)<.01); G(f"/p/wh_hub?w=raw&tab=card&item={IT}",["وارد"]); G("/p/wh_hub?w=raw&tab=in",["F-1","50.00"])
P("wh_hub","custody",qs=dict(w="spare"),recipient="س",item="شنيور",count=2); i=wh.custody_list()[0]["id"]; P("wh_hub","cust_back",qs=dict(w="spare"),rid=str(i)); C("custody",wh.custody_list()[0]["status"]=="مرتجعة")
for t in ("equip","spare_sup","contractor"): P("wh_hub",t,qs=dict(w="spare"),name="اختبار"); G(f"/p/wh_hub?w=spare&tab={t}",["اختبار"])
# penalties
qs=dict(y="2026",mo="12",fac=""); cd=codes[0]
for t in ("jaza","rub","ins","tal","tmz"): P("hr_penalties","add",qs=dict(qs,tab=t),code=cd,value=2,date="2026-12-10",reason="تأخير"); G(f"/p/hr_penalties?y=2026&mo=12&tab={t}",[cd]); 
G("/p/hr_penalties?tab=agg&y=2026&mo=12",[cd]); G("/p/hr_penalties?tab=rem"); 
P("hr_payroll","ensure",qs=qs); R=hr.payroll_rows(2026,12,"","all",view="active"); C("rows",len(R)>1,len(R)); r=next(x for x in R if x["code"]==cd)
P("hr_payroll","row",qs=qs,rid=str(r["id"]),shamel="6000",taminat="2000",adaa="500",pay_method="مصنع",note="ملحوظة"); r2=next(x for x in hr.payroll_rows(2026,12,"","all",view="active") if x["id"]==r["id"]); C("row saved",r2["shamel"]==6000 and r2["note"]=="ملحوظة" and hr._is_treasury(r2["pay_method"]),r2)
P("hr_penalties","link",qs=qs); r2=next(x for x in hr.payroll_rows(2026,12,"","all",view="active") if x["id"]==r["id"]); C("linked",r2["talafyat"]==2 and r2["admin_penalty"]>0,(r2["talafyat"],r2["admin_penalty"]))
P("hr_payroll","fill",qs=qs,scope="sel",ids=[str(x["id"]) for x in R[:2]],col="zamala",val="25"); P("hr_payroll","method",qs=qs,ids=[str(R[1]["id"])],m="بنك"); P("hr_payroll","effects",qs=qs); P("hr_payroll","tasqeen",qs=qs)
j=c.post("/fin/hr_payroll/fill",json=dict(qs=dict(y="2026",mo="11"),scope="sel",ids=[str(R[0]["id"])],col="zamala",val="9"),headers=H).get_json(); C("شهر تاني مرفوض",not j["ok"],j)
import pay_web as PW; cf=hr.payroll_config(); P("hr_payroll","cfg",qs=qs,**{k:(cf[k]*100 if k in PW.PCT else cf[k]) for k,_ in PW.CFG}); C("cfg same",all(abs(hr.payroll_config()[k]-cf[k])<1e-6 for k,_ in PW.CFG))
P("hr_payroll","neg",qs=qs,ids=[str(R[1]["id"])]); C("left",len(hr.payroll_rows(2026,12,"","all",view="removed"))>=1); P("hr_payroll","back",qs=dict(qs,view="removed"),ids=[str(R[1]["id"])])
G("/p/hr_payroll?y=2026&mo=12",["6,000.00","ملحوظة","شير البنك"]); G("/p/hr_payroll?y=2026&mo=12&view=removed")
P("hr_tamayoz","ensure",qs=qs); T=hr.tamayoz_rows(2026,12,"","all",view="active"); C("tz",len(T)>0); P("hr_tamayoz","row",qs=qs,rid=str(T[0]["id"]),tamayoz_fixed="500",shamel="6000"); P("hr_tamayoz","link",qs=qs); P("hr_tamayoz","tax",qs=qs); P("hr_tamayoz","cfg",qs=qs,month_days="30",tax_rate="10"); G("/p/hr_tamayoz?y=2026&mo=12",["500.00"])
G("/p/hr_card_miss"); G("/p/hr_card_miss?v=sum&all=1")
for (k,w_) in PW._FILES:
    r=c.get(f"/hr-file/{k}/{w_}?y=2026&mo=12&kind=jaza"); g=r.status_code==200
    if g: openpyxl.load_workbook(io.BytesIO(r.data))
    C(f"file {k}/{w_}",g,r.status_code)
# import round-trip: full payroll template → preview → apply
ig.verify=lambda *a:(True,"")
def imp(key,data,qs):
    j=c.post(f"/fin-api/import/{key}",data=dict(file=(io.BytesIO(data),"x.xlsx"),user_pw="x",import_pw="x",qs=qs),headers=H).get_json(); C("preview "+key,j["ok"] and j.get("preview"),j)
    if not j.get("preview"): return
    j=c.post(f"/fin-api/import/{key}",data=dict(token=j["preview"]["token"]),headers=H).get_json(); C("apply "+key,j["ok"],j)
b=openpyxl.load_workbook(io.BytesIO(c.get("/hr-file/hr_payroll/template?y=2026&mo=12").data)); ws=b.active; hd={ws.cell(1,k).value:k for k in range(1,ws.max_column+1)}; print(list(hd)[:9])
ws.cell(2,hd.get("سلفيات",8)).value=77; o=io.BytesIO(); b.save(o); imp("hr_payroll",o.getvalue(),"?y=2026&mo=12"); C("imported",any(x["salafyat"]==77 for x in hr.payroll_rows(2026,12,"","all",view="active")))
b=openpyxl.Workbook(); b.active.append(["كود الصنف","الكمية","التاريخ"]); b.active.append([IT.split(" — ")[0],11,"2026-01-01"]); o=io.BytesIO(); b.save(o); n0=sum(r["boxes"] for r in wh.balances(w["id"])); imp("wh_opening",o.getvalue(),"?w=raw&tab=bal"); C("opening import",abs(sum(r["boxes"] for r in wh.balances(w["id"]))-n0-11)<.01)
# costing actions
r=c.get("/p/cost_raw_pricing"); from sales import costing as cst; U=cst.unpriced_receipts("خامات"); P("cost_raw_pricing","price",rid=str(U[0]["move_id"]),price="12.5"); C("priced",len(cst.unpriced_receipts("خامات"))==len(U)-1)
P("cost_bom","bom",size="30×60",citem="ك",cp="20",cm="1.44",cpp="40",pp="150",wp="2"); G("/p/cost_bom?cp=20&cm=1.44&cpp=40&pp=150&wp=2",["30×60"]); P("cost_designs","design",code="D-9",k0="10",k2="5",ink="1000"); P("cost_recipes","recipe",code="R9",kind="جليز",n1="كاولين",p1="60",c1="3"); P("cost_census","census",date="2026-12-29",line="1",design="D-9",size="30×60",s0="100",s1="5")
G("/p/cost_product_meter?design=D-9"); rr=cst.items_valued("خامات")[0]; P("cost_raw_items","item",rid=str(rr["id"]),code=rr["code"],name=rr["name"],grp="مج"); G(f"/p/cost_raw_items?item={rr['id']}",["كارتة الصنف"])
b=openpyxl.Workbook(); b.active.append(["التاريخ","الخط","التصميم","المقاس","فرز أول م²","فرز ثاني م²","تجاري م²","رابع/كسر م²"]); b.active.append(["2026-12-29","خط 1","D-9","30×60",10,1,1,1]); o=io.BytesIO(); b.save(o); imp("cost_census_import",o.getvalue(),"")
b=openpyxl.Workbook(); b.active.append(["كود الصنف","اسم الصنف","سعر الوحدة"]); b.active.append([rr["code"],"",9]); o=io.BytesIO(); b.save(o); imp("cost_raw_items",o.getvalue(),"")
print(ok,"ناجح /",bad,"فاشل")
sys.exit(1 if bad else 0)
