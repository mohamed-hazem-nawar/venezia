# -*- coding: utf-8 -*-
"""الويب على SQL Server: شاشات الشؤون والبوابة — القاعدة من VENEZIA_DB (متعبّية بـ seed.py و seed_ops.py). بيرجّع غلط لو أي خطوة وقعت."""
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
import hr_web as HW
day=dt.date.today(); D=str(day); y,mo=day.year,day.month
with db.session() as s: E=s.query(Employee).filter(Employee.code.in_(codes)).all(); ids=[e.id for e in E]; nm={e.id:e.code for e in E}
qs=dict(y=str(y),mo=str(mo))
for k in HW.SCR: G("/p/"+k); G(f"/p/{k}?y={y}&mo={mo}&all=1&d={D}")
hr.set_effect(ids[0],day,"حضور",shift=list(hr.SHIFTS)[0],user="t"); hr.set_effect(ids[1],day,"غياب",user="t")
r=[x for x in hr.attendance_today(day) if x["code"]==nm[ids[0]]][0]
P("hr_checkout","out_all",ids=[str(r["id"])],tm="15:30",qs=dict(d=D)); C("out",[x for x in hr.attendance_today(day) if x["id"]==r["id"]][0]["out_time"]=="15:30"); G(f"/p/hr_checkout?d={D}",["✓ خرج","15:30"])
P("hr_checkout","out_no",ids=[str(r["id"])],qs=dict(d=D)); P("hr_checkout","out_new",ids=[str(r["id"])],tm="4:05 PM",qs=dict(d=D)); C("PM",[x for x in hr.attendance_today(day) if x["id"]==r["id"]][0]["out_time"]=="16:05")
G(f"/p/hr_movement?d1={D}&d2={D}",[nm[ids[1]]]); P("hr_movement","move",ids=[str(next(x["id"] for x in hr.absence_list(day,day) if x["emp_id"]==ids[1]))],to="راحة"); C("moved",not any(x["emp_id"]==ids[1] for x in hr.absence_list(day,day)))
G(f"/p/hr_movement?tab=bulk&d={D}&sc=code&val={nm[ids[2]]}",[nm[ids[2]]]); P("hr_movement","bulk",to="مأمورية",qs=dict(d=D,sc="code",val=nm[ids[2]]))
P("hr_delays","new",emp=nm[ids[0]],date=D,late="12"); G(f"/p/hr_delays?y={hr and y}&mo={mo}"); L=hr.delays(*[int(x) for x in (y,mo)],"all",""); print("delays",len(L)); 
P("hr_delays","late",rid=f"{ids[0]}|{D}",late="7"); P("hr_delays","calc",qs=qs); P("hr_delays","reset",qs=qs)
g=hr.gate_settings(); f={f"{i}_{k}":g[sh][k] for i,sh in enumerate(g) for k,_ in HW.SF}; f["0_late_from"]="8:15 AM"; P("gate_machine","times",**f); C("times",list(hr.gate_settings().values())[0]["late_from"]=="08:15"); P("gate_machine","grace",g="9"); C("grace",hr.grace_minutes()==9)
P("hr_leave_balances","bal",code=nm[ids[0]],annual="21",casual="7"); G("/p/hr_leave_balances",["21.0"])
q=dict(emp=nm[ids[0]],y=str(y)); P("hr_leave_sheet","rec",qs=q); G(f"/p/hr_leave_sheet?emp={nm[ids[0]]}&y={y}",["ملخص السنوات","إقرار مطابقة"]); P("hr_leave_sheet","block",qs=q); C("blocked",hr.is_leave_blocked(ids[0])); C("ack",c.get(f"/hr-ack/{ids[0]}").status_code==200); P("hr_leave_sheet","block",qs=q); C("unblocked",not hr.is_leave_blocked(ids[0]))
j=c.post("/fin/gate_machine/times",json={"0_entry_open":"99:99"},headers=H).get_json(); C("bad time",not j["ok"])
print(ok,"ناجح /",bad,"فاشل")
sys.exit(1 if bad else 0)
